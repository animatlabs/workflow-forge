using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Recovery.Options;

namespace WorkflowForge.Extensions.Persistence.Recovery
{
    /// <summary>
    /// Default implementation that uses IWorkflowPersistenceProvider to load snapshots and resume via smith.
    /// Foundry/workflow factories must reproduce the same operation order used to create the snapshot.
    /// </summary>
    public sealed class RecoveryCoordinator : IRecoveryCoordinator
    {
        private readonly IWorkflowPersistenceProvider _provider;
        private readonly RecoveryMiddlewareOptions _options;
        private readonly IWorkflowForgeLogger _logger;

        /// <summary>
        /// Initializes a new instance of <see cref="RecoveryCoordinator"/>.
        /// </summary>
        /// <param name="provider">The persistence provider used to load and save workflow snapshots.</param>
        /// <param name="logger">
        /// Logger for resume failures during bulk recovery. Required: <see cref="ResumeAllAsync"/>
        /// continues past a snapshot it cannot resume and the logger is the only record of it.
        /// </param>
        /// <param name="options">Optional recovery middleware options; defaults are used when <c>null</c>.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="provider"/> or <paramref name="logger"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="options"/> fails validation.</exception>
        public RecoveryCoordinator(
            IWorkflowPersistenceProvider provider,
            IWorkflowForgeLogger logger,
            RecoveryMiddlewareOptions? options = null)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _options = options ?? new RecoveryMiddlewareOptions();

            var errors = _options.Validate();
            if (errors.Count > 0)
            {
                throw new ArgumentException(
                    $"Invalid recovery options: {string.Join("; ", errors)}",
                    nameof(options));
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// IMPORTANT: resume replays the workflow from operation index 0 — the foundry always runs
        /// its full operation list. Completed operations are skipped ONLY by a
        /// <c>PersistenceMiddleware</c> (from WorkflowForge.Extensions.Persistence) attached to the
        /// foundry, which reloads the snapshot and short-circuits operations whose index is below the
        /// snapshot's <c>NextOperationIndex</c>. The <paramref name="foundryFactory"/> MUST attach
        /// that middleware (with the same persistence provider). Without it, every operation — including
        /// ones that already completed and had side effects before the crash — is re-executed, which
        /// can cause duplicate side effects (e.g. double-charging a payment).
        /// </remarks>
        public async Task ResumeAsync(
            Func<IWorkflowFoundry> foundryFactory,
            Func<IWorkflow> workflowFactory,
            Guid foundryKey,
            Guid workflowKey,
            CancellationToken cancellationToken = default)
        {
            var snapshot = await _provider.TryLoadAsync(foundryKey, workflowKey, cancellationToken).ConfigureAwait(false);
            if (snapshot == null)
            {
                return; // nothing to recover
            }

            await ResumeAsync(snapshot, foundryFactory, workflowFactory, foundryKey, workflowKey, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Resumes a pre-loaded snapshot. Internal: lets callers that already loaded the snapshot avoid a second read.
        /// Returns <c>true</c> when the workflow actually resumed, <c>false</c> when the snapshot was skipped
        /// (for example an instance-orchestration snapshot owned by the Instances runner).
        /// </summary>
        internal async Task<bool> ResumeAsync(
            WorkflowExecutionSnapshot snapshot,
            Func<IWorkflowFoundry> foundryFactory,
            Func<IWorkflow> workflowFactory,
            Guid foundryKey,
            Guid workflowKey,
            CancellationToken cancellationToken = default)
        {
            if (PersistenceOrchestrationMarkers.IsInstanceOrchestration(snapshot))
            {
                _logger.LogDebug(
                    "Skipping instance-orchestration snapshot (foundry: {FoundryExecutionId}, workflow: {WorkflowId}); it is managed by the Instances runner, not recovery.",
                    snapshot.FoundryExecutionId,
                    snapshot.WorkflowId);
                return false;
            }

            WorkflowPersistenceResumeBlockedException.ThrowIfSnapshotBlocked(snapshot);

            using var foundry = foundryFactory();
            using var workflow = workflowFactory();

            PersistenceSnapshotProperties.RestoreTo(foundry, snapshot);

            // Bind after restoring so the resumed run reads and writes the snapshot that was requested.
            foundry.BindPersistenceSnapshotKeys(foundryKey, workflowKey);

            // The foundry runs its full operation list; a PersistenceMiddleware attached by the
            // foundryFactory is what skips operations already completed before the crash (see remarks).
            using var smith = WorkflowForge.CreateSmith(foundry.Logger, foundry.ServiceProvider);

            // Without this, a resumed run that fails and undoes its steps would leave them marked as finished.
            smith.EnableCompensationCheckpointing(_provider);
            foundry.SetCurrentWorkflow(workflow);

            // Minimal retry on resume failures per options
            int attempts = 0;
            Exception? lastEx = null;
            while (attempts < _options.MaxRetryAttempts)
            {
                try
                {
                    await smith.ForgeAsync(workflow, foundry, cancellationToken).ConfigureAwait(false);
                    return true;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (WorkflowPausedException)
                {
                    // A pause is control flow, not a failure.
                    throw;
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    attempts++;
                    if (attempts >= _options.MaxRetryAttempts)
                        break;

                    var delay = _options.BaseDelay;
                    if (_options.UseExponentialBackoff)
                    {
                        var factor = Math.Pow(2, attempts - 1);
                        delay = TimeSpan.FromMilliseconds(_options.BaseDelay.TotalMilliseconds * factor);
                    }
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                }
            }

            // Surface the last exception after exhausting retries
            if (lastEx != null)
                ExceptionDispatchInfo.Capture(lastEx).Throw();

            return true;
        }

        /// <inheritdoc />
        public async Task<int> ResumeAllAsync(
            Func<IWorkflowFoundry> foundryFactory,
            Func<IWorkflow> workflowFactory,
            IRecoveryCatalog catalog,
            CancellationToken cancellationToken = default)
        {
            var snapshots = await catalog.ListPendingAsync(cancellationToken).ConfigureAwait(false);
            int success = 0;
            foreach (var s in snapshots)
            {
                try
                {
                    var snapshot = await _provider.TryLoadAsync(s.FoundryExecutionId, s.WorkflowId, cancellationToken).ConfigureAwait(false);
                    if (snapshot == null)
                    {
                        continue;
                    }

                    if (await ResumeAsync(snapshot, foundryFactory, workflowFactory, s.FoundryExecutionId, s.WorkflowId, cancellationToken).ConfigureAwait(false))
                    {
                        success++;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (WorkflowPausedException)
                {
                    // The workflow resumed and reached a point where it waits, so the resume worked.
                    success++;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Failed to resume workflow snapshot (foundry: {FoundryExecutionId}, workflow: {WorkflowId})",
                        s.FoundryExecutionId,
                        s.WorkflowId);
                }
            }
            return success;
        }
    }
}
