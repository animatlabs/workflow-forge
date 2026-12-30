using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;

namespace WorkflowForge.Tests.IntegrationTests;

/// <summary>
/// Integration tests for mixed compensation scenarios: LoggingOperation (no-op RestoreAsync)
/// plus restorable operations plus failing operations.
/// </summary>
public class MixedCompensationShould
{
    [Fact]
    public async Task TriggerCompensation_GivenLoggingPlusRestorablePlusFailing()
    {
        // Arrange: LoggingOperation (no-op RestoreAsync) + restorable op + failing op
        var restorableRestoreInvoked = false;
        var workflow = WorkflowForge.CreateWorkflow("MixedCompensation")
            .AddOperation(LoggingOperation.Info("Step1"))
            .AddOperation("RestorableStep", (foundry, ct) => Task.CompletedTask,
                (foundry, ct) =>
                {
                    restorableRestoreInvoked = true;
                    return Task.CompletedTask;
                })
            .AddOperation("FailingStep", (foundry, ct) =>
            {
                throw new InvalidOperationException("Intentional failure");
            })
            .Build();

        using var smith = WorkflowForge.CreateSmith();
        var foundry = WorkflowForge.CreateFoundry("MixedCompensation");

        // Act - Workflow fails, compensation runs (ActionWorkflowOperation wraps in WorkflowOperationException)
        await Assert.ThrowsAsync<WorkflowOperationException>(() => smith.ForgeAsync(workflow, foundry));

        // Assert - Restorable op's restore delegate was invoked; LoggingOperation's no-op RestoreAsync did not throw
        Assert.True(restorableRestoreInvoked);
    }

    [Fact]
    public async Task CompensateInReverseOrder_GivenRestorableThenLoggingThenFailing()
    {
        // Arrange: two restorable operations with a logging no-op between them, then failing
        var restoreOrder = new List<string>();
        var workflow = WorkflowForge.CreateWorkflow("ReverseCompensation")
            .AddOperation("RestorableFirst", (foundry, ct) => Task.CompletedTask,
                (foundry, ct) =>
                {
                    restoreOrder.Add("RestorableFirst");
                    return Task.CompletedTask;
                })
            .AddOperation(LoggingOperation.Info("LogStep"))
            .AddOperation("RestorableSecond", (foundry, ct) => Task.CompletedTask,
                (foundry, ct) =>
                {
                    restoreOrder.Add("RestorableSecond");
                    return Task.CompletedTask;
                })
            .AddOperation("FailingStep", (foundry, ct) =>
            {
                throw new InvalidOperationException("Fail");
            })
            .Build();

        using var smith = WorkflowForge.CreateSmith();
        using var foundry = WorkflowForge.CreateFoundry("ReverseCompensation");

        // Act - ActionWorkflowOperation wraps in WorkflowOperationException
        await Assert.ThrowsAsync<WorkflowOperationException>(() => smith.ForgeAsync(workflow, foundry));

        // Assert - Compensation runs in exact reverse execution order; the logging no-op
        // restore contributes nothing to the list
        Assert.Equal(new[] { "RestorableSecond", "RestorableFirst" }, restoreOrder);
    }
}