using System;
using WorkflowForge.Extensions.Instances.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.WaitForSignalWorkflowOperationTests;

public class ConstructorShould
{
    [Fact]
    public void ThrowArgumentNullException_GivenNullSignalName()
    {
        Assert.Throws<ArgumentNullException>(() => new WaitForSignalWorkflowOperation(null!));
    }

    [Fact]
    public void ThrowArgumentException_GivenWhitespaceSignalName()
    {
        Assert.Throws<ArgumentException>(() => new WaitForSignalWorkflowOperation("   "));
    }

    [Fact]
    public void AcceptNullEventKey_ByDefault()
    {
        var op = new WaitForSignalWorkflowOperation("approve");

        Assert.Null(op.EventKey);
    }

    [Fact]
    public void ThrowArgumentException_GivenWhitespaceEventKey()
    {
        Assert.Throws<ArgumentException>(() => new WaitForSignalWorkflowOperation("approve", "   "));
    }
}