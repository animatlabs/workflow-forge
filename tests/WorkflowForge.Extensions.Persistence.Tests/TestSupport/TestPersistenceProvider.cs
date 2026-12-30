using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence.Tests.TestSupport;

/// <summary>
/// Stores copies of snapshots and honours cancellation, as a real provider would.
/// The optional transform imitates the type changes a serializer makes.
/// </summary>
internal sealed class TestPersistenceProvider : IWorkflowPersistenceProvider
{
    private readonly ConcurrentDictionary<(Guid, Guid), WorkflowExecutionSnapshot> _store = new();
    private readonly Func<string, object?, object?> _transformOnLoad;

    public TestPersistenceProvider(Func<string, object?, object?>? transformOnLoad = null)
    {
        _transformOnLoad = transformOnLoad ?? ((_, value) => value);
    }

    /// <summary>When set, runs before each save and may throw.</summary>
    public Action<WorkflowExecutionSnapshot>? BeforeSave { get; set; }

    public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        BeforeSave?.Invoke(snapshot);
        _store[(snapshot.FoundryExecutionId, snapshot.WorkflowId)] = Copy(snapshot, (_, value) => value);
        return Task.CompletedTask;
    }

    public Task<WorkflowExecutionSnapshot?> TryLoadAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_store.TryGetValue((foundryExecutionId, workflowId), out var snapshot)
            ? Copy(snapshot, _transformOnLoad)
            : null);
    }

    public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _store.TryRemove((foundryExecutionId, workflowId), out _);
        return Task.CompletedTask;
    }

    private static WorkflowExecutionSnapshot Copy(WorkflowExecutionSnapshot source, Func<string, object?, object?> transform)
    {
        var properties = new Dictionary<string, object?>();
        foreach (var pair in source.Properties)
        {
            var value = pair.Value is List<int> list ? new List<int>(list) : pair.Value;
            properties[pair.Key] = transform(pair.Key, value);
        }

        return new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = source.FoundryExecutionId,
            WorkflowId = source.WorkflowId,
            WorkflowName = source.WorkflowName,
            NextOperationIndex = source.NextOperationIndex,
            Properties = properties
        };
    }
}
