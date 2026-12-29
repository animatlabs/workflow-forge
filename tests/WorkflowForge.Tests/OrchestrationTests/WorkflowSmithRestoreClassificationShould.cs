using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;

namespace WorkflowForge.Tests.OrchestrationTests;

/// <summary>
/// Regression tests for restore classification: only operations that actually implement a
/// custom restore may be marked as compensated for persistence, so a resume does not re-run
/// steps whose restore was the base no-op.
/// </summary>
public class WorkflowSmithRestoreClassificationShould
{
    [Fact]
    public async Task NotMarkTypedOperationCompensated_WhenTypedRestoreIsTheBaseNoOp()
    {
        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundry();

        var workflow = WorkflowForge.CreateWorkflow("TypedNoRestore")
            .AddOperation(new NoRestoreTypedOperation("TypedStep"))
            .AddOperation(new DelegateWorkflowOperation(
                "Fail",
                (_, _, _) => Task.FromException<object?>(new InvalidOperationException("boom"))))
            .Build();

        await Assert.ThrowsAsync<WorkflowOperationException>(() => smith.ForgeAsync(workflow, foundry));

        Assert.False(foundry.Properties.ContainsKey(FoundryPropertyKeys.PersistenceCompensatedIndices));
    }

    [Fact]
    public async Task MarkTypedOperationCompensated_WhenTypedRestoreIsOverridden()
    {
        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundry();
        var restored = false;

        var workflow = WorkflowForge.CreateWorkflow("TypedWithRestore")
            .AddOperation(new CustomRestoreTypedOperation("TypedStep", () => restored = true))
            .AddOperation(new DelegateWorkflowOperation(
                "Fail",
                (_, _, _) => Task.FromException<object?>(new InvalidOperationException("boom"))))
            .Build();

        await Assert.ThrowsAsync<WorkflowOperationException>(() => smith.ForgeAsync(workflow, foundry));

        Assert.True(restored);
        Assert.True(foundry.Properties.TryGetValue(FoundryPropertyKeys.PersistenceCompensatedIndices, out var indices));
        Assert.Equal(new[] { 0 }, ((IEnumerable<int>)indices!).ToArray());
    }

    [Fact]
    public async Task MarkUntypedOperationCompensated_WhenObjectRestoreIsOverridden()
    {
        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundry();
        var restored = false;

        var workflow = WorkflowForge.CreateWorkflow("UntypedWithRestore")
            .AddOperation(new CustomRestoreUntypedOperation("UntypedStep", () => restored = true))
            .AddOperation(new DelegateWorkflowOperation(
                "Fail",
                (_, _, _) => Task.FromException<object?>(new InvalidOperationException("boom"))))
            .Build();

        await Assert.ThrowsAsync<WorkflowOperationException>(() => smith.ForgeAsync(workflow, foundry));

        Assert.True(restored);
        Assert.True(foundry.Properties.TryGetValue(FoundryPropertyKeys.PersistenceCompensatedIndices, out var indices));
        Assert.Equal(new[] { 0 }, ((IEnumerable<int>)indices!).ToArray());
    }

    private sealed class NoRestoreTypedOperation : WorkflowOperationBase<string, string>
    {
        public NoRestoreTypedOperation(string name) => Name = name;

        public override string Name { get; }

        protected override Task<string> ForgeAsyncCore(string inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.FromResult("typed-output");
    }

    private sealed class CustomRestoreTypedOperation : WorkflowOperationBase<string, string>
    {
        private readonly Action _onRestore;

        public CustomRestoreTypedOperation(string name, Action onRestore)
        {
            Name = name;
            _onRestore = onRestore;
        }

        public override string Name { get; }

        protected override Task<string> ForgeAsyncCore(string inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.FromResult("typed-output");

        public override Task RestoreAsync(string outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            _onRestore();
            return Task.CompletedTask;
        }
    }

    private sealed class CustomRestoreUntypedOperation : WorkflowOperationBase
    {
        private readonly Action _onRestore;

        public CustomRestoreUntypedOperation(string name, Action onRestore)
        {
            Name = name;
            _onRestore = onRestore;
        }

        public override string Name { get; }

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.FromResult<object?>(null);

        public override Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            _onRestore();
            return Task.CompletedTask;
        }
    }
}
