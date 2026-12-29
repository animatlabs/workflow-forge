using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;
using WorkflowForge.Testing;

namespace WorkflowForge.Tests.OperationsTests;

/// <summary>
/// Regression tests for ForEach child-failure reporting: every child failure must surface,
/// attributed to the ForEach operation, instead of only the first exception.
/// </summary>
public class ForEachWorkflowOperationFailureAggregationShould
{
    [Fact]
    public async Task SurfaceEveryChildFailure_WrappedInWorkflowOperationException()
    {
        var child1 = new DelegateWorkflowOperation(
            "Child1",
            (_, _, _) => Task.FromException<object?>(new InvalidOperationException("child-one")));
        var child2 = new DelegateWorkflowOperation(
            "Child2",
            (_, _, _) => Task.FromException<object?>(new InvalidOperationException("child-two")));

        using var forEach = ForEachWorkflowOperation.CreateSharedInput(new[] { child1, child2 });
        using var foundry = new FakeWorkflowFoundry();

        var ex = await Assert.ThrowsAsync<WorkflowOperationException>(
            () => forEach.ForgeAsync(null, foundry, CancellationToken.None));

        Assert.Equal(forEach.Name, ex.OperationName);
        Assert.Equal(forEach.Id, ex.OperationId);
        Assert.Equal(foundry.ExecutionId, ex.ExecutionId);

        var aggregate = Assert.IsType<AggregateException>(ex.InnerException);
        var messages = aggregate.InnerExceptions.Select(e => e.InnerException?.Message ?? e.Message).ToList();
        Assert.Contains("child-one", messages);
        Assert.Contains("child-two", messages);
        Assert.Equal(2, aggregate.InnerExceptions.Count);
    }

    [Fact]
    public async Task SurfaceSingleChildFailure_WrappedInWorkflowOperationException()
    {
        var child = new DelegateWorkflowOperation(
            "OnlyChild",
            (_, _, _) => Task.FromException<object?>(new InvalidOperationException("child-one")));

        using var forEach = ForEachWorkflowOperation.CreateSharedInput(new[] { child });
        using var foundry = new FakeWorkflowFoundry();

        var ex = await Assert.ThrowsAsync<WorkflowOperationException>(
            () => forEach.ForgeAsync(null, foundry, CancellationToken.None));

        Assert.Equal(forEach.Name, ex.OperationName);
        var inner = Assert.IsType<WorkflowOperationException>(ex.InnerException);
        Assert.Contains("OnlyChild", inner.Message);
    }

    [Fact]
    public async Task PropagateCancellationUnwrapped_WhenCallerCancels()
    {
        using var cts = new CancellationTokenSource();
        var child = new DelegateWorkflowOperation(
            "Child",
            (_, _, ct) =>
            {
                cts.Cancel();
                ct.ThrowIfCancellationRequested();
                return Task.FromResult<object?>(null);
            });

        using var forEach = ForEachWorkflowOperation.CreateSharedInput(new[] { child });
        using var foundry = new FakeWorkflowFoundry();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => forEach.ForgeAsync(null, foundry, cts.Token));
    }
}
