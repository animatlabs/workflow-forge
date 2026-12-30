using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Persistence;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.WorkflowInstanceRunnerConstructorTests;

public class WorkflowInstanceRunnerShould
{
    [Fact]
    public void ThrowArgumentNullException_GivenNullProvider()
    {
        var registry = new WorkflowRegistry();
        Assert.Throws<ArgumentNullException>(
            () => new WorkflowInstanceRunner(null!, registry, () => WorkflowForge.CreateSmith()));
    }

    [Fact]
    public void ThrowArgumentNullException_GivenNullRegistry()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        Assert.Throws<ArgumentNullException>(
            () => new WorkflowInstanceRunner(provider, null!, () => WorkflowForge.CreateSmith()));
    }

    [Fact]
    public void ThrowArgumentNullException_GivenNullSmithFactory()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var registry = new WorkflowRegistry();
        Assert.Throws<ArgumentNullException>(
            () => new WorkflowInstanceRunner(provider, registry, null!));
    }

    [Fact]
    public async Task InvokeConfigureFoundry_GivenCallbackRegistered()
    {
        IWorkflowFoundry? capturedFoundry = null;
        Guid capturedId = Guid.Empty;
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation("Done", (_, _) => Task.CompletedTask)
            .Build());

        var runner = new WorkflowInstanceRunner(
            new InMemoryWorkflowPersistenceProvider(),
            registry,
            () => WorkflowForge.CreateSmith(),
            (foundry, instanceId) =>
            {
                capturedFoundry = foundry;
                capturedId = instanceId;
            });

        var id = await runner.StartAsync("A", 1);

        Assert.Equal(id, capturedId);
        Assert.NotNull(capturedFoundry);
    }
}