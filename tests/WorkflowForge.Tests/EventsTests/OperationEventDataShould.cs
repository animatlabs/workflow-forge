using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WorkflowForge.Events;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;

namespace WorkflowForge.Tests.EventsTests;

/// <summary>
/// Regression tests for the documented <c>InputData</c> payload on the production foundry's
/// operation lifecycle events: the events must carry the input the operation received.
/// </summary>
public class OperationEventDataShould
{
    [Fact]
    public async Task PopulateInputData_OnOperationStartedAndCompletedEvents()
    {
        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundry();

        var startedEvents = new List<OperationStartedEventArgs>();
        var completedEvents = new List<OperationCompletedEventArgs>();
        foundry.OperationStarted += (_, e) => startedEvents.Add(e);
        foundry.OperationCompleted += (_, e) => completedEvents.Add(e);

        var workflow = WorkflowForge.CreateWorkflow("OperationInputData")
            .AddOperation(new DelegateWorkflowOperation<string, string>(
                "First", (input, _, _) => Task.FromResult("first")))
            .AddOperation(new DelegateWorkflowOperation<string, string>(
                "Second", (input, _, _) => Task.FromResult("second")))
            .Build();

        await smith.ForgeAsync(workflow, foundry);

        Assert.Equal(2, startedEvents.Count);
        Assert.Equal(2, completedEvents.Count);

        // The first operation receives the initial (null) input.
        Assert.Null(startedEvents[0].InputData);
        Assert.Null(completedEvents[0].InputData);
        Assert.Equal("first", completedEvents[0].OutputData);

        // The second operation receives the first operation's output.
        Assert.Equal("first", startedEvents[1].InputData);
        Assert.Equal("first", completedEvents[1].InputData);
        Assert.Equal("second", completedEvents[1].OutputData);
    }

    [Fact]
    public async Task PopulateInputData_OnOperationFailedEvent()
    {
        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundry();

        var failedEvents = new List<OperationFailedEventArgs>();
        foundry.OperationFailed += (_, e) => failedEvents.Add(e);

        var workflow = WorkflowForge.CreateWorkflow("OperationFailedInputData")
            .AddOperation(new DelegateWorkflowOperation<string, string>(
                "First", (input, _, _) => Task.FromResult("first")))
            .AddOperation(new DelegateWorkflowOperation<string, string>(
                "Second", (_, _, _) => throw new InvalidOperationException("boom")))
            .Build();

        await Assert.ThrowsAsync<WorkflowOperationException>(() => smith.ForgeAsync(workflow, foundry));

        var failed = Assert.Single(failedEvents);
        Assert.Equal("first", failed.InputData);
    }
}
