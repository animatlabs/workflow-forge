using System;
using System.Threading;
using System.Threading.Tasks;

namespace WorkflowForge.Extensions.Persistence.Abstractions
{
    /// <summary>
    /// Optional optimistic-concurrency saves for providers that support version checks.
    /// Used by Instances to reject duplicate starts and detect concurrent signal delivery.
    /// The provider's stored version is the single source of truth: callers read it via
    /// <see cref="GetStoredVersionAsync"/> and pass the observed value to
    /// <see cref="TrySaveIfVersionAsync"/>. Snapshot properties carry no version.
    /// </summary>
    public interface IWorkflowPersistenceConditionalSave
    {
        /// <summary>
        /// Saves the snapshot when the stored version for this key equals <paramref name="expectedVersion"/>.
        /// When no snapshot exists, saves only when <paramref name="expectedVersion"/> is <c>0</c>.
        /// On success, the stored version increments and the method returns <c>true</c>.
        /// </summary>
        /// <param name="snapshot">Snapshot to persist.</param>
        /// <param name="expectedVersion">Version the caller observed before mutating state.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns><c>true</c> when the save applied; <c>false</c> on version mismatch.</returns>
        Task<bool> TrySaveIfVersionAsync(
            WorkflowExecutionSnapshot snapshot,
            long expectedVersion,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Returns the current stored version for the snapshot key, or <c>0</c> when no snapshot exists.
        /// The returned value is what a subsequent <see cref="TrySaveIfVersionAsync"/> call must
        /// pass as its <c>expectedVersion</c> to succeed.
        /// </summary>
        /// <param name="foundryExecutionId">Foundry key of the snapshot.</param>
        /// <param name="workflowId">Workflow key of the snapshot.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        Task<long> GetStoredVersionAsync(
            Guid foundryExecutionId,
            Guid workflowId,
            CancellationToken cancellationToken = default);
    }
}
