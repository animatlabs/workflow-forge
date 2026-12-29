using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.RegisterTests;

public class RegisterShould
{
    [Fact]
    public void ThrowArgumentException_GivenEmptyWorkflowName()
    {
        var registry = new WorkflowRegistry();

        Assert.Throws<ArgumentException>(
            () => registry.Register("  ", 1, () => WorkflowForge.CreateWorkflow("x").Build()));
    }

    [Fact]
    public void ThrowArgumentNullException_GivenNullFactory()
    {
        var registry = new WorkflowRegistry();

        Assert.Throws<ArgumentNullException>(() => registry.Register("A", 1, null!));
    }

    [Fact]
    public void ThrowArgumentOutOfRangeException_GivenVersionBelowOne()
    {
        var registry = new WorkflowRegistry();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => registry.Register("A", 0, () => WorkflowForge.CreateWorkflow("x").Build()));
    }

    [Fact]
    public void OverwriteFactory_GivenSameNameAndVersion()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("First")
            .AddOperation("Noop", (_, _) => Task.CompletedTask)
            .Build());
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("Second")
            .AddOperation("Noop", (_, _) => Task.CompletedTask)
            .Build());

        Assert.True(registry.TryResolve("A", 1, out var factory));
        Assert.Equal("Second", factory!().Name);
    }
}