using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Operations;
using WorkflowForge.Testing;

namespace WorkflowForge.Tests.OperationsTests;

/// <summary>
/// Regression tests for output chaining of the action-style delegate factories: side-effect
/// operations must pass their input through so chained workflows keep their data, matching
/// <see cref="ActionWorkflowOperation"/> and the foundry WithOperation adapters.
/// </summary>
public class DelegateWorkflowOperationChainingShould
{
    [Fact]
    public async Task PassInputThrough_GivenFromAction()
    {
        var operation = DelegateWorkflowOperation.FromAction("SideEffect", _ => { });

        using var foundry = new FakeWorkflowFoundry();
        var result = await operation.ForgeAsync("payload", foundry, CancellationToken.None);

        Assert.Equal("payload", result);
    }

    [Fact]
    public async Task PassInputThrough_GivenFromAsyncAction()
    {
        var operation = DelegateWorkflowOperation.FromAsyncAction("SideEffect", _ => Task.CompletedTask);

        using var foundry = new FakeWorkflowFoundry();
        var result = await operation.ForgeAsync("payload", foundry, CancellationToken.None);

        Assert.Equal("payload", result);
    }

    [Fact]
    public async Task PassInputThrough_GivenWorkflowOperationsCreateAction()
    {
        var operation = WorkflowOperations.CreateAction("SideEffect", _ => { });

        using var foundry = new FakeWorkflowFoundry();
        var result = await operation.ForgeAsync("payload", foundry, CancellationToken.None);

        Assert.Equal("payload", result);
    }

    [Fact]
    public async Task PassInputThrough_GivenWorkflowOperationsCreateAsyncAction()
    {
        var operation = WorkflowOperations.CreateAsyncAction("SideEffect", _ => Task.CompletedTask);

        using var foundry = new FakeWorkflowFoundry();
        var result = await operation.ForgeAsync("payload", foundry, CancellationToken.None);

        Assert.Equal("payload", result);
    }

    [Fact]
    public async Task KeepDataFlowing_GivenActionMidChain()
    {
        var workflow = WorkflowForge.CreateWorkflow("ChainWithSideEffect")
            .AddOperation(new DelegateWorkflowOperation<string, string>(
                "Produce", (_, _, _) => Task.FromResult("value")))
            .AddOperation(DelegateWorkflowOperation.FromAction("Log", _ => { }))
            .AddOperation(new DelegateWorkflowOperation<string, string>(
                "Consume", (input, _, _) => Task.FromResult(input)))
            .Build();

        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundry();
        await smith.ForgeAsync(workflow, foundry);

        Assert.Equal("value", foundry.Properties["Operation.2:Consume.Output"]);
    }
}
