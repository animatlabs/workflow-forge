using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;
using WorkflowForge.Operations;
using WorkflowForge.Testing;

namespace WorkflowForge.Tests.OperationsTests;

/// <summary>
/// Regression tests for failure attribution in the conditional operation: condition and
/// branch failures must surface in the suite's <see cref="WorkflowOperationException"/>
/// envelope, and typed conditions must reject mismatched input with a descriptive error
/// instead of a raw cast failure.
/// </summary>
public class ConditionalWorkflowOperationFailureEnvelopeShould
{
    [Fact]
    public async Task WrapConditionFailure_InWorkflowOperationException()
    {
        var conditional = new ConditionalWorkflowOperation(
            (_, _, _) => Task.FromException<bool>(new InvalidOperationException("condition blew up")),
            new NoopOperation("TrueBranch"));

        using var foundry = new FakeWorkflowFoundry();
        var ex = await Assert.ThrowsAsync<WorkflowOperationException>(
            () => conditional.ForgeAsync(null, foundry, CancellationToken.None));

        Assert.Equal(conditional.Name, ex.OperationName);
        Assert.IsType<InvalidOperationException>(ex.InnerException);
    }

    [Fact]
    public async Task WrapBranchFailure_InWorkflowOperationException()
    {
        var conditional = new ConditionalWorkflowOperation(
            (_, _, _) => Task.FromResult(true),
            new DelegateWorkflowOperation(
                "TrueBranch",
                (_, _, _) => Task.FromException<object?>(new InvalidOperationException("branch blew up"))));

        using var foundry = new FakeWorkflowFoundry();
        var ex = await Assert.ThrowsAsync<WorkflowOperationException>(
            () => conditional.ForgeAsync(null, foundry, CancellationToken.None));

        Assert.Equal(conditional.Name, ex.OperationName);
        // The branch operation wraps its own failure; the conditional envelope carries it.
        var branchEnvelope = Assert.IsType<WorkflowOperationException>(ex.InnerException);
        Assert.Equal("TrueBranch", branchEnvelope.OperationName);
        Assert.IsType<InvalidOperationException>(branchEnvelope.InnerException);
    }

    [Fact]
    public async Task PropagateCancellationUnwrapped_WhenConditionIsCancelled()
    {
        using var cts = new CancellationTokenSource();
        var conditional = new ConditionalWorkflowOperation(
            (_, _, ct) =>
            {
                cts.Cancel();
                ct.ThrowIfCancellationRequested();
                return Task.FromResult(true);
            },
            new NoopOperation("TrueBranch"));

        using var foundry = new FakeWorkflowFoundry();
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => conditional.ForgeAsync(null, foundry, cts.Token));
    }

    [Fact]
    public async Task RejectMismatchedTypedInput_WithDescriptiveError()
    {
        var conditional = ConditionalWorkflowOperation.CreateTyped<string>(
            (input, _, _) => Task.FromResult(input.Length > 0),
            new NoopOperation("TrueBranch"));

        using var foundry = new FakeWorkflowFoundry();
        var ex = await Assert.ThrowsAsync<WorkflowOperationException>(
            () => conditional.ForgeAsync(42, foundry, CancellationToken.None));

        Assert.NotEqual("Unable to cast object of type 'System.Int32' to type 'System.String'.", ex.Message);
        Assert.Contains("ConditionalOperation", ex.Message);
    }

    private sealed class NoopOperation : WorkflowOperationBase
    {
        public NoopOperation(string name) => Name = name;

        public override string Name { get; }

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.FromResult<object?>(null);
    }
}
