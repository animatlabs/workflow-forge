using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Loggers;
using WorkflowForge.Options;

namespace WorkflowForge.Tests.OrchestrationTests;

/// <summary>
/// Regression tests for disposing a smith while workflows are queued on the concurrency
/// limiter: queued waiters must observe cancellation instead of hanging or receiving a
/// bare <see cref="ObjectDisposedException"/>.
/// </summary>
public class WorkflowSmithLimiterDisposalShould
{
    [Fact]
    public async Task CancelQueuedWorkflows_WhenSmithIsDisposedWhileTheyWaitToAcquire()
    {
        var options = new WorkflowForgeOptions { MaxConcurrentWorkflows = 1 };
        var smith = new WorkflowSmith(NullLogger.Instance, null, options);
        var firstStarted = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);

        var workflow = WorkflowForge.CreateWorkflow("LimiterDisposal")
            .AddOperation("gate", (_, _) =>
            {
                firstStarted.SetResult(null);
                return releaseFirst.Task;
            })
            .Build();

        var first = smith.ForgeAsync(workflow);
        await firstStarted.Task;

        var second = smith.ForgeAsync(workflow);

        // Wait until the second workflow is counted as a queued waiter. The production code
        // increments this counter before touching the limiter, so disposal now deterministically
        // observes a waiter instead of racing a wall-clock delay.
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (smith.PendingSlotWaits == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(1);
        }

        Assert.Equal(1, smith.PendingSlotWaits);
        smith.Dispose();

        var completed = await Task.WhenAny(second, Task.Delay(TimeSpan.FromSeconds(10)));
        Assert.Same(second, completed);
        await Assert.ThrowsAsync<OperationCanceledException>(() => second);

        // The in-flight workflow is allowed to finish; it must not be dropped or hang.
        releaseFirst.SetResult(null);
        await first;
    }
}
