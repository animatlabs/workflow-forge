using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Instances.Tests.TestSupport;

/// <summary>
/// Conditional-save provider with an internal version counter that — like real database providers —
/// never maintains a concurrency version inside snapshot properties.
/// </summary>
internal sealed class VersionCounterPersistenceProvider
    : IWorkflowPersistenceProvider, IWorkflowPersistenceConditionalSave
{
    private readonly object _gate = new();
    private readonly Dictionary<(Guid Foundry, Guid Workflow), Entry> _entries = new();

    public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (snapshot == null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        lock (_gate)
        {
            var key = (snapshot.FoundryExecutionId, snapshot.WorkflowId);
            var version = _entries.TryGetValue(key, out var existing) ? existing.Version + 1 : 1;
            _entries[key] = new Entry { Snapshot = Clone(snapshot), Version = version };
        }

        return Task.CompletedTask;
    }

    public Task<WorkflowExecutionSnapshot?> TryLoadAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return _entries.TryGetValue((foundryExecutionId, workflowId), out var existing)
                ? Task.FromResult<WorkflowExecutionSnapshot?>(Clone(existing.Snapshot))
                : Task.FromResult<WorkflowExecutionSnapshot?>(null);
        }
    }

    public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _entries.Remove((foundryExecutionId, workflowId));
        }

        return Task.CompletedTask;
    }

    public Task<bool> TrySaveIfVersionAsync(
        WorkflowExecutionSnapshot snapshot,
        long expectedVersion,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (snapshot == null)
        {
            throw new ArgumentNullException(nameof(snapshot));
        }

        lock (_gate)
        {
            var key = (snapshot.FoundryExecutionId, snapshot.WorkflowId);
            if (!_entries.TryGetValue(key, out var existing))
            {
                if (expectedVersion != 0)
                {
                    return Task.FromResult(false);
                }

                _entries[key] = new Entry { Snapshot = Clone(snapshot), Version = 1 };
                return Task.FromResult(true);
            }

            if (existing.Version != expectedVersion)
            {
                return Task.FromResult(false);
            }

            _entries[key] = new Entry { Snapshot = Clone(snapshot), Version = expectedVersion + 1 };
            return Task.FromResult(true);
        }
    }

    public Task<long> GetStoredVersionAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var version = _entries.TryGetValue((foundryExecutionId, workflowId), out var existing)
                ? existing.Version
                : 0;
            return Task.FromResult(version);
        }
    }

    private static WorkflowExecutionSnapshot Clone(WorkflowExecutionSnapshot source)
    {
        return new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = source.FoundryExecutionId,
            WorkflowId = source.WorkflowId,
            WorkflowName = source.WorkflowName,
            NextOperationIndex = source.NextOperationIndex,
            Properties = new Dictionary<string, object?>(source.Properties),
        };
    }

    private sealed class Entry
    {
        public WorkflowExecutionSnapshot Snapshot { get; set; } = null!;
        public long Version { get; set; }
    }
}
