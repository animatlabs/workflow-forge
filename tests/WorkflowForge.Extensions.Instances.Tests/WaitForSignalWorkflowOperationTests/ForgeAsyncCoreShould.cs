using System.Threading;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.WaitForSignalWorkflowOperationTests;

public class ForgeAsyncCoreShould
{
    [Fact]
    public async Task ReturnPayload_GivenSignalAlreadyInFoundry()
    {
        using var foundry = WorkflowForge.CreateFoundry("A");
        foundry.Properties[InstancePropertyKeys.SignalPayload("go")] = 42;

        var op = new WaitForSignalWorkflowOperation("go");
        var result = await op.ForgeAsync(null, foundry, CancellationToken.None);

        Assert.Equal(42, result);
        Assert.False(foundry.Properties.ContainsKey(InstancePropertyKeys.SignalPayload("go")));
    }

    [Fact]
    public async Task ThrowWorkflowPausedException_GivenNoPayloadYet()
    {
        using var foundry = WorkflowForge.CreateFoundry("A");
        var op = new WaitForSignalWorkflowOperation("approve");

        await Assert.ThrowsAsync<WorkflowPausedException>(() => op.ForgeAsync(null, foundry));
    }

    [Fact]
    public async Task PauseWithEventKey_GivenKeyedWaitWithoutPayload()
    {
        using var foundry = WorkflowForge.CreateFoundry("A");
        var op = new WaitForSignalWorkflowOperation("approve", "order-42");

        var pause = await Assert.ThrowsAsync<WorkflowPausedException>(() => op.ForgeAsync(null, foundry));

        Assert.Equal("approve", pause.SignalName);
        Assert.Equal("order-42", pause.EventKey);
    }

    [Fact]
    public async Task ReturnPayload_GivenKeyedWaitAndNameAddressedPayload()
    {
        using var foundry = WorkflowForge.CreateFoundry("A");
        foundry.Properties[InstancePropertyKeys.SignalPayload("approve")] = "ok";

        var op = new WaitForSignalWorkflowOperation("approve", "order-42");
        var result = await op.ForgeAsync(null, foundry, CancellationToken.None);

        Assert.Equal("ok", result);
    }

    [Fact]
    public void IncludeEventKeyInName_GivenKeyedWait()
    {
        var keyed = new WaitForSignalWorkflowOperation("approve", "order-42");
        var keyless = new WaitForSignalWorkflowOperation("approve");

        Assert.Equal("WaitFor:approve:order-42", keyed.Name);
        Assert.Equal("WaitFor:approve", keyless.Name);
    }
}