using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Events;
using WorkflowForge.Middleware;
using WorkflowForge.Operations;

namespace WorkflowForge.Tests.OrchestrationTests;

/// <summary>
/// Regression tests for failure handling around cancellation: a timeout-triggered
/// cancellation must roll back forged operations like any other failure, and exceptions
/// thrown by workflow middleware outside the foundry pipeline must reach the failure path.
/// Caller-initiated cancellation remains non-compensating (covered by
/// <see cref="WorkflowSmithCancellationCompensationShould"/>).
/// </summary>
public class WorkflowSmithTimeoutCompensationShould
{
    [Fact]
    public async Task CompensateForgedOperations_WhenWorkflowTimeoutCancelsTheRun()
    {
        using var smith = WorkflowForge.CreateSmith();
        smith.AddWorkflowMiddleware(new WorkflowTimeoutMiddleware(TimeSpan.FromMilliseconds(200), Loggers.NullLogger.Instance));

        var failedEvents = new List<WorkflowFailedEventArgs>();
        smith.WorkflowFailed += (_, e) => failedEvents.Add(e);

        var compensationRan = false;
        var workflow = WorkflowForge.CreateWorkflow("TimeoutCompensation")
            .AddOperation(new TrackingOperation("Step1", onRestore: () => compensationRan = true))
            .AddOperation("Hang", (_, ct) => Task.Delay(Timeout.Infinite, ct))
            .Build();

        await Assert.ThrowsAsync<TimeoutException>(() => smith.ForgeAsync(workflow));

        Assert.True(compensationRan);
        Assert.Single(failedEvents);
    }

    [Fact]
    public async Task FireWorkflowFailed_WhenWorkflowMiddlewareThrowsOutsideThePipeline()
    {
        using var smith = WorkflowForge.CreateSmith();
        smith.AddWorkflowMiddleware(new ThrowingMiddleware());

        var failedEvents = new List<WorkflowFailedEventArgs>();
        smith.WorkflowFailed += (_, e) => failedEvents.Add(e);

        var workflow = WorkflowForge.CreateWorkflow("MiddlewareThrows")
            .AddOperation("Noop", (_, _) => Task.CompletedTask)
            .Build();

        await Assert.ThrowsAsync<InvalidOperationException>(() => smith.ForgeAsync(workflow));

        Assert.Single(failedEvents);
    }

    [Fact]
    public async Task NotCompensatePriorRunOperations_WhenReusedFoundryFailsInWorkflowMiddlewareBeforeAnyOperation()
    {
        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundry();

        var restores = 0;
        var firstRun = WorkflowForge.CreateWorkflow("FirstRun")
            .AddOperation(new TrackingOperation("Step1", onRestore: () => restores++))
            .AddOperation(new TrackingOperation("Step2", onRestore: () => restores++))
            .AddOperation(new TrackingOperation("Step3", onRestore: () => restores++))
            .Build();
        await smith.ForgeAsync(firstRun, foundry);

        // A second run on the SAME foundry whose workflow-level middleware throws before any
        // operation executes must not drive compensation with the first run's progress.
        using var failingSmith = WorkflowForge.CreateSmith();
        failingSmith.AddWorkflowMiddleware(new ThrowingMiddleware());
        var secondRun = WorkflowForge.CreateWorkflow("SecondRun")
            .AddOperation("NeverRuns", (_, _) => Task.CompletedTask)
            .Build();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => failingSmith.ForgeAsync(secondRun, foundry));

        Assert.Equal("Middleware rejected the workflow.", exception.Message);
        Assert.Equal(0, restores);
    }

    private sealed class ThrowingMiddleware : IWorkflowMiddleware
    {
        public Task ExecuteAsync(IWorkflow workflow, IWorkflowFoundry foundry, Func<Task> next, CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("Middleware rejected the workflow.");
        }
    }

    private sealed class TrackingOperation : WorkflowOperationBase
    {
        private readonly Action _onRestore;

        public TrackingOperation(string name, Action onRestore)
        {
            Name = name;
            _onRestore = onRestore;
        }

        public override string Name { get; }

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<object?>(null);
        }

        public override Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            _onRestore();
            return Task.CompletedTask;
        }
    }
}
