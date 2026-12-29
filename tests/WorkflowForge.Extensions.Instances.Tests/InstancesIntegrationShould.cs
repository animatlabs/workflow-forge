using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using WorkflowForge.Extensions.Persistence;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests;

public class InstancesIntegrationShould
{
    [Fact]
    public async Task ChargeOnce_GivenJsonBackedProvider()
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

        var runner = new WorkflowInstanceRunner(new JsonRoundTripPersistenceProvider(), registry);
        var id = await runner.StartAsync("Pay", 1);
        await runner.SignalAsync(id, "approve", true);
        Assert.Equal(1, chargeCount);
    }

    [Fact]
    public async Task ContinueInstance_GivenNewRunnerAndSharedProvider()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Demo", 1, () => WorkflowForge.CreateWorkflow("Demo")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());

        var provider = new InMemoryWorkflowPersistenceProvider();
        var runner1 = new WorkflowInstanceRunner(provider, registry);
        var id = await runner1.StartAsync("Demo", 1);

        var runner2 = new WorkflowInstanceRunner(provider, registry);
        await runner2.SignalAsync(id, "go", 1);

        var done = await runner2.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Completed, done!.Status);
    }
}