using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Operations;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Instances.Tests.TestSupport;
using WorkflowForge.Extensions.Persistence;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.PublishSignalAsyncTests;

public class PublishSignalAsyncShould
{
    [Fact]
    public async Task ThrowArgumentException_GivenEmptySignalName()
    {
        var runner = new WorkflowInstanceRunner(new WorkflowRegistry());

        await Assert.ThrowsAsync<ArgumentException>(() => runner.PublishSignalAsync("  "));
    }

    [Fact]
    public async Task ThrowArgumentException_GivenWhitespaceEventKey()
    {
        var runner = new WorkflowInstanceRunner(new WorkflowRegistry());

        await Assert.ThrowsAsync<ArgumentException>(() => runner.PublishSignalAsync("approve", "  "));
    }

    [Fact]
    public async Task ThrowNotSupportedException_GivenProviderWithoutQueryCapability()
    {
        var provider = new NonQueryPersistenceProvider();
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());
        var runner = new WorkflowInstanceRunner(provider, registry);
        var id = await runner.StartAsync("A", 1);

        await Assert.ThrowsAsync<NotSupportedException>(() => runner.PublishSignalAsync("approve"));
    }

    [Fact]
    public async Task FanOutToAllMatchingWaiters_GivenKeyedPublish()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Fanout", 1, () => WorkflowForge.CreateWorkflow("Fanout")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
            .AddOperation("Done", (foundry, _) =>
            {
                foundry.SetProperty("done", true);
                return Task.CompletedTask;
            })
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add(await runner.StartAsync("Fanout", 1));
        }

        var delivered = await runner.PublishSignalAsync("approve", "order-42");

        Assert.Equal(3, delivered.Count);
        foreach (var id in ids)
        {
            var record = await runner.TryGetAsync(id);
            Assert.Equal(WorkflowInstanceStatus.Completed, record!.Status);
            Assert.True((bool)record.Properties["done"]!);
        }
    }

    [Fact]
    public async Task WakeOnlyKeylessWaiter_GivenPublishWithoutKey()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Keyless", 1, () => WorkflowForge.CreateWorkflow("Keyless")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());
        registry.Register("Keyed", 1, () => WorkflowForge.CreateWorkflow("Keyed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var keylessId = await runner.StartAsync("Keyless", 1);
        var keyedId = await runner.StartAsync("Keyed", 1);

        var delivered = await runner.PublishSignalAsync("approve");

        Assert.Equal(new[] { keylessId }, delivered);
        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(keylessId))!.Status);
        Assert.Equal(WorkflowInstanceStatus.Waiting, (await runner.TryGetAsync(keyedId))!.Status);
    }

    [Fact]
    public async Task WakeOnlyKeyedWaiter_GivenPublishWithKey()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Keyless", 1, () => WorkflowForge.CreateWorkflow("Keyless")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());
        registry.Register("Keyed", 1, () => WorkflowForge.CreateWorkflow("Keyed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var keylessId = await runner.StartAsync("Keyless", 1);
        var keyedId = await runner.StartAsync("Keyed", 1);

        var delivered = await runner.PublishSignalAsync("approve", "order-42");

        Assert.Equal(new[] { keyedId }, delivered);
        Assert.Equal(WorkflowInstanceStatus.Waiting, (await runner.TryGetAsync(keylessId))!.Status);
        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(keyedId))!.Status);
    }

    [Fact]
    public async Task FindNoWaiter_GivenWrongEventKey()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Keyed", 1, () => WorkflowForge.CreateWorkflow("Keyed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Keyed", 1);

        var delivered = await runner.PublishSignalAsync("approve", "order-99");

        Assert.Empty(delivered);
        var record = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Waiting, record!.Status);
        Assert.Equal("order-42", record.ExpectedEventKey);
    }

    [Fact]
    public async Task SkipRunningInstance_GivenPublishWhileWorkflowStillRunning()
    {
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var registry = new WorkflowRegistry();
        registry.Register("Slow", 1, () => WorkflowForge.CreateWorkflow("Slow")
            .AddOperation("Block", async (_, ct) =>
            {
                started.TrySetResult(true);
                await Task.WhenAny(release.Task, Task.Delay(Timeout.Infinite, ct));
            })
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var runTask = runner.StartAsync("Slow", 1);
        await Task.WhenAny(started.Task, Task.Delay(TimeSpan.FromSeconds(30)));

        // The instance is still Running, so the publish is rejected (not buffered).
        var early = await runner.PublishSignalAsync("approve");
        Assert.Empty(early);

        release.TrySetResult(true);
        var id = await runTask;
        var record = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Waiting, record!.Status);

        var delivered = await runner.PublishSignalAsync("approve");
        Assert.Equal(new[] { id }, delivered);
        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(id))!.Status);
    }

    [Fact]
    public async Task DeliverPayloadToEveryWaiter_GivenPublishWithPayload()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Payload", 1, () => WorkflowForge.CreateWorkflow("Payload")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "batch-7"))
            .AddOperation(new CaptureInputOperation("payload"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var first = await runner.StartAsync("Payload", 1);
        var second = await runner.StartAsync("Payload", 1);

        await runner.PublishSignalAsync("approve", "batch-7", payload: "shipped");

        Assert.Equal("shipped", (await runner.TryGetAsync(first))!.Properties["payload"]);
        Assert.Equal("shipped", (await runner.TryGetAsync(second))!.Properties["payload"]);
    }

    [Fact]
    public async Task DeliverExactlyOnce_GivenTwoConcurrentPublishesForOneWaiter()
    {
        var chargeCount = 0;
        var registry = new WorkflowRegistry();
        registry.Register("Race", 1, () => WorkflowForge.CreateWorkflow("Race")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
            .AddOperation("Charge", (foundry, _) =>
            {
                Interlocked.Increment(ref chargeCount);
                foundry.SetProperty("charged", true);
                return Task.CompletedTask;
            })
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Race", 1);

        var first = runner.PublishSignalAsync("approve", "order-42");
        var second = runner.PublishSignalAsync("approve", "order-42");
        var delivered = (await Task.WhenAll(first, second)).SelectMany(d => d).ToList();

        Assert.Single(delivered);
        Assert.Equal(1, chargeCount);
        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(id))!.Status);
    }

    [Fact]
    public async Task KeepDeliveringToOtherWaiters_GivenOneWaiterFailsOnResume()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Failing", 1, () => WorkflowForge.CreateWorkflow("Failing")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "batch-7"))
            .AddOperation("Explode", (_, _) => throw new InvalidOperationException("resume failed"))
            .Build());
        registry.Register("Healthy", 1, () => WorkflowForge.CreateWorkflow("Healthy")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "batch-7"))
            .AddOperation("Done", (foundry, _) =>
            {
                foundry.SetProperty("done", true);
                return Task.CompletedTask;
            })
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var failingId = await runner.StartAsync("Failing", 1);
        var healthyId = await runner.StartAsync("Healthy", 1);

        var aggregate = await Assert.ThrowsAsync<AggregateException>(
            () => runner.PublishSignalAsync("approve", "batch-7"));

        var failure = Assert.Single(aggregate.InnerExceptions);
        Assert.Equal("resume failed", (failure.InnerException ?? failure).Message);
        Assert.Equal(WorkflowInstanceStatus.Failed, (await runner.TryGetAsync(failingId))!.Status);
        Assert.Equal(WorkflowInstanceStatus.Completed, (await runner.TryGetAsync(healthyId))!.Status);
        Assert.True((bool)(await runner.TryGetAsync(healthyId))!.Properties["done"]!);
    }

    /// <summary>Stores the chained input of the previous operation (the wait's payload) on the foundry.</summary>
    private sealed class CaptureInputOperation : WorkflowOperationBase
    {
        private readonly string _propertyName;

        public CaptureInputOperation(string propertyName)
        {
            _propertyName = propertyName;
        }

        public override string Name => "CaptureInput";

        protected override Task<object?> ForgeAsyncCore(
            object? inputData,
            IWorkflowFoundry foundry,
            CancellationToken cancellationToken = default)
        {
            foundry.Properties[_propertyName] = inputData;
            return Task.FromResult(inputData);
        }
    }
}
