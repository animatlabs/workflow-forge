using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Delivery;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests;

public class ChannelWorkflowSignalDeliveryShould
{
    [Fact]
    public async Task CompleteInstance_GivenEnvelopeOnChannel()
    {
        var registry = new WorkflowRegistry();
        registry.Register("ChannelDemo", 1, () => WorkflowForge.CreateWorkflow("ChannelDemo")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());

        var runner = new WorkflowInstanceRunner(registry);
        using var delivery = new ChannelWorkflowSignalDelivery(runner);

        var id = await runner.StartAsync("ChannelDemo", 1);

        await delivery.DeliverAsync(new WorkflowSignalEnvelope
        {
            InstanceId = id,
            SignalName = "go",
            Payload = 1,
        });

        WorkflowInstanceRecord? record = null;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!cts.Token.IsCancellationRequested)
        {
            record = await runner.TryGetAsync(id, cts.Token);
            if (record?.Status == WorkflowInstanceStatus.Completed)
            {
                break;
            }

            await Task.Delay(15, cts.Token);
        }

        var finalRecord = record ?? await runner.TryGetAsync(id);
        Assert.NotNull(finalRecord);
        Assert.Equal(WorkflowInstanceStatus.Completed, finalRecord!.Status);
    }

    [Fact]
    public async Task KeepDraining_GivenThrowingSignalFailedHandler()
    {
        var registry = new WorkflowRegistry();
        registry.Register("ChannelDemo", 1, () => WorkflowForge.CreateWorkflow("ChannelDemo")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());

        var runner = new WorkflowInstanceRunner(registry);
        using var delivery = new ChannelWorkflowSignalDelivery(runner);
        var id = await runner.StartAsync("ChannelDemo", 1);

        var handlerObservedFailure = new TaskCompletionSource<bool>();
        delivery.SignalFailed = (_, _) =>
        {
            handlerObservedFailure.TrySetResult(true);
            throw new InvalidOperationException("handler boom");
        };

        await delivery.DeliverAsync(new WorkflowSignalEnvelope
        {
            InstanceId = Guid.NewGuid(),
            SignalName = "go",
        });
        await handlerObservedFailure.Task;

        await delivery.DeliverAsync(new WorkflowSignalEnvelope
        {
            InstanceId = id,
            SignalName = "go",
            Payload = 1,
        });

        WorkflowInstanceRecord? finalRecord = null;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!cts.Token.IsCancellationRequested)
        {
            finalRecord = await runner.TryGetAsync(id, cts.Token);
            if (finalRecord?.Status == WorkflowInstanceStatus.Completed)
            {
                break;
            }

            await Task.Delay(15, cts.Token);
        }

        Assert.NotNull(finalRecord);
        Assert.Equal(WorkflowInstanceStatus.Completed, finalRecord!.Status);
    }

    [Fact]
    public async Task NotThrowOnDispose_GivenHandlerFaultedTheDrainLoop()
    {
        var registry = new WorkflowRegistry();
        registry.Register("ChannelDemo", 1, () => WorkflowForge.CreateWorkflow("ChannelDemo")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());

        var runner = new WorkflowInstanceRunner(registry);
        var delivery = new ChannelWorkflowSignalDelivery(runner);
        await runner.StartAsync("ChannelDemo", 1);

        var handlerObservedFailure = new TaskCompletionSource<bool>();
        delivery.SignalFailed = (_, _) =>
        {
            handlerObservedFailure.TrySetResult(true);
            throw new InvalidOperationException("handler boom");
        };

        await delivery.DeliverAsync(new WorkflowSignalEnvelope
        {
            InstanceId = Guid.NewGuid(),
            SignalName = "go",
        });
        await handlerObservedFailure.Task;
        await Task.Delay(100);

        delivery.Dispose();
    }

    [Fact]
    public async Task ThrowObjectDisposed_GivenDeliverAfterDispose()
    {
        var runner = new WorkflowInstanceRunner(new WorkflowRegistry());
        using var delivery = new ChannelWorkflowSignalDelivery(runner);
        delivery.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => delivery.DeliverAsync(new WorkflowSignalEnvelope
        {
            InstanceId = Guid.NewGuid(),
            SignalName = "go",
        }));
    }
}