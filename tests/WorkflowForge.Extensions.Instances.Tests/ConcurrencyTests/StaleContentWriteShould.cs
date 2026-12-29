using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Instances.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.ConcurrencyTests;

public class StaleContentWriteShould
{
    [Fact]
    public async Task PreserveConcurrentWrite_GivenWriteLandsBetweenVersionAndContentReads()
    {
        var provider = new VersionReadRacingProvider();
        var registry = new WorkflowRegistry();
        registry.Register("Race", 1, () => WorkflowForge.CreateWorkflow("Race")
            .AddOperation("Arm", (_, _) =>
            {
                provider.Arm();
                return Task.CompletedTask;
            })
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(provider, registry);

        var id = await runner.StartAsync("Race", 1);

        // UpdateStatusAsync runs after the workflow pauses. The armed provider writes between
        // its version read and content load; the completed-status save must not clobber it.
        var record = await runner.TryGetAsync(id);
        Assert.NotNull(record);
        Assert.True(
            record.Properties.ContainsKey(VersionReadRacingProvider.RacedPropertyKey),
            "A write landing between the version read and the content load must survive.");
    }

    [Fact]
    public async Task KeepConcurrentWrite_GivenSignalDeliveryRacesVersionRead()
    {
        var provider = new VersionReadRacingProvider();
        var registry = new WorkflowRegistry();
        registry.Register("SignalRace", 1, () => WorkflowForge.CreateWorkflow("SignalRace")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(provider, registry);

        var id = await runner.StartAsync("SignalRace", 1);
        Assert.Equal(WorkflowInstanceStatus.Waiting, (await runner.TryGetAsync(id))!.Status);

        provider.Arm();
        var conflict = await Assert.ThrowsAsync<InvalidOperationException>(() => runner.SignalAsync(id, "go"));
        Assert.Contains("Concurrent update detected", conflict.Message);

        var stored = await runner.TryGetAsync(id);
        Assert.NotNull(stored);
        Assert.True(
            stored.Properties.ContainsKey(VersionReadRacingProvider.RacedPropertyKey),
            "The stale signal delivery must not overwrite the concurrent write.");
        Assert.Equal(WorkflowInstanceStatus.Waiting, stored.Status);
    }
}
