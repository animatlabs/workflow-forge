using System;
using WorkflowForge.Extensions.Instances;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.InstancePropertyKeysTests;

public class SignalPayloadShould
{
    [Fact]
    public void ReturnKey_GivenValidSignalName()
    {
        var key = InstancePropertyKeys.SignalPayload("approve");
        Assert.Equal("__wf_instance_signal__approve", key);
    }

    [Fact]
    public void ThrowArgumentException_GivenWhitespaceSignalName()
    {
        Assert.Throws<ArgumentException>(() => InstancePropertyKeys.SignalPayload("  "));
    }
}