using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Events;

namespace WorkflowForge.Tests.FoundryTests;

/// <summary>
/// Regression tests for cancellation bookkeeping in the production foundry: cancellation is
/// control flow and must not be recorded as an operation failure.
/// </summary>
public class WorkflowFoundryCancellationBookkeepingShould
{
    [Fact]
    public async Task NotRecordCancellation_AsOperationFailure()
    {
        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundry();

        var failedEvents = new List<OperationFailedEventArgs>();
        foundry.OperationFailed += (_, e) => failedEvents.Add(e);

        using var cts = new CancellationTokenSource();
        var workflow = WorkflowForge.CreateWorkflow("CancellationIsNotFailure")
            .AddOperation("Step1", (_, _) => Task.CompletedTask)
            .AddOperation("Step2", (_, ct) =>
            {
                cts.Cancel();
                ct.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            })
            .Build();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => smith.ForgeAsync(workflow, foundry, cts.Token));

        Assert.Empty(failedEvents);
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.LastFailedIndex));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.LastFailedName));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.LastFailedId));

        // Progress from the completed operation is still tracked.
        Assert.Equal(0, foundry.Properties[FoundryPropertyKeys.LastCompletedIndex]);
    }
}
