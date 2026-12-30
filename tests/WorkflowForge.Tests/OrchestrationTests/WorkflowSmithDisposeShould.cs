using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;

namespace WorkflowForge.Tests.OrchestrationTests;

/// <summary>
/// Tests for WorkflowSmith Dispose behavior, including event handler cleanup (memory leak prevention).
/// </summary>
public class WorkflowSmithDisposeShould
{
    [Fact]
    public void ClearEventHandlers_GivenSubscribedEventHandlers()
    {
        // Arrange
        var smith = WorkflowForge.CreateSmith();
        smith.WorkflowStarted += (s, e) => { };
        smith.WorkflowCompleted += (s, e) => { };
        smith.WorkflowFailed += (s, e) => { };
        smith.CompensationTriggered += (s, e) => { };
        smith.CompensationCompleted += (s, e) => { };
        smith.OperationRestoreStarted += (s, e) => { };
        smith.OperationRestoreCompleted += (s, e) => { };
        smith.OperationRestoreFailed += (s, e) => { };

        // Act
        smith.Dispose();

        // Assert
        var smithType = smith.GetType();
        var eventNames = new[] { "WorkflowStarted", "WorkflowCompleted", "WorkflowFailed", "CompensationTriggered",
            "CompensationCompleted", "OperationRestoreStarted", "OperationRestoreCompleted", "OperationRestoreFailed" };

        foreach (var eventName in eventNames)
        {
            var field = smithType.GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.True(field != null, $"Expected backing field '{eventName}' not found on {smithType.Name}");
            var value = field.GetValue(smith);
            Assert.True(value == null, $"Event {eventName} backing field should be null after Dispose");
        }
    }

    [Fact]
    public async Task ThrowObjectDisposedException_GivenSubsequentForgeAsyncCall()
    {
        // Arrange
        var smith = WorkflowForge.CreateSmith();
        var workflow = WorkflowForge.CreateWorkflow("Test")
            .AddOperation("Op1", (foundry, ct) => Task.CompletedTask)
            .Build();

        smith.Dispose();

        // Act & Assert
        await Assert.ThrowsAsync<ObjectDisposedException>(() => smith.ForgeAsync(workflow));
    }

    [Fact]
    public void NotThrow_GivenMultipleDisposeCalls()
    {
        // Arrange
        var smith = WorkflowForge.CreateSmith();

        // Act & Assert
        var ex = Record.Exception(() =>
        {
            smith.Dispose();
            smith.Dispose();
            smith.Dispose();
        });
        Assert.Null(ex);
    }

    [Fact]
    public async Task LeaveUserMiddlewareUndisposed_GivenConcurrentDisposeCalls()
    {
        // The smith does not own caller-supplied middleware, matching the foundry contract.
        var middleware = new CountingDisposableMiddleware();
        var smith = WorkflowForge.CreateSmith();
        smith.AddWorkflowMiddleware(middleware);

        using var barrier = new Barrier(2);
        var tasks = new[]
        {
            Task.Run(() =>
            {
                barrier.SignalAndWait();
                smith.Dispose();
            }),
            Task.Run(() =>
            {
                barrier.SignalAndWait();
                smith.Dispose();
            })
        };

        await Task.WhenAll(tasks);

        Assert.Equal(0, middleware.DisposeCount);
        middleware.Dispose();
    }

    private sealed class CountingDisposableMiddleware : IWorkflowMiddleware, IDisposable
    {
        private int _disposeCount;

        public int DisposeCount => Volatile.Read(ref _disposeCount);

        public Task ExecuteAsync(IWorkflow workflow, IWorkflowFoundry foundry, Func<Task> next, CancellationToken cancellationToken = default)
        {
            return next();
        }

        public void Dispose()
        {
            Interlocked.Increment(ref _disposeCount);
        }
    }
}
