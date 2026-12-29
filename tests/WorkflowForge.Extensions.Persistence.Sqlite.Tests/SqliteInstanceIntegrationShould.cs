using System;
using System.Linq;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Persistence.Sqlite.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Sqlite.Tests;

/// <summary>
/// Runner-level integration against a real SQLite file: durable restart, typed payloads across
/// processes, and database-level optimistic concurrency for concurrent signals.
/// </summary>
public class SqliteInstanceIntegrationShould
{
    [Fact]
    public async Task ResumeInstance_GivenNewProviderOverTheSameFile()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var registry = BuildRegistry("RestartDemo", "Done", foundry => foundry.SetProperty("done", true));

            Guid instanceId;
            var provider1 = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var runner1 = new WorkflowInstanceRunner(provider1, registry);
            instanceId = await runner1.StartAsync("RestartDemo", 1, input: 42);
            var waiting = await runner1.TryGetAsync(instanceId);
            Assert.Equal(WorkflowInstanceStatus.Waiting, waiting?.Status);

            // A new provider and runner over the same file is a simulated process restart.
            var provider2 = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var runner2 = new WorkflowInstanceRunner(provider2, registry);
            var restored = await runner2.TryGetAsync(instanceId);
            Assert.Equal(WorkflowInstanceStatus.Waiting, restored?.Status);
            Assert.Equal(42, restored?.Properties["__wf_instance_input__"]);

            await runner2.SignalAsync(instanceId, "continue", payload: true);

            var completed = await runner2.TryGetAsync(instanceId);
            Assert.Equal(WorkflowInstanceStatus.Completed, completed?.Status);
            Assert.NotNull(completed);
            Assert.True(completed!.Properties.TryGetValue("done", out var done) && done is true);
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task RejectDuplicateStart_GivenInstanceSurvivedRestart()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var registry = BuildRegistry("DuplicateDemo", "Done", _ => { });
            var instanceId = Guid.NewGuid();

            var provider1 = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var runner1 = new WorkflowInstanceRunner(provider1, registry);
            await runner1.StartAsync("DuplicateDemo", 1, instanceId: instanceId);

            var provider2 = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var runner2 = new WorkflowInstanceRunner(provider2, registry);
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => runner2.StartAsync("DuplicateDemo", 1, instanceId: instanceId));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task LetExactlyOneSignalWin_GivenTwoConcurrentApprovals()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var chargeCount = 0;
            var registry = new WorkflowRegistry();
            registry.Register("SqliteApprove", 1, () => WorkflowForge.CreateWorkflow("SqliteApprove")
                .AddOperation(new WaitForSignalWorkflowOperation("approve"))
                .AddOperation("Charge", (foundry, _) =>
                {
                    chargeCount++;
                    foundry.SetProperty("charged", true);
                    return Task.CompletedTask;
                })
                .AddOperation("Ship", (foundry, _) =>
                {
                    foundry.SetProperty("shipped", true);
                    return Task.CompletedTask;
                })
                .Build());

            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var runner = new WorkflowInstanceRunner(provider, registry);
            var instanceId = await runner.StartAsync("SqliteApprove", 1);

            var waiting = await runner.TryGetAsync(instanceId);
            Assert.Equal(WorkflowInstanceStatus.Waiting, waiting?.Status);

            var outcomes = await Task.WhenAll(
                TrySignalAsync(runner, instanceId, "approve", "approver-a"),
                TrySignalAsync(runner, instanceId, "approve", "approver-b"));

            Assert.Equal(1, outcomes.Count(won => won));

            var completed = await runner.TryGetAsync(instanceId);
            Assert.Equal(WorkflowInstanceStatus.Completed, completed?.Status);
            // Charge sits after WaitForSignal, so this count proves only the winning resume ran it.
            Assert.Equal(1, chargeCount);
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task ListWaitingInstances_GivenRunnerStartedInstances()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var registry = BuildRegistry("WaitingQueryDemo", "Done", _ => { });

            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var runner = new WorkflowInstanceRunner(provider, registry);
            var first = await runner.StartAsync("WaitingQueryDemo", 1);
            var second = await runner.StartAsync("WaitingQueryDemo", 1);

            var waiting = await provider.FindWaitingAsync();

            var waitingIds = waiting.Select(s => s.FoundryExecutionId).ToList();
            Assert.Contains(first, waitingIds);
            Assert.Contains(second, waitingIds);
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    private static WorkflowRegistry BuildRegistry(
        string workflowName,
        string finalOperationName,
        Action<IWorkflowFoundry> finalOperation)
    {
        var registry = new WorkflowRegistry();
        registry.Register(workflowName, 1, () => WorkflowForge.CreateWorkflow(workflowName)
            .AddOperation(new WaitForSignalWorkflowOperation("continue"))
            .AddOperation(finalOperationName, (foundry, _) =>
            {
                finalOperation(foundry);
                return Task.CompletedTask;
            })
            .Build());
        return registry;
    }

    /// <summary>
    /// Delivers one signal and reports whether it won. The runner reports both losing outcomes
    /// (a concurrent-update conflict and a signal against a non-waiting instance) as plain
    /// <see cref="InvalidOperationException"/>; until a typed conflict exception exists, this
    /// helper is the single place coupled to those messages.
    /// </summary>
    private static async Task<bool> TrySignalAsync(
        WorkflowInstanceRunner runner,
        Guid instanceId,
        string signalName,
        object? payload)
    {
        try
        {
            await runner.SignalAsync(instanceId, signalName, payload);
            return true;
        }
        catch (InvalidOperationException ex) when (
            ex.Message.Contains("Concurrent update", StringComparison.Ordinal)
            || ex.Message.Contains("is not waiting for a signal", StringComparison.Ordinal))
        {
            return false;
        }
    }
}
