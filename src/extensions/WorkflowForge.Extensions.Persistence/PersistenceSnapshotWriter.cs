using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence
{
    internal static class PersistenceSnapshotWriter
    {
        internal static async Task SaveFoundryStateAsync(
            IWorkflowPersistenceProvider provider,
            IWorkflow foundryWorkflow,
            IWorkflowFoundry foundry,
            CancellationToken cancellationToken,
            int? fallbackNextOperationIndex = null)
        {
            var (foundryKey, workflowKey) = ResolveKeys(foundry, foundryWorkflow);
            var nextIndex = ResolveNextOperationIndex(foundry, foundryWorkflow, fallbackNextOperationIndex);

            // A compensated step that fails while being re-run must not hide later steps that already finished.
            if (PersistenceCompensationState.IsCompensatedOperationIndex(foundry, nextIndex))
            {
                var saved = await provider.TryLoadAsync(foundryKey, workflowKey, cancellationToken).ConfigureAwait(false);
                nextIndex = Math.Max(nextIndex, saved?.NextOperationIndex ?? 0);
            }

            var snapshot = new WorkflowExecutionSnapshot
            {
                FoundryExecutionId = foundryKey,
                WorkflowId = workflowKey,
                WorkflowName = foundryWorkflow.Name,
                NextOperationIndex = nextIndex,
                Properties = PersistenceSnapshotProperties.CloneFromFoundry(foundry.Properties)
            };

            await provider.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);
        }

        private static int ResolveNextOperationIndex(
            IWorkflowFoundry foundry,
            IWorkflow workflow,
            int? fallbackNextOperationIndex)
        {
            if (foundry.Properties.TryGetValue(FoundryPropertyKeys.LastFailedIndex, out var failed)
                && failed is int failedIndex
                && failedIndex >= 0)
            {
                return failedIndex;
            }

            if (fallbackNextOperationIndex.HasValue)
            {
                return Math.Max(0, fallbackNextOperationIndex.Value);
            }

            // No failure was recorded and no in-flight index was supplied. The foundry treats a
            // cancellation as control flow, so a run interrupted mid-step lands here: resume at the
            // interrupted step instead of claiming every operation finished.
            if (foundry.Properties.TryGetValue(FoundryPropertyKeys.LastCompletedIndex, out var completed)
                && completed is int completedIndex
                && completedIndex >= 0
                && completedIndex + 1 >= workflow.Operations.Count)
            {
                return workflow.Operations.Count;
            }

            if (foundry.Properties.TryGetValue(FoundryPropertyKeys.CurrentOperationIndex, out var current)
                && current is int currentIndex
                && currentIndex >= 0)
            {
                return currentIndex;
            }

            return 0;
        }

        private static (Guid foundryKey, Guid workflowKey) ResolveKeys(IWorkflowFoundry foundry, IWorkflow workflow)
        {
            if (foundry.Properties.TryGetValue(PersistenceMiddleware.SnapshotFoundryKey, out var fk)
                && fk is Guid foundryKey
                && foundry.Properties.TryGetValue(PersistenceMiddleware.SnapshotWorkflowKey, out var wk)
                && wk is Guid workflowKey)
            {
                return (foundryKey, workflowKey);
            }

            return (foundry.ExecutionId, workflow.Id);
        }
    }
}