using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Operations;
using WorkflowForge.Testing;

namespace WorkflowForge.Tests.OperationsTests;

/// <summary>
/// Regression tests for Conditional branch state: the branch decision must be captured per
/// execution so a shared operation instance restores the branch that actually ran.
/// </summary>
public class ConditionalWorkflowOperationBranchStateShould
{
    [Fact]
    public async Task RestoreTheForgedBranch_PerFoundry_WhenInstanceIsSharedAcrossRuns()
    {
        var trueRestores = 0;
        var falseRestores = 0;
        var trueOperation = new RestoreCountingOperation("TrueBranch", () => Interlocked.Increment(ref trueRestores));
        var falseOperation = new RestoreCountingOperation("FalseBranch", () => Interlocked.Increment(ref falseRestores));

        var conditional = new ConditionalWorkflowOperation(
            (inputData, _, _) => Task.FromResult("true".Equals(inputData)),
            trueOperation,
            falseOperation);

        var trueFoundry = new FakeWorkflowFoundry();
        var falseFoundry = new FakeWorkflowFoundry();

        await conditional.ForgeAsync("true", trueFoundry, CancellationToken.None);
        await conditional.ForgeAsync("false", falseFoundry, CancellationToken.None);

        // The second forge must not overwrite the first run's branch decision.
        await conditional.RestoreAsync(null, trueFoundry, CancellationToken.None);
        await conditional.RestoreAsync(null, falseFoundry, CancellationToken.None);

        Assert.Equal(1, trueRestores);
        Assert.Equal(1, falseRestores);
    }

    [Fact]
    public async Task RestoreTheLatestBranch_WhenTheSameFoundryIsForgedAgain()
    {
        var trueRestores = 0;
        var falseRestores = 0;
        var trueOperation = new RestoreCountingOperation("TrueBranch", () => Interlocked.Increment(ref trueRestores));
        var falseOperation = new RestoreCountingOperation("FalseBranch", () => Interlocked.Increment(ref falseRestores));

        var conditional = new ConditionalWorkflowOperation(
            (inputData, _, _) => Task.FromResult("true".Equals(inputData)),
            trueOperation,
            falseOperation);

        var foundry = new FakeWorkflowFoundry();
        await conditional.ForgeAsync("true", foundry, CancellationToken.None);
        await conditional.ForgeAsync("false", foundry, CancellationToken.None);

        await conditional.RestoreAsync(null, foundry, CancellationToken.None);

        Assert.Equal(0, trueRestores);
        Assert.Equal(1, falseRestores);
    }

    [Fact]
    public async Task KeepIndependentBranchDecisions_PerFoundryInstance_WhenExecutionIdsCollide()
    {
        var trueRestores = 0;
        var falseRestores = 0;
        var trueOperation = new RestoreCountingOperation("TrueBranch", () => Interlocked.Increment(ref trueRestores));
        var falseOperation = new RestoreCountingOperation("FalseBranch", () => Interlocked.Increment(ref falseRestores));

        var conditional = new ConditionalWorkflowOperation(
            (inputData, _, _) => Task.FromResult("true".Equals(inputData)),
            trueOperation,
            falseOperation);

        // Branch decisions are tracked per foundry instance (weakly), not per execution ID:
        // two distinct foundries that happen to share an ExecutionId must not overwrite each
        // other's decision, and a shared operation must not accumulate entries per execution.
        var sharedExecutionId = Guid.NewGuid();
        var trueFoundry = new FakeWorkflowFoundry { ExecutionId = sharedExecutionId };
        var falseFoundry = new FakeWorkflowFoundry { ExecutionId = sharedExecutionId };

        await conditional.ForgeAsync("true", trueFoundry, CancellationToken.None);
        await conditional.ForgeAsync("false", falseFoundry, CancellationToken.None);

        await conditional.RestoreAsync(null, trueFoundry, CancellationToken.None);
        await conditional.RestoreAsync(null, falseFoundry, CancellationToken.None);

        Assert.Equal(1, trueRestores);
        Assert.Equal(1, falseRestores);
    }

    [Fact]
    public async Task RestoreTheForgedBranch_WhenOneInstanceIsSharedAcrossManyFoundries()
    {
        var trueRestores = 0;
        var falseRestores = 0;
        var trueOperation = new RestoreCountingOperation("TrueBranch", () => Interlocked.Increment(ref trueRestores));
        var falseOperation = new RestoreCountingOperation("FalseBranch", () => Interlocked.Increment(ref falseRestores));

        var conditional = new ConditionalWorkflowOperation(
            (inputData, _, _) => Task.FromResult("true".Equals(inputData)),
            trueOperation,
            falseOperation);

        for (int i = 0; i < 50; i++)
        {
            var expectTrueBranch = i % 2 == 0;
            var foundry = new FakeWorkflowFoundry();

            await conditional.ForgeAsync(expectTrueBranch ? "true" : "false", foundry, CancellationToken.None);
            await conditional.RestoreAsync(null, foundry, CancellationToken.None);
        }

        Assert.Equal(25, trueRestores);
        Assert.Equal(25, falseRestores);
    }

    private sealed class RestoreCountingOperation : WorkflowOperationBase
    {
        private readonly Action _onRestore;

        public RestoreCountingOperation(string name, Action onRestore)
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
