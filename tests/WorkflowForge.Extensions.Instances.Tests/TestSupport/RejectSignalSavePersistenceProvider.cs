using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Instances.Tests.TestSupport;

/// <summary>In-memory provider that rejects optimistic saves after the initial create (simulates lost signal races).</summary>
internal sealed class RejectSignalSavePersistenceProvider : IWorkflowPersistenceProvider, IWorkflowPersistenceConditionalSave
{
    private readonly InMemoryWorkflowPersistenceProvider _inner = new();

    public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
        => _inner.SaveAsync(snapshot, cancellationToken);

    public Task<WorkflowExecutionSnapshot?> TryLoadAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
        => _inner.TryLoadAsync(foundryExecutionId, workflowId, cancellationToken);

    public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
        => _inner.DeleteAsync(foundryExecutionId, workflowId, cancellationToken);

    public Task<bool> TrySaveIfVersionAsync(
        WorkflowExecutionSnapshot snapshot,
        long expectedVersion,
        CancellationToken cancellationToken = default)
    {
        if (expectedVersion > 0)
        {
            return Task.FromResult(false);
        }

        return _inner.TrySaveIfVersionAsync(snapshot, expectedVersion, cancellationToken);
    }

    public Task<long> GetStoredVersionAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
        => _inner.GetStoredVersionAsync(foundryExecutionId, workflowId, cancellationToken);
}