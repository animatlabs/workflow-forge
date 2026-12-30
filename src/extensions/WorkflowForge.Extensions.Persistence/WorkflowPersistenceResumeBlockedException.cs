using System;
using WorkflowForge.Constants;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence
{
    /// <summary>
    /// Thrown when a workflow snapshot cannot be resumed safely after partial compensation failure.
    /// The snapshot carries a human-readable reason in persistence metadata; do not resume or retry with a fresh forge until state is repaired.
    /// </summary>
    public sealed class WorkflowPersistenceResumeBlockedException : InvalidOperationException
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="WorkflowPersistenceResumeBlockedException"/> class.
        /// </summary>
        /// <param name="message">The reason resume is blocked.</param>
        public WorkflowPersistenceResumeBlockedException(string message)
            : base(message)
        {
        }

        /// <summary>
        /// Throws <see cref="WorkflowPersistenceResumeBlockedException"/> when the snapshot records a failed compensation.
        /// </summary>
        /// <param name="snapshot">Loaded persistence snapshot to inspect.</param>
        /// <exception cref="WorkflowPersistenceResumeBlockedException">The snapshot contains a blocked-resume reason.</exception>
        public static void ThrowIfSnapshotBlocked(WorkflowExecutionSnapshot? snapshot)
        {
            if (snapshot?.Properties == null)
            {
                return;
            }

            if (snapshot.Properties.TryGetValue(FoundryPropertyKeys.PersistenceResumeBlockedReason, out var value)
                && PersistedValueReader.ReadText(value) is { } message)
            {
                throw new WorkflowPersistenceResumeBlockedException(message);
            }
        }
    }
}