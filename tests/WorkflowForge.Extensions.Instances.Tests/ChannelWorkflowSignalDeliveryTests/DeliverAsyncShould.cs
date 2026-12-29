using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Delivery;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.ChannelWorkflowSignalDeliveryTests;

public class DeliverAsyncShould
{
    [Fact]
    public async Task ThrowArgumentNullException_GivenNullEnvelope()
    {
        var runner = new WorkflowInstanceRunner(new WorkflowRegistry());
        using var delivery = new ChannelWorkflowSignalDelivery(runner);

        await Assert.ThrowsAsync<ArgumentNullException>(() => delivery.DeliverAsync(null!));
    }

    [Fact]
    public async Task ThrowObjectDisposedException_GivenDeliveryAfterDispose()
    {
        var runner = new WorkflowInstanceRunner(new WorkflowRegistry());
        var delivery = new ChannelWorkflowSignalDelivery(runner);
        delivery.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => delivery.DeliverAsync(new WorkflowSignalEnvelope
            {
                InstanceId = Guid.NewGuid(),
                SignalName = "go",
            }));
    }

    [Fact]
    public async Task InvokeSignalFailed_GivenInvalidInstance()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A").Build());
        var runner = new WorkflowInstanceRunner(registry);
        using var delivery = new ChannelWorkflowSignalDelivery(runner);
        Exception? failed = null;
        delivery.SignalFailed = (_, ex) => failed = ex;

        await delivery.DeliverAsync(new WorkflowSignalEnvelope
        {
            InstanceId = Guid.NewGuid(),
            SignalName = "go",
        });

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (failed == null && !cts.Token.IsCancellationRequested)
        {
            await Task.Delay(20, cts.Token);
        }

        Assert.NotNull(failed);
    }

    [Fact]
    public void ThrowArgumentOutOfRangeException_GivenZeroCapacity()
    {
        var runner = new WorkflowInstanceRunner(new WorkflowRegistry());
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChannelWorkflowSignalDelivery(runner, capacity: 0));
    }

    [Fact]
    public async Task CompleteInstance_GivenQueuedEnvelope()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        using var delivery = new ChannelWorkflowSignalDelivery(runner);
        var id = await runner.StartAsync("A", 1);

        await delivery.DeliverAsync(new WorkflowSignalEnvelope
        {
            InstanceId = id,
            SignalName = "go",
        });

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        WorkflowInstanceStatus status;
        do
        {
            var record = await runner.TryGetAsync(id);
            status = record!.Status;
            if (status == WorkflowInstanceStatus.Completed)
            {
                break;
            }

            await Task.Delay(25, cts.Token);
        }
        while (!cts.Token.IsCancellationRequested);

        var done = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Completed, done!.Status);
    }

    [Fact]
    public async Task FanOutOnPublish_GivenQueuedEnvelopeWithoutInstanceId()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Fanout", 1, () => WorkflowForge.CreateWorkflow("Fanout")
            .AddOperation(new WaitForSignalWorkflowOperation("go", "batch-7"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        using var delivery = new ChannelWorkflowSignalDelivery(runner);
        var first = await runner.StartAsync("Fanout", 1);
        var second = await runner.StartAsync("Fanout", 1);

        await delivery.DeliverAsync(new WorkflowSignalEnvelope
        {
            SignalName = "go",
            EventKey = "batch-7",
        });

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!cts.Token.IsCancellationRequested
            && (await runner.TryGetAsync(first))!.Status != WorkflowInstanceStatus.Completed)
        {
            await Task.Delay(25, cts.Token);
        }

        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(first))!.Status);
        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(second))!.Status);
    }

    [Fact]
    public async Task DrainBufferedEnvelopes_GivenDispose()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var delivery = new ChannelWorkflowSignalDelivery(runner);
        var id = await runner.StartAsync("A", 1);
        var failed = 0;
        delivery.SignalFailed = (_, _) => Interlocked.Increment(ref failed);

        for (var i = 0; i < 5; i++)
        {
            await delivery.DeliverAsync(new WorkflowSignalEnvelope
            {
                InstanceId = id,
                SignalName = "go",
            });
        }

        delivery.Dispose();

        // The first envelope completes the instance; the other four are still drained and
        // rejected because the instance is no longer waiting. Nothing is dropped silently.
        Assert.Equal(4, Volatile.Read(ref failed));
        var record = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Completed, record!.Status);
    }
}