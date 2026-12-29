using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;
using Xunit;

namespace WorkflowForge.Tests.OrchestrationTests;

public class WorkflowSmithPauseShould
{
    [Fact]
    public async Task NotRunCompensation_GivenWorkflowPausedException()
    {
        var restoreCalled = false;
        var workflow = WorkflowForge.CreateWorkflow("PauseTest")
            .AddOperation(new DelegateWorkflowOperation("Done", (_, _, _) => Task.FromResult<object?>(null),
                restoreFunc: (_, _, _) =>
                {
                    restoreCalled = true;
                    return Task.CompletedTask;
                }))
            .AddOperation(new DelegateWorkflowOperation("Pause", (_, _, _) =>
                throw new WorkflowPausedException("approve")))
            .Build();

        using var foundry = WorkflowForge.CreateFoundry("PauseTest");
        var smith = WorkflowForge.CreateSmith();

        await Assert.ThrowsAsync<WorkflowPausedException>(() => smith.ForgeAsync(workflow, foundry));

        Assert.False(restoreCalled);
    }
}