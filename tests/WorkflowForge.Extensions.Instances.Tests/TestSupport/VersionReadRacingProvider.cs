using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Instances.Tests.TestSupport;

/// <summary>
/// Conditional provider that simulates a concurrent writer landing strictly between the
/// runner's version read and its content load — the window that makes a content-first read
/// lose the concurrent write. After the runner reads the stored version, the next content
/// load applies an extra write (bumping the version); a correct (version-first) read must
/// then fail its conditional save instead of overwriting that write.
/// </summary>
internal sealed class VersionReadRacingProvider
    : IWorkflowPersistenceProvider, IWorkflowPersistenceConditionalSave
{
    public const string RacedPropertyKey = "__wf_instance_version_race__";

    private readonly InMemoryWorkflowPersistenceProvider _inner = new();
    private readonly object _gate = new();
    private bool _armed;
    private bool _versionRead;
    private bool _raced;

    public void Arm()
    {
        lock (_gate)
        {
            _armed = true;
            _versionRead = false;
            _raced = false;
        }
    }

    public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
        => _inner.SaveAsync(snapshot, cancellationToken);

    public Task<WorkflowExecutionSnapshot?> TryLoadAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        if (TryArmRace(foundryExecutionId, workflowId))
        {
            var stored = _inner
                .TryLoadAsync(foundryExecutionId, workflowId, CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            if (stored != null)
            {
                stored.Properties[RacedPropertyKey] = "raced";
                _inner.SaveAsync(stored, CancellationToken.None).GetAwaiter().GetResult();
            }
        }

        return _inner.TryLoadAsync(foundryExecutionId, workflowId, cancellationToken);
    }

    public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
        => _inner.DeleteAsync(foundryExecutionId, workflowId, cancellationToken);

    public Task<long> GetStoredVersionAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_armed)
            {
                _versionRead = true;
            }
        }

        return _inner.GetStoredVersionAsync(foundryExecutionId, workflowId, cancellationToken);
    }

    public Task<bool> TrySaveIfVersionAsync(
        WorkflowExecutionSnapshot snapshot,
        long expectedVersion,
        CancellationToken cancellationToken = default)
        => _inner.TrySaveIfVersionAsync(snapshot, expectedVersion, cancellationToken);

    private bool TryArmRace(Guid foundryExecutionId, Guid workflowId)
    {
        lock (_gate)
        {
            if (!_armed || !_versionRead || _raced)
            {
                return false;
            }

            _raced = true;
            return true;
        }
    }
}
