using System;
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
    /// Extensions that provide recovery orchestration on top of persistence.
    /// Attempts to resume from a snapshot first, then runs a fresh execution with configurable retries.
    /// </summary>
    public static class RecoveryExtensions
    {
        /// <summary>
        /// Attempts to resume a workflow from the last checkpoint before starting a new execution with options.
        /// If no snapshot exists (or <see cref="RecoveryMiddlewareOptions.AttemptResume"/> is false), proceeds to execute normally.
        /// </summary>
        /// <remarks>
        /// The supplied <paramref name="smith"/> executes only the fresh-execution path; a resume runs on a smith
        /// created internally by <see cref="RecoveryCoordinator"/>. The supplied <paramref name="foundry"/> is shared
        /// by both phases: a failed resume can leave non-run-scoped properties on it, so the fresh execution starts
        /// from that state rather than from a pristine foundry.
        /// </remarks>
        /// <param name="smith">The smith that executes the fresh-execution path (resume uses an internally created smith).</param>
        /// <param name="workflow">The workflow definition.</param>
        /// <param name="foundry">The foundry used for execution (must include <see cref="PersistenceMiddleware"/> when resuming).</param>
        /// <param name="provider">The persistence provider shared with persistence middleware.</param>
        /// <param name="foundryKey">Stable foundry snapshot lookup key.</param>
        /// <param name="workflowKey">Stable workflow snapshot lookup key.</param>
        /// <param name="options">Recovery retry and enablement options.</param>
        /// <param name="cancellationToken">Token that can cancel resume, fresh execution, and retries.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="smith"/>, <paramref name="workflow"/>, <paramref name="foundry"/>, or <paramref name="provider"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="options"/> fails validation.</exception>
        /// <exception cref="WorkflowPersistenceResumeBlockedException">Thrown when the snapshot records that compensation failed and resume is unsafe.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the snapshot under the requested keys is owned by instance orchestration; recovery must not resume or overwrite it.</exception>
        /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
        public static async Task ForgeWithRecoveryAsync(
            this IWorkflowSmith smith,
            IWorkflow workflow,
            IWorkflowFoundry foundry,
            IWorkflowPersistenceProvider provider,
            Guid foundryKey,
            Guid workflowKey,
            RecoveryMiddlewareOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ValidateForgeWithRecoveryArgs(smith, workflow, foundry, provider);
            options ??= new RecoveryMiddlewareOptions();
            ValidateOptions(options);

            if (!options.Enabled)
            {
                foundry.Logger.LogInformation("Recovery is disabled via configuration, executing without recovery");
                await smith.ForgeAsync(workflow, foundry, cancellationToken).ConfigureAwait(false);
                return;
            }

            foundry.BindPersistenceSnapshotKeys(foundryKey, workflowKey);
            smith.EnableCompensationCheckpointing(provider);

            if (!options.AttemptResume)
            {
                await provider.DeleteAsync(foundryKey, workflowKey, cancellationToken).ConfigureAwait(false);
            }

            if (options.AttemptResume && await TryResumeFromSnapshotAsync(
                provider,
                coordinator: new RecoveryCoordinator(provider, foundry.Logger, options),
                foundry,
                workflow,
                foundryKey,
                workflowKey,
                cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            await ExecuteWithRetriesAsync(smith, workflow, foundry, options, cancellationToken).ConfigureAwait(false);
        }

        private static void ValidateOptions(RecoveryMiddlewareOptions options)
        {
            var errors = options.Validate();
            if (errors.Count > 0)
            {
                throw new ArgumentException(
                    $"Invalid recovery options: {string.Join("; ", errors)}",
                    nameof(options));
            }
        }

        private static void ValidateForgeWithRecoveryArgs(IWorkflowSmith? smith, IWorkflow? workflow, IWorkflowFoundry? foundry, IWorkflowPersistenceProvider? provider)
        {
            if (smith == null)
                throw new ArgumentNullException(nameof(smith));
            if (workflow == null)
                throw new ArgumentNullException(nameof(workflow));
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));
            if (provider == null)
                throw new ArgumentNullException(nameof(provider));
        }

        private static async Task<bool> TryResumeFromSnapshotAsync(
            IWorkflowPersistenceProvider provider,
            RecoveryCoordinator coordinator,
            IWorkflowFoundry foundry,
            IWorkflow workflow,
            Guid foundryKey,
            Guid workflowKey,
            CancellationToken cancellationToken)
        {
            var snapshot = await provider.TryLoadAsync(foundryKey, workflowKey, cancellationToken).ConfigureAwait(false);
            if (snapshot == null)
            {
                return false;
            }

            if (PersistenceOrchestrationMarkers.IsInstanceOrchestration(snapshot))
            {
                // The Instances runner owns this snapshot: resuming or overwriting it here would corrupt
                // orchestration state, and returning "resumed" would silently execute nothing.
                throw new InvalidOperationException(
                    "The snapshot under the requested keys is owned by instance orchestration " +
                    "(WorkflowForge.Extensions.Instances). Recovery must not resume or overwrite it; " +
                    "use WorkflowInstanceRunner to resume this workflow.");
            }

            try
            {
                // The snapshot is already loaded above; pass it through so resume does not load it a second time.
                return await coordinator.ResumeAsync(
                    snapshot,
                    foundryFactory: () => foundry,
                    workflowFactory: () => workflow,
                    foundryKey: foundryKey,
                    workflowKey: workflowKey,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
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
            catch (WorkflowPersistenceResumeBlockedException)
            {
                throw;
            }
            catch (Exception ex)
            {
                foundry.Logger.LogWarning(ex, "Recovery resume failed, proceeding to fresh execution attempts");
                return false;
            }
        }

        private static async Task ExecuteWithRetriesAsync(
            IWorkflowSmith smith,
            IWorkflow workflow,
            IWorkflowFoundry foundry,
            RecoveryMiddlewareOptions options,
            CancellationToken cancellationToken)
        {
            var attempts = 0;
            Exception? lastEx = null;

            while (attempts < options.MaxRetryAttempts)
            {
                try
                {
                    await smith.ForgeAsync(workflow, foundry, cancellationToken).ConfigureAwait(false);
                    return;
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
                    if (attempts >= options.MaxRetryAttempts)
                        break;

                    var delay = GetRetryDelay(options, attempts);
                    if (options.LogRecoveryAttempts)
                    {
                        foundry.Logger.LogWarning(
                            ex,
                            "Recovery retry attempt {NextAttempt} of {MaxRetryAttempts} scheduled in {DelayMs}ms",
                            attempts + 1,
                            options.MaxRetryAttempts,
                            delay.TotalMilliseconds);
                    }

                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                }
            }

            if (lastEx != null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(lastEx).Throw();
        }

        private static TimeSpan GetRetryDelay(RecoveryMiddlewareOptions options, int attempts)
        {
            if (!options.UseExponentialBackoff)
            {
                return options.BaseDelay;
            }

            var factor = Math.Pow(2, attempts - 1);
            return TimeSpan.FromMilliseconds(options.BaseDelay.TotalMilliseconds * factor);
        }
    }
}
