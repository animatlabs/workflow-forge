using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Tests.TestSupport;
using WorkflowForge.Extensions.Persistence;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.SignalAsyncTests;

public class SignalAsyncShould
{
    [Fact]
    public async Task ThrowArgumentException_GivenEmptySignalName()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation("Noop", (_, _) => Task.CompletedTask)
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("A", 1);

        await Assert.ThrowsAsync<ArgumentException>(() => runner.SignalAsync(id, "  "));
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenUnknownInstance()
    {
        var runner = new WorkflowInstanceRunner(new WorkflowRegistry());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.SignalAsync(Guid.NewGuid(), "go"));
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenInstanceNotWaiting()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation("Noop", (_, _) => Task.CompletedTask)
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("A", 1);

        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.SignalAsync(id, "go"));
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenWrongSignalName()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("A", 1);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.SignalAsync(id, "reject"));
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenWorkflowUnregisteredAtSignalTime()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var waitRegistry = new WorkflowRegistry();
        waitRegistry.Register("Wait", 1, () => WorkflowForge.CreateWorkflow("Wait")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var waitRunner = new WorkflowInstanceRunner(provider, waitRegistry);
        var waitId = await waitRunner.StartAsync("Wait", 1);

        var emptyRegistryRunner = new WorkflowInstanceRunner(provider, new WorkflowRegistry());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => emptyRegistryRunner.SignalAsync(waitId, "go"));
    }

    [Fact]
    public async Task CompleteWaitingInstance_GivenValidSignal()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("A", 1);

        await runner.SignalAsync(id, "go", 99);

        var done = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Completed, done!.Status);
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenConcurrentUpdateOnSignalSave()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var provider = new RejectSignalSavePersistenceProvider();
        var runner = new WorkflowInstanceRunner(provider, registry);
        var id = await runner.StartAsync("A", 1);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.SignalAsync(id, "go"));
    }
}