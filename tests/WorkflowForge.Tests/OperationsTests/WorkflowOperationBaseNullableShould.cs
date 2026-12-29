using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Operations;
using WorkflowForge.Testing;

namespace WorkflowForge.Tests.OperationsTests;

/// <summary>
/// Regression tests for typed operations over nullable value types: null is a representable
/// value for <c>int?</c>-style payloads and must be accepted by the untyped adapter in both
/// forge and restore (the path the production foundry uses).
/// </summary>
public class WorkflowOperationBaseNullableShould
{
    [Fact]
    public async Task AcceptNullInput_GivenNullableValueTypeInput()
    {
        IWorkflowOperation operation = new NullableIntOperation();

        using var foundry = new FakeWorkflowFoundry();
        var result = await operation.ForgeAsync(null, foundry, CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task AcceptNonNullInput_GivenNullableValueTypeInput()
    {
        IWorkflowOperation operation = new NullableIntOperation();

        using var foundry = new FakeWorkflowFoundry();
        var result = await operation.ForgeAsync(42, foundry, CancellationToken.None);

        Assert.Equal(42, result);
    }

    [Fact]
    public async Task AcceptNullOutput_GivenNullableValueTypeRestore()
    {
        var typed = new NullableIntOperation();
        var restored = false;
        typed.OnRestore = _ => restored = true;
        IWorkflowOperation operation = typed;

        using var foundry = new FakeWorkflowFoundry();
        await operation.RestoreAsync(null, foundry, CancellationToken.None);

        Assert.True(restored);
    }

    private sealed class NullableIntOperation : WorkflowOperationBase<int?, int?>
    {
        public Action<int?>? OnRestore { get; set; }

        public override string Name => "NullableIntOperation";

        protected override Task<int?> ForgeAsyncCore(int? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(inputData);
        }

        public override Task RestoreAsync(int? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            OnRestore?.Invoke(outputData);
            return Task.CompletedTask;
        }
    }
}
