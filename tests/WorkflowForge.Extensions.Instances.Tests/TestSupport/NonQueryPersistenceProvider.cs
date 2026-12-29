using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Instances.Tests.TestSupport;

/// <summary>Plain provider without IWorkflowInstanceQuery, for capability-missing paths.</summary>
internal sealed class NonQueryPersistenceProvider : IWorkflowPersistenceProvider
{
    private readonly Dictionary<(Guid Foundry, Guid Workflow), WorkflowExecutionSnapshot> _store = new();

    public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _store[(snapshot.FoundryExecutionId, snapshot.WorkflowId)] = snapshot;
        return Task.CompletedTask;
    }

    public Task<WorkflowExecutionSnapshot?> TryLoadAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_store.TryGetValue((foundryExecutionId, workflowId), out var snapshot)
            ? snapshot
            : null);
    }

    public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _store.Remove((foundryExecutionId, workflowId));
        return Task.CompletedTask;
    }
}
