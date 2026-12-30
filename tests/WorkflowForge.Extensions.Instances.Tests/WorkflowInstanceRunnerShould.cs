using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests;

public class WorkflowInstanceRunnerShould
{
    [Fact]
    public async Task CompleteInstance_GivenSignalAfterPause()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Approval", 1, () => WorkflowForge.CreateWorkflow("Approval")
            .AddOperation("Charge", (_, _) => Task.CompletedTask)
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .AddOperation("Ship", (_, _) => Task.CompletedTask)
            .Build());

        var runner = new WorkflowInstanceRunner(registry);

        var id = await runner.StartAsync("Approval", 1);

        var waiting = await runner.TryGetAsync(id);
        Assert.NotNull(waiting);
        Assert.Equal(WorkflowInstanceStatus.Waiting, waiting.Status);
        Assert.Equal("approve", waiting.ExpectedSignalName);

        await runner.SignalAsync(id, "approve", payload: true);

        var done = await runner.TryGetAsync(id);
        Assert.NotNull(done);
        Assert.Equal(WorkflowInstanceStatus.Completed, done.Status);
    }

    [Fact]
    public async Task AcceptNullPayload_GivenSignalWithoutPayload()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Approval", 1, () => WorkflowForge.CreateWorkflow("Approval")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());

        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Approval", 1);
        await runner.SignalAsync(id, "approve");
        var done = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Completed, done!.Status);
    }

    [Fact]
    public async Task ChargeOnce_GivenSignalAfterPause()
    {
        var chargeCount = 0;
        var registry = new WorkflowRegistry();
        registry.Register("Pay", 1, () => WorkflowForge.CreateWorkflow("Pay")
            .AddOperation("Charge", (_, _) =>
            {
                chargeCount++;
                return Task.CompletedTask;
            })
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .AddOperation("Ship", (_, _) => Task.CompletedTask)
            .Build());

        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Pay", 1);
        await runner.SignalAsync(id, "approve", true);
        Assert.Equal(1, chargeCount);
    }

    [Fact]
    public async Task ThrowInvalidOperation_GivenDuplicateInstanceId()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());

        var runner = new WorkflowInstanceRunner(registry);
        var id = Guid.NewGuid();
        await runner.StartAsync("A", 1, instanceId: id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.StartAsync("A", 1, instanceId: id));
    }
}