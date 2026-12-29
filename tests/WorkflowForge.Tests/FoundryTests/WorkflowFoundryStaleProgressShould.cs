using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Constants;
using WorkflowForge.Exceptions;
using WorkflowForge.Middleware;

namespace WorkflowForge.Tests.FoundryTests;

/// <summary>
/// Regression tests for stale progress state on foundry re-runs: the properties copy of the
/// progress keys must be reset at the start of every run, mirroring the volatile reset.
/// </summary>
public class WorkflowFoundryStaleProgressShould
{
    [Fact]
    public async Task ClearStaleProgressKeys_WhenFoundryIsReRun()
    {
        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundry();

        var twoOps = WorkflowForge.CreateWorkflow("TwoSteps")
            .AddOperation("A1", (_, _) => Task.CompletedTask)
            .AddOperation("A2", (_, _) => Task.CompletedTask)
            .Build();
        await smith.ForgeAsync(twoOps, foundry);

        Assert.Equal(1, foundry.Properties[FoundryPropertyKeys.LastCompletedIndex]);

        var failingOneOp = WorkflowForge.CreateWorkflow("FailsAtFirstStep")
            .AddOperation("B1", (_, _) => throw new InvalidOperationException("boom"))
            .Build();
        await Assert.ThrowsAsync<WorkflowOperationException>(() => smith.ForgeAsync(failingOneOp, foundry));

        // Progress keys from the earlier run must not survive into this run's properties.
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.LastCompletedIndex));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.LastCompletedName));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.LastCompletedId));

        // The failure of THIS run is still recorded.
        Assert.Equal(0, foundry.Properties[FoundryPropertyKeys.LastFailedIndex]);
        Assert.Equal("B1", foundry.Properties[FoundryPropertyKeys.LastFailedName]);
    }

    [Fact]
    public async Task TrackOnlyThisRunsProgress_WhenFoundryIsReRunSuccessfully()
    {
        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundry();

        var twoOps = WorkflowForge.CreateWorkflow("TwoStepsAgain")
            .AddOperation("A1", (_, _) => Task.CompletedTask)
            .AddOperation("A2", (_, _) => Task.CompletedTask)
            .Build();
        await smith.ForgeAsync(twoOps, foundry);

        var oneOp = WorkflowForge.CreateWorkflow("OneStep")
            .AddOperation("B1", (_, _) => Task.CompletedTask)
            .Build();
        await smith.ForgeAsync(oneOp, foundry);

        Assert.Equal(0, foundry.Properties[FoundryPropertyKeys.LastCompletedIndex]);
        Assert.Equal("B1", foundry.Properties[FoundryPropertyKeys.LastCompletedName]);
    }

    [Fact]
    public async Task ClearStaleErrorProperties_WhenFoundryIsReRun()
    {
        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundry();
        foundry.AddMiddleware(new ErrorHandlingMiddleware(
            Loggers.NullLogger.Instance,
            new Options.Middleware.ErrorHandlingMiddlewareOptions { RethrowExceptions = false }));

        var failingRun = WorkflowForge.CreateWorkflow("ErrorLeavingRun")
            .AddOperation("Boom", (_, _) => throw new InvalidOperationException("boom"))
            .Build();
        await smith.ForgeAsync(failingRun, foundry);

        Assert.True(foundry.Properties.ContainsKey(FoundryPropertyKeys.ErrorMessage));

        var successfulRun = WorkflowForge.CreateWorkflow("CleanRun")
            .AddOperation("Ok", (_, _) => Task.CompletedTask)
            .Build();
        await smith.ForgeAsync(successfulRun, foundry);

        // Error properties recorded by middleware during the failed run must not leak into
        // the next run on the same foundry.
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.ErrorMessage));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.ErrorType));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.ErrorException));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.ErrorTimestamp));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.ErrorStackTrace));
    }

    [Fact]
    public async Task ClearStaleTimeoutProperties_WhenFoundryIsReRun()
    {
        using var smith = WorkflowForge.CreateSmith();
        smith.AddWorkflowMiddleware(new WorkflowTimeoutMiddleware(TimeSpan.FromMilliseconds(100), Loggers.NullLogger.Instance));
        var foundry = smith.CreateFoundry();

        var hangingRun = WorkflowForge.CreateWorkflow("TimeoutRun")
            .AddOperation("Hang", (_, ct) => Task.Delay(Timeout.Infinite, ct))
            .Build();
        await Assert.ThrowsAsync<TimeoutException>(() => smith.ForgeAsync(hangingRun, foundry));

        Assert.True((bool)foundry.Properties[FoundryPropertyKeys.WorkflowTimedOut]!);

        // A per-operation timeout key left by an earlier run must also be swept at run start.
        foundry.Properties["Operation.0:Hang.Timeout"] = true;

        var successfulRun = WorkflowForge.CreateWorkflow("CleanTimeoutRun")
            .AddOperation("Ok", (_, _) => Task.CompletedTask)
            .Build();
        await smith.ForgeAsync(successfulRun, foundry);

        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.WorkflowTimedOut));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.WorkflowTimeoutDuration));
        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.WorkflowTimeoutCancellationToken));
        Assert.False(foundry.Properties.ContainsKey("Operation.0:Hang.Timeout"));
    }
}
