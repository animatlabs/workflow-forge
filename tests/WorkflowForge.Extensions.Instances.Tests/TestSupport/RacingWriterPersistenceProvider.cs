using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Instances.Tests.TestSupport;

/// <summary>
/// Conditional provider that simulates a concurrent writer landing between a status read and its save:
/// the first save carrying a Waiting status triggers one extra write to the stored snapshot.
/// </summary>
internal sealed class RacingWriterPersistenceProvider
    : IWorkflowPersistenceProvider, IWorkflowPersistenceConditionalSave
{
    public const string RacedPropertyKey = "__wf_instance_signal__raced";

    private readonly InMemoryWorkflowPersistenceProvider _inner = new();
    private bool _armed;

    public void Arm()
    {
        _armed = true;
    }

    public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        if (ShouldRace(snapshot))
        {
            ApplyRacedWrite(snapshot);
        }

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
        if (ShouldRace(snapshot))
        {
            ApplyRacedWrite(snapshot);
            return Task.FromResult(false);
        }

        return _inner.TrySaveIfVersionAsync(snapshot, expectedVersion, cancellationToken);
    }

    public Task<long> GetStoredVersionAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
        => _inner.GetStoredVersionAsync(foundryExecutionId, workflowId, cancellationToken);

    private bool ShouldRace(WorkflowExecutionSnapshot snapshot)
    {
        if (!_armed)
        {
            return false;
        }

        return snapshot.Properties.TryGetValue(InstanceSnapshotKeys.Status, out var status)
            && status?.ToString() == WorkflowInstanceStatus.Waiting.ToString();
    }

    private void ApplyRacedWrite(WorkflowExecutionSnapshot snapshot)
    {
        _armed = false;
        var stored = _inner
            .TryLoadAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId, CancellationToken.None)
            .GetAwaiter().GetResult();
        if (stored == null)
        {
            return;
        }

        stored.Properties[RacedPropertyKey] = "raced";
        _inner.SaveAsync(stored, CancellationToken.None).GetAwaiter().GetResult();
    }
}
