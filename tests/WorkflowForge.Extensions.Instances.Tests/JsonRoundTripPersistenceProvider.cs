using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Instances.Tests;

/// <summary>JSON round-trip provider mimicking real storage serializers.</summary>
internal sealed class JsonRoundTripPersistenceProvider : IWorkflowPersistenceProvider, IWorkflowInstanceQuery
{
    private readonly Dictionary<(Guid Foundry, Guid Workflow), byte[]> _store = new();

    public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var json = JsonSerializer.SerializeToUtf8Bytes(snapshot);
        _store[(snapshot.FoundryExecutionId, snapshot.WorkflowId)] = json;
        return Task.CompletedTask;
    }

    public Task<WorkflowExecutionSnapshot?> TryLoadAsync(
        Guid foundryExecutionId,
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_store.TryGetValue((foundryExecutionId, workflowId), out var json))
        {
            return Task.FromResult<WorkflowExecutionSnapshot?>(null);
        }

        var snapshot = JsonSerializer.Deserialize<WorkflowExecutionSnapshot>(json);
        return Task.FromResult(snapshot);
    }

    public Task DeleteAsync(Guid foundryExecutionId, Guid workflowId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _store.Remove((foundryExecutionId, workflowId));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Guid>> FindWaitingAsync(
        string? signalName = null,
        string? eventKey = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var matches = new List<Guid>();
        foreach (var pair in _store.ToList())
        {
            var snapshot = JsonSerializer.Deserialize<WorkflowExecutionSnapshot>(pair.Value);
            if (snapshot == null || !TryGetString(snapshot.Properties, "__wf_instance_status__", out var status)
                || status != "Waiting")
            {
                continue;
            }

            if (signalName == null)
            {
                matches.Add(pair.Key.Foundry);
                continue;
            }

            if (!TryGetString(snapshot.Properties, "__wf_instance_expected_signal__", out var expectedSignal)
                || expectedSignal != signalName)
            {
                continue;
            }

            TryGetString(snapshot.Properties, "__wf_instance_expected_event_key__", out var expectedKey);
            if (!string.Equals(expectedKey, eventKey, StringComparison.Ordinal))
            {
                continue;
            }

            matches.Add(pair.Key.Foundry);
        }

        return Task.FromResult<IReadOnlyList<Guid>>(matches);
    }

    private static bool TryGetString(Dictionary<string, object?> properties, string key, out string? value)
    {
        if (!properties.TryGetValue(key, out var raw) || raw is not JsonElement element
            || element.ValueKind != JsonValueKind.String)
        {
            value = null;
            return false;
        }

        value = element.GetString();
        return value != null;
    }
}