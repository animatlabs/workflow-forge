using System.Collections.Generic;
using System.Linq;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence
{
    internal static class PersistenceSnapshotProperties
    {
        // State that belongs to one run. Carrying it into another run would misreport progress,
        // hand the resumed run a cancellation token from the old one, or block the resumed foundry
        // from registering persistence again.
        private static readonly HashSet<string> RunScopedKeys = new()
        {
            PersistenceMiddleware.MiddlewareRegisteredKey,
            PersistenceMiddleware.RestoredFlagKey,
            PersistenceMiddleware.SnapshotFoundryKey,
            PersistenceMiddleware.SnapshotWorkflowKey,
            PersistenceMiddleware.SnapshotKeysBoundFlag,
            PersistenceMiddleware.LoadedSnapshotKey,
            FoundryPropertyKeys.CurrentOperationIndex,
            FoundryPropertyKeys.WorkflowTimeoutCancellationToken
        };

        // Failure context from the run that crashed. The exception instance is not persistable, and the
        // message/type/timestamp/stack would misdescribe the resumed run, so neither save nor restore
        // carries them.
        private static readonly HashSet<string> ErrorKeys = new()
        {
            FoundryPropertyKeys.ErrorMessage,
            FoundryPropertyKeys.ErrorType,
            FoundryPropertyKeys.ErrorException,
            FoundryPropertyKeys.ErrorTimestamp,
            FoundryPropertyKeys.ErrorStackTrace
        };

        // Useful to anyone reading a snapshot, but stale once a new run starts.
        private static readonly HashSet<string> ProgressKeys = new()
        {
            FoundryPropertyKeys.LastCompletedIndex,
            FoundryPropertyKeys.LastCompletedName,
            FoundryPropertyKeys.LastCompletedId,
            FoundryPropertyKeys.LastFailedIndex,
            FoundryPropertyKeys.LastFailedName,
            FoundryPropertyKeys.LastFailedId
        };

        /// <summary>
        /// Copies saved properties onto a foundry that is about to resume, leaving out state from the earlier run.
        /// </summary>
        internal static void RestoreTo(IWorkflowFoundry foundry, WorkflowExecutionSnapshot snapshot)
        {
            foreach (var kv in snapshot.Properties.Where(kv => !RunScopedKeys.Contains(kv.Key) && !ProgressKeys.Contains(kv.Key) && !ErrorKeys.Contains(kv.Key)))
            {
                foundry.Properties[kv.Key] = Normalize(kv.Key, kv.Value);
            }
        }

        /// <summary>
        /// Copies foundry properties for persistence, leaving out run-scoped state and failure context,
        /// and cloning mutable snapshot metadata (compensated indices).
        /// </summary>
        internal static Dictionary<string, object?> CloneFromFoundry(IReadOnlyDictionary<string, object?> source)
        {
            var clone = new Dictionary<string, object?>(source.Count);
            foreach (var kv in source.Where(kv => !RunScopedKeys.Contains(kv.Key) && !ErrorKeys.Contains(kv.Key)))
            {
                clone[kv.Key] = Normalize(kv.Key, kv.Value);
            }

            return clone;
        }

        private static object? Normalize(string key, object? value)
        {
            return key == FoundryPropertyKeys.PersistenceCompensatedIndices
                ? PersistedValueReader.ReadIndices(value)
                : value;
        }
    }
}