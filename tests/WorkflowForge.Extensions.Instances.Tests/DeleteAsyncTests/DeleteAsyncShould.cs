using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.DeleteAsyncTests;

public class DeleteAsyncShould
{
    [Fact]
    public async Task RemoveInstance_GivenDeleteAfterStart()
    {
        var registry = new WorkflowRegistry();
        registry.Register("A", 1, () => WorkflowForge.CreateWorkflow("A")
            .AddOperation(new WaitForSignalWorkflowOperation("go"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("A", 1);

        await runner.DeleteAsync(id);

        Assert.Null(await runner.TryGetAsync(id));
    }
}