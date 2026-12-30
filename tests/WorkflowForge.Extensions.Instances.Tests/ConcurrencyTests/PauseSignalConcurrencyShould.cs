using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Instances.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.ConcurrencyTests;

public class PauseSignalConcurrencyShould
{
    [Fact]
    public async Task CompleteTwoPauseSignalCycles_GivenConditionalProviderWithoutVersionProperty()
    {
        var provider = new VersionCounterPersistenceProvider();
        var registry = new WorkflowRegistry();
        registry.Register("TwoWaits", 1, () => WorkflowForge.CreateWorkflow("TwoWaits")
            .AddOperation("First", (_, _) => Task.CompletedTask)
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .AddOperation("Second", (_, _) => Task.CompletedTask)
            .AddOperation(new WaitForSignalWorkflowOperation("again"))
            .AddOperation("Done", (_, _) => Task.CompletedTask)
            .Build());
        var runner = new WorkflowInstanceRunner(provider, registry);

        var id = await runner.StartAsync("TwoWaits", 1);

        var firstWait = await runner.TryGetAsync(id);
        Assert.NotNull(firstWait);
        Assert.Equal(WorkflowInstanceStatus.Waiting, firstWait.Status);
        Assert.Equal("go", firstWait.ExpectedSignalName);
        Assert.True(firstWait.ConcurrencyVersion > 0, "Version must come from the provider, not a snapshot property.");

        await runner.SignalAsync(id, "go", payload: 1);

        var secondWait = await runner.TryGetAsync(id);
        Assert.NotNull(secondWait);
        Assert.Equal(WorkflowInstanceStatus.Waiting, secondWait.Status);
        Assert.Equal("again", secondWait.ExpectedSignalName);

        await runner.SignalAsync(id, "again", payload: 2);

        var done = await runner.TryGetAsync(id);
        Assert.NotNull(done);
        Assert.Equal(WorkflowInstanceStatus.Completed, done.Status);
    }
}
