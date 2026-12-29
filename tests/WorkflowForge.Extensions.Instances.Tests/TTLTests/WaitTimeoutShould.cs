using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Instances.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.TTLTests;

public class WaitTimeoutShould
{
    [Fact]
    public void ThrowArgumentOutOfRangeException_GivenNonPositiveTimeout()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new WaitForSignalWorkflowOperation("approve", waitTimeout: TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new WaitForSignalWorkflowOperation("approve", waitTimeout: TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public async Task RecordWaitDeadline_GivenPauseOnTimedWait()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Timed", 1, () => WorkflowForge.CreateWorkflow("Timed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", waitTimeout: TimeSpan.FromMinutes(10)))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Timed", 1);

        var record = await runner.TryGetAsync(id);

        Assert.Equal(WorkflowInstanceStatus.Waiting, record!.Status);
        Assert.True(record.Properties.ContainsKey(InstanceSnapshotKeys.WaitingSince));
        Assert.True(record.Properties.ContainsKey(InstancePropertyKeys.WaitTimeout));
    }

    [Fact]
    public async Task RecordPauseInstantWithoutTimeout_GivenPauseOnUntimedWait()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Untimed", 1, () => WorkflowForge.CreateWorkflow("Untimed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Untimed", 1);

        var record = await runner.TryGetAsync(id);

        // Every pause records when it started waiting; only timed waits record a deadline.
        Assert.True(record!.Properties.ContainsKey(InstanceSnapshotKeys.WaitingSince));
        Assert.False(record.Properties.ContainsKey(InstancePropertyKeys.WaitTimeout));
    }

    [Fact]
    public async Task ExpireTimedOutWait_GivenElapsedDeadline()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Timed", 1, () => WorkflowForge.CreateWorkflow("Timed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42", waitTimeout: TimeSpan.FromMilliseconds(1)))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Timed", 1);
        WorkflowInstanceLifecycleEventArgs? failedArgs = null;
        runner.Failed += (_, e) => failedArgs = e;

        await Task.Delay(50);
        var expired = await runner.ExpireTimedOutWaitsAsync();

        Assert.Equal(new[] { id }, expired);
        var record = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Failed, record!.Status);
        // The record keeps what the instance was waiting on when it timed out.
        Assert.Equal("approve", record.ExpectedSignalName);
        Assert.Equal("order-42", record.ExpectedEventKey);

        Assert.NotNull(failedArgs);
        Assert.Equal(WorkflowInstanceTransition.Failed, failedArgs!.Transition);
        Assert.IsType<TimeoutException>(failedArgs.Exception);
    }

    [Fact]
    public async Task KeepWaiting_GivenDeadlineNotYetElapsed()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Timed", 1, () => WorkflowForge.CreateWorkflow("Timed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", waitTimeout: TimeSpan.FromMinutes(10)))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Timed", 1);

        var expired = await runner.ExpireTimedOutWaitsAsync();

        Assert.Empty(expired);
        Assert.Equal(WorkflowInstanceStatus.Waiting, (await runner.TryGetAsync(id))!.Status);
    }

    [Fact]
    public async Task KeepWaiting_GivenWaitWithoutTimeout()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Untimed", 1, () => WorkflowForge.CreateWorkflow("Untimed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Untimed", 1);

        var expired = await runner.ExpireTimedOutWaitsAsync();

        Assert.Empty(expired);
        Assert.Equal(WorkflowInstanceStatus.Waiting, (await runner.TryGetAsync(id))!.Status);
    }

    [Fact]
    public async Task ThrowNotSupportedException_GivenProviderWithoutQueryCapability()
    {
        var provider = new NonQueryPersistenceProvider();
        var registry = new WorkflowRegistry();
        registry.Register("Timed", 1, () => WorkflowForge.CreateWorkflow("Timed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", waitTimeout: TimeSpan.FromMinutes(10)))
            .Build());
        var runner = new WorkflowInstanceRunner(provider, registry);
        await runner.StartAsync("Timed", 1);

        await Assert.ThrowsAsync<NotSupportedException>(() => runner.ExpireTimedOutWaitsAsync());
    }

    [Fact]
    public async Task ClearDeadlineMetadata_GivenSignalBeforeDeadline()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Timed", 1, () => WorkflowForge.CreateWorkflow("Timed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", waitTimeout: TimeSpan.FromMinutes(10)))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Timed", 1);

        await runner.SignalAsync(id, "approve");

        var record = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Completed, record!.Status);
        Assert.False(record.Properties.ContainsKey(InstanceSnapshotKeys.WaitingSince));
        Assert.False(record.Properties.ContainsKey(InstancePropertyKeys.WaitTimeout));
    }

    [Fact]
    public async Task ExpireThroughJsonRoundTrip_GivenSerializedSnapshot()
    {
        var provider = new JsonRoundTripPersistenceProvider();
        var registry = new WorkflowRegistry();
        registry.Register("Timed", 1, () => WorkflowForge.CreateWorkflow("Timed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", waitTimeout: TimeSpan.FromMilliseconds(1)))
            .Build());
        var runner = new WorkflowInstanceRunner(provider, registry);
        var id = await runner.StartAsync("Timed", 1);

        await Task.Delay(50);
        var expired = await runner.ExpireTimedOutWaitsAsync();

        Assert.Equal(new[] { id }, expired);
        Assert.Equal(WorkflowInstanceStatus.Failed, (await runner.TryGetAsync(id))!.Status);
    }
}
