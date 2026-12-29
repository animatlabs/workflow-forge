using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;

namespace WorkflowForge.Tests.FoundryTests;

/// <summary>
/// Regression tests for the public <see cref="IWorkflowSmith.CreateFoundryWithData"/> ownership
/// contract: the caller supplies the dictionary, so disposing the foundry must not clear it.
/// </summary>
public class CreateFoundryWithDataOwnershipShould
{
    [Fact]
    public async Task PreserveCallerDictionary_WhenCreatedFoundryIsDisposed()
    {
        var data = new ConcurrentDictionary<string, object?>();
        data["Input"] = "in";

        var workflow = WorkflowForge.CreateWorkflow("PublicCreateFoundryWithDataOwnership")
            .AddOperation("write", (foundry, _) =>
            {
                foundry.Properties["Output"] = "out";
                return Task.CompletedTask;
            })
            .Build();

        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundryWithData(data);
        await smith.ForgeAsync(workflow, foundry);
        foundry.Dispose();

        Assert.Equal("in", data["Input"]);
        Assert.Equal("out", data["Output"]);
    }

    [Fact]
    public async Task PreserveCallerDictionary_WhenFoundryIsDisposedWithoutExecuting()
    {
        var data = new ConcurrentDictionary<string, object?>();
        data["Input"] = "in";

        using var smith = WorkflowForge.CreateSmith();
        var foundry = smith.CreateFoundryWithData(data);
        foundry.Dispose();

        Assert.Equal("in", data["Input"]);
    }
}
