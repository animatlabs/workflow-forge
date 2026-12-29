using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.RunWorkflowAsyncTests;

public class MarkInstanceFailedShould
{
    [Fact]
    public async Task SetStatusFailed_GivenOperationThrows()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Boom", 1, () => WorkflowForge.CreateWorkflow("Boom")
            .AddOperation("Fail", (_, _) => throw new InvalidOperationException("boom"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = Guid.NewGuid();

        await Assert.ThrowsAsync<WorkflowOperationException>(
            () => runner.StartAsync("Boom", 1, instanceId: id));

        var record = await runner.TryGetAsync(id);
        Assert.NotNull(record);
        Assert.Equal(WorkflowInstanceStatus.Failed, record!.Status);
    }
}