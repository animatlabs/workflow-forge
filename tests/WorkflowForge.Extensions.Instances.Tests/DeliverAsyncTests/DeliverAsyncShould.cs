using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Delivery;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.DeliverAsyncTests;

public class DeliverAsyncShould
{
    [Fact]
    public async Task CompleteInstance_GivenDirectDelivery()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var delivery = new DirectWorkflowSignalDelivery(runner);
        var id = await runner.StartAsync("A", 1);

        await delivery.DeliverAsync(new WorkflowSignalEnvelope
        {
            InstanceId = id,
            SignalName = "go",
        });

        var done = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Completed, done!.Status);
    }

    [Fact]
    public async Task ThrowArgumentNullException_GivenNullEnvelope()
    {
        var runner = new WorkflowInstanceRunner(new WorkflowRegistry());
        var delivery = new DirectWorkflowSignalDelivery(runner);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => delivery.DeliverAsync(null!));
    }

    [Fact]
    public void ThrowArgumentNullException_GivenNullRunner()
    {
        Assert.Throws<ArgumentNullException>(() => new DirectWorkflowSignalDelivery(null!));
    }

    [Fact]
    public async Task FanOutOnPublish_GivenDirectDeliveryWithoutInstanceId()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Fanout", 1, () => WorkflowForge.CreateWorkflow("Fanout")
            .AddOperation(new WaitForSignalWorkflowOperation("go", "batch-7"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var delivery = new DirectWorkflowSignalDelivery(runner);
        var first = await runner.StartAsync("Fanout", 1);
        var second = await runner.StartAsync("Fanout", 1);

        await delivery.DeliverAsync(new WorkflowSignalEnvelope
        {
            SignalName = "go",
            EventKey = "batch-7",
        });

        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(first))!.Status);
        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(second))!.Status);
    }

    [Fact]
    public async Task DeliverById_GivenEnvelopeWithInstanceIdAndEventKey()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Keyed", 1, () => WorkflowForge.CreateWorkflow("Keyed")
            .AddOperation(new WaitForSignalWorkflowOperation("go", "order-42"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var delivery = new DirectWorkflowSignalDelivery(runner);
        var id = await runner.StartAsync("Keyed", 1);

        // The instance id addresses the target, so the key is extra context, not a filter.
        await delivery.DeliverAsync(new WorkflowSignalEnvelope
        {
            InstanceId = id,
            SignalName = "go",
            EventKey = "order-42",
        });

        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(id))!.Status);
    }
}