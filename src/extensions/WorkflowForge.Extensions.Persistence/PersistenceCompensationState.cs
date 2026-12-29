using System.Collections.Generic;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence
{
    internal static class PersistenceCompensationState
    {
        internal static bool IsCompensatedOperationIndex(WorkflowExecutionSnapshot? snapshot, int operationIndex)
        {
            return snapshot?.Properties != null
                && snapshot.Properties.TryGetValue(FoundryPropertyKeys.PersistenceCompensatedIndices, out var raw)
                && PersistedValueReader.ReadIndices(raw).Contains(operationIndex);
        }

        internal static bool IsCompensatedOperationIndex(IWorkflowFoundry foundry, int operationIndex)
        {
            return foundry.Properties.TryGetValue(FoundryPropertyKeys.PersistenceCompensatedIndices, out var raw)
                && PersistedValueReader.ReadIndices(raw).Contains(operationIndex);
        }

        internal static void RemoveCompensatedIndex(IWorkflowFoundry foundry, int operationIndex)
        {
            if (!foundry.Properties.TryGetValue(FoundryPropertyKeys.PersistenceCompensatedIndices, out var raw))
            {
                return;
            }

            var indices = PersistedValueReader.ReadIndices(raw);
            indices.Remove(operationIndex);

            if (indices.Count == 0)
            {
                foundry.Properties.TryRemove(FoundryPropertyKeys.PersistenceCompensatedIndices, out _);
            }
            else
            {
                foundry.Properties[FoundryPropertyKeys.PersistenceCompensatedIndices] = indices;
            }
        }
    }
}