using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Instances.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.ConcurrencyTests;

public class UpdateStatusConcurrencyShould
{
    [Fact]
    public async Task KeepConcurrentWrite_GivenSaveRacesStatusUpdate()
    {
        var provider = new RacingWriterPersistenceProvider();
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

        var record = await runner.TryGetAsync(id);
        Assert.NotNull(record);
        Assert.Equal(WorkflowInstanceStatus.Waiting, record.Status);
        Assert.Equal("go", record.ExpectedSignalName);
        Assert.True(
            record.Properties.ContainsKey(RacingWriterPersistenceProvider.RacedPropertyKey),
            "A write landing between the status load and its save must not be overwritten.");
    }

    [Fact]
    public async Task PersistCompleted_GivenTokenCancelledAfterRunFinishes()
    {
        var registry = new WorkflowRegistry();
        using var cts = new CancellationTokenSource();
        registry.Register("Finish", 1, () => WorkflowForge.CreateWorkflow("Finish")
            .AddOperation("Work", (_, _) =>
            {
                cts.Cancel();
                return Task.CompletedTask;
            })
            .Build());
        var runner = new WorkflowInstanceRunner(registry);

        var id = await runner.StartAsync("Finish", 1, cancellationToken: cts.Token);

        var record = await runner.TryGetAsync(id);
        Assert.NotNull(record);
        Assert.Equal(WorkflowInstanceStatus.Completed, record.Status);
    }
}
