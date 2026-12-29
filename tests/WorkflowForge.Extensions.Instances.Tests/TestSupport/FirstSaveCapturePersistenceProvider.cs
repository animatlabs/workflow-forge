using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Instances.Tests.TestSupport;

/// <summary>Captures the first snapshot written by the runner or persistence pipeline.</summary>
internal sealed class FirstSaveCapturePersistenceProvider : IWorkflowPersistenceProvider, IWorkflowPersistenceConditionalSave
{
    private readonly InMemoryWorkflowPersistenceProvider _inner = new();

    public WorkflowExecutionSnapshot? FirstSaved { get; private set; }

    public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        Capture(snapshot);
        return _inner.SaveAsync(snapshot, cancellationToken);
    }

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
        Capture(snapshot);
        return _inner.TrySaveIfVersionAsync(snapshot, expectedVersion, cancellationToken);
    }

    public Task<long> GetStoredVersionAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
        => _inner.GetStoredVersionAsync(foundryExecutionId, workflowId, cancellationToken);

    private void Capture(WorkflowExecutionSnapshot snapshot)
    {
        if (FirstSaved == null)
        {
            FirstSaved = snapshot;
        }
    }
}