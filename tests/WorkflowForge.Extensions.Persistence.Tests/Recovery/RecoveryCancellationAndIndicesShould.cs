using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Recovery;
using WorkflowForge.Extensions.Persistence.Recovery.Options;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.Recovery;

public class RecoveryCancellationAndIndicesShould
{
    [Fact]
    public async Task ThrowOperationCanceledException_GivenCancellationDuringRecovery()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var provider = new InMemoryPersistenceProvider();
        var smith = WorkflowForge.CreateSmith();
        var workflow = WorkflowForge.CreateWorkflow("CancelRecovery")
            .AddOperation("NoOp", (_, _) => Task.CompletedTask)
            .Build();
        using var foundry = WorkflowForge.CreateFoundry("CancelRecovery");

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            smith.ForgeWithRecoveryAsync(
                workflow,
                foundry,
                provider,
                Guid.NewGuid(),
                Guid.NewGuid(),
                new RecoveryMiddlewareOptions { Enabled = true },
                cts.Token));
    }

    [Fact]
    public Task ReExecuteCompensatedStep_GivenIndicesStoredAsList()
        => RunCompensatedIndicesRecoveryTest(new List<int> { 0 });

    [Fact]
    public Task ReExecuteCompensatedStep_GivenIndicesStoredAsIntArray()
        => RunCompensatedIndicesRecoveryTest(new[] { 0 });

    private static async Task RunCompensatedIndicesRecoveryTest(object compensatedIndices)
    {
        var provider = new InMemoryPersistenceProvider();
        var options = new PersistenceOptions { InstanceId = "json-indices", WorkflowKey = "Indices" };
        var foundryKey = PersistenceMiddlewareShould.Deterministic(options.InstanceId!);
        var workflowKey = PersistenceMiddlewareShould.Deterministic(options.WorkflowKey!);

        var executions = 0;
        var workflow = WorkflowForge.CreateWorkflow("Indices")
            .AddOperation("Step0", (_, _) =>
            {
                executions++;
                return Task.FromResult<object?>(null);
            })
            .AddOperation("Step1", (_, _) => Task.FromResult<object?>(null))
            .Build();

        var snapshot = new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = foundryKey,
            WorkflowId = workflowKey,
            WorkflowName = "Indices",
            NextOperationIndex = 1,
            Properties = new Dictionary<string, object?>
            {
                ["__wf_persistence_compensated_indices__"] = compensatedIndices
            }
        };
        await provider.SaveAsync(snapshot);

        using (var foundry = WorkflowForge.CreateFoundry("Indices"))
        {
            foundry.UsePersistence(provider, options);
            var smith = WorkflowForge.CreateSmith();
            await smith.ForgeWithRecoveryAsync(
                workflow,
                foundry,
                provider,
                foundryKey,
                workflowKey,
                new RecoveryMiddlewareOptions { MaxRetryAttempts = 1 });
        }

        Assert.Equal(1, executions);
    }

    private sealed class InMemoryPersistenceProvider : IWorkflowPersistenceProvider
    {
        private readonly Dictionary<(Guid, Guid), WorkflowExecutionSnapshot> _store = new();

        public Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            _store[(snapshot.FoundryExecutionId, snapshot.WorkflowId)] = snapshot;
            return Task.CompletedTask;
        }

        public Task<WorkflowExecutionSnapshot?> TryLoadAsync(Guid f, Guid w, CancellationToken cancellationToken = default)
        {
            _store.TryGetValue((f, w), out var s);
            return Task.FromResult<WorkflowExecutionSnapshot?>(s);
        }

        public Task DeleteAsync(Guid f, Guid w, CancellationToken cancellationToken = default)
        {
            _store.Remove((f, w));
            return Task.CompletedTask;
        }
    }
}