using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WorkflowForge.Events;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;
using WorkflowForge.Testing;

namespace WorkflowForge.Tests.TestingTests;

/// <summary>
/// Regression tests for the fake foundry's operation event payloads: the fake must report
/// the operation's input as <c>InputData</c>, matching the production foundry.
/// </summary>
public class FakeWorkflowFoundryEventDataShould
{
    [Fact]
    public async Task ReportOperationInput_AsInputData_OnCompletedEvent()
    {
        var fake = new FakeWorkflowFoundry();
        var completedEvents = new List<OperationCompletedEventArgs>();
        fake.OperationCompleted += (_, e) => completedEvents.Add(e);

        fake.AddOperation(new DelegateWorkflowOperation<string, string>(
            "First", (input, _, _) => Task.FromResult("first")));
        fake.AddOperation(new DelegateWorkflowOperation<string, string>(
            "Second", (input, _, _) => Task.FromResult("second")));

        await fake.ForgeAsync();

        Assert.Equal(2, completedEvents.Count);
        Assert.Null(completedEvents[0].InputData);
        Assert.Equal("first", completedEvents[0].OutputData);
        Assert.Equal("first", completedEvents[1].InputData);
        Assert.Equal("second", completedEvents[1].OutputData);
    }

    [Fact]
    public async Task ReportOperationInput_AsInputData_OnFailedEvent()
    {
        var fake = new FakeWorkflowFoundry();
        var failedEvents = new List<OperationFailedEventArgs>();
        fake.OperationFailed += (_, e) => failedEvents.Add(e);

        fake.AddOperation(new DelegateWorkflowOperation<string, string>(
            "First", (input, _, _) => Task.FromResult("first")));
        fake.AddOperation(new DelegateWorkflowOperation<string, string>(
            "Second", (_, _, _) => throw new InvalidOperationException("boom")));

        await Assert.ThrowsAsync<WorkflowOperationException>(() => fake.ForgeAsync());

        var failed = Assert.Single(failedEvents);
        Assert.Equal("first", failed.InputData);
    }
}
