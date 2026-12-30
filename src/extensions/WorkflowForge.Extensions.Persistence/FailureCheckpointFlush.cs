using System;
using System.Threading;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence
{
    /// <summary>
    /// Re-saves the failure checkpoint when the foundry lease ends so the stored snapshot reflects
    /// what compensation actually undid. The middleware saves a failure checkpoint before compensation
    /// runs (so a crash during compensation still leaves a checkpoint); compensation finishes after the
    /// operation pipeline has unwound, so the corrected state — undo marks and resume-blocked reasons —
    /// only becomes durable when this flush writes it.
    /// </summary>
    /// <remarks>
    /// The flush blocks on the provider because the foundry lease ends synchronously; providers must not
    /// require a captured SynchronizationContext, like the compensation-completed handler in
    /// <see cref="PersistenceSmithExtensions.EnableCompensationCheckpointing"/>. Storage failures are logged
    /// and swallowed: the pre-compensation checkpoint from the middleware catch is already stored.
    /// </remarks>
    internal sealed class FailureCheckpointFlush : IDisposable
    {
        private readonly IWorkflowPersistenceProvider _provider;
        private readonly IWorkflowFoundry _foundry;
        private IWorkflow? _workflow;
        private int _fallbackNextIndex;
        private int _armed;

        internal FailureCheckpointFlush(IWorkflowPersistenceProvider provider, IWorkflowFoundry foundry)
        {
            _provider = provider ?? throw new ArgumentNullException(nameof(provider));
            _foundry = foundry ?? throw new ArgumentNullException(nameof(foundry));
        }

        /// <summary>
        /// Arms the flush and records the workflow whose failure checkpoint must be corrected, along with
        /// the index to resume at when the foundry recorded no failure (a cancellation the foundry treats
        /// as control flow).
        /// </summary>
        internal void Arm(IWorkflow workflow, int fallbackNextIndex)
        {
            _workflow = workflow ?? throw new ArgumentNullException(nameof(workflow));
            _fallbackNextIndex = fallbackNextIndex;
            Volatile.Write(ref _armed, 1);
        }

        /// <summary>Disarms the flush; the workflow completed, so no failure checkpoint remains to correct.</summary>
        internal void Disarm()
        {
            Volatile.Write(ref _armed, 0);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _armed, 0) == 0)
            {
                return;
            }

            var workflow = _workflow;
            if (workflow == null)
            {
                return;
            }

            try
            {
                PersistenceSnapshotWriter.SaveFoundryStateAsync(_provider, workflow, _foundry, CancellationToken.None, _fallbackNextIndex)
                    .ConfigureAwait(false)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (Exception ex)
            {
                _foundry.Logger.LogError(ex, "Failed to save the post-compensation failure checkpoint");
            }
        }
    }
}
