using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.TryResolveTests;

public class TryResolveShould
{
    [Fact]
    public void ReturnFalse_GivenEmptyWorkflowName()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A").Build());

        var found = registry.TryResolve("  ", 1, out var factory);

        Assert.False(found);
        Assert.Null(factory);
    }

    [Fact]
    public void ReturnFalse_GivenUnregisteredWorkflow()
    {
        var registry = new WorkflowRegistry();

        Assert.False(registry.TryResolve("Missing", 1, out _));
    }
}