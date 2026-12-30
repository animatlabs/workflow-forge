using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;

namespace WorkflowForge.Tests.OrchestrationTests;

/// <summary>
/// Regression tests for workflow disposal: teardown must be best-effort and complete, so one
/// throwing operation must not leak the operations after it.
/// </summary>
public class WorkflowDisposeShould
{
    [Fact]
    public void DisposeLaterOperations_GivenAnEarlierOperationThrowsOnDispose()
    {
        var throwing = new DisposableOperation("Throwing", throwOnDispose: true);
        var later = new DisposableOperation("Later", throwOnDispose: false);
        var workflow = WorkflowForge.CreateWorkflow("DisposeBestEffort")
            .AddOperation(throwing)
            .AddOperation(later)
            .Build();

        var ex = Record.Exception(() => workflow.Dispose());

        // The later operation is disposed even though the earlier one threw.
        Assert.True(later.Disposed);

        // The disposal failure surfaces as an aggregate carrying every thrown exception.
        var aggregate = Assert.IsType<AggregateException>(ex);
        Assert.Contains(aggregate.InnerExceptions, e => e is InvalidOperationException);
    }

    [Fact]
    public void AggregateEveryFailure_GivenMultipleOperationsThrowOnDispose()
    {
        var first = new DisposableOperation("First", throwOnDispose: true);
        var second = new DisposableOperation("Second", throwOnDispose: true);
        var workflow = WorkflowForge.CreateWorkflow("DisposeAggregates")
            .AddOperation(first)
            .AddOperation(second)
            .Build();

        var ex = Assert.Throws<AggregateException>(() => workflow.Dispose());

        Assert.Equal(2, ex.InnerExceptions.Count);
    }

    [Fact]
    public void DisposeAllOperations_GivenNoneThrow()
    {
        var operations = Enumerable.Range(0, 3).Select(i => new DisposableOperation($"Op{i}", throwOnDispose: false)).ToList();
        var builder = WorkflowForge.CreateWorkflow("DisposeAll");
        foreach (var operation in operations)
        {
            builder.AddOperation(operation);
        }
        var workflow = builder.Build();

        workflow.Dispose();

        Assert.All(operations, op => Assert.True(op.Disposed));
    }

    private sealed class DisposableOperation : IWorkflowOperation
    {
        private readonly bool _throwOnDispose;

        public DisposableOperation(string name, bool throwOnDispose)
        {
            Name = name;
            _throwOnDispose = throwOnDispose;
        }

        public Guid Id { get; } = Guid.NewGuid();

        public string Name { get; }

        public bool Disposed { get; private set; }

        public Task<object?> ForgeAsync(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.FromResult<object?>(null);

        public Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public void Dispose()
        {
            Disposed = true;
            if (_throwOnDispose)
                throw new InvalidOperationException($"Disposal of '{Name}' failed.");
        }
    }
}
