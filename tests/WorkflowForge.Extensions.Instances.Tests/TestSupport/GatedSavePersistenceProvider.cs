using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Instances.Tests.TestSupport;

/// <summary>
/// Conditional provider that can hold conditional saves at a gate so a test can force two callers
/// to observe the same version before either save is applied.
/// </summary>
internal sealed class GatedSavePersistenceProvider
    : IWorkflowPersistenceProvider, IWorkflowPersistenceConditionalSave
{
    private readonly InMemoryWorkflowPersistenceProvider _inner = new();
    private readonly TaskCompletionSource<bool> _firstSaveArrived = new();
    private readonly TaskCompletionSource<bool> _secondSaveArrived = new();
    private readonly TaskCompletionSource<bool> _release = new();
    private int _saveArrivals;
    private bool _armed;

    public Task FirstSaveArrived => _firstSaveArrived.Task;
    public Task SecondSaveArrived => _secondSaveArrived.Task;

    public void Arm()
    {
        _armed = true;
    }

    public void Release()
    {
        _release.TrySetResult(true);
    }

    public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
        => _inner.SaveAsync(snapshot, cancellationToken);

    public Task<WorkflowExecutionSnapshot?> TryLoadAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
        => _inner.TryLoadAsync(foundryExecutionId, workflowId, cancellationToken);

    public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
        => _inner.DeleteAsync(foundryExecutionId, workflowId, cancellationToken);

    public async Task<bool> TrySaveIfVersionAsync(
        WorkflowExecutionSnapshot snapshot,
        long expectedVersion,
        CancellationToken cancellationToken = default)
    {
        if (ShouldGate(snapshot))
        {
            var arrival = Interlocked.Increment(ref _saveArrivals);
            (arrival == 1 ? _firstSaveArrived : _secondSaveArrived).TrySetResult(true);
            await _release.Task.ConfigureAwait(false);
        }

        return await _inner.TrySaveIfVersionAsync(snapshot, expectedVersion, cancellationToken).ConfigureAwait(false);
    }

    public Task<long> GetStoredVersionAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
        => _inner.GetStoredVersionAsync(foundryExecutionId, workflowId, cancellationToken);

    private bool ShouldGate(WorkflowExecutionSnapshot snapshot)
    {
        return _armed
            && snapshot.Properties.TryGetValue(InstanceSnapshotKeys.Status, out var status)
            && status?.ToString() == WorkflowInstanceStatus.Running.ToString();
    }
}
