using System;
using System.Threading.Tasks;
using WorkflowForge;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Models;
using WorkflowForge.Extensions.Instances.Operations;
using Xunit;

namespace WorkflowForge.Extensions.Instances.Tests.EventKeyTests;

public class EventKeyCorrelationShould
{
    [Fact]
    public async Task PersistEventKeyNextToExpectedSignal_GivenKeyedWait()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Keyed", 1, () => WorkflowForge.CreateWorkflow("Keyed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Keyed", 1);

        var record = await runner.TryGetAsync(id);

        Assert.Equal(WorkflowInstanceStatus.Waiting, record!.Status);
        Assert.Equal("approve", record.ExpectedSignalName);
        Assert.Equal("order-42", record.ExpectedEventKey);
    }

    [Fact]
    public async Task ReportNullEventKey_GivenKeylessWait()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Plain", 1, () => WorkflowForge.CreateWorkflow("Plain")
            .AddOperation(new WaitForSignalWorkflowOperation("approve"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Plain", 1);

        var record = await runner.TryGetAsync(id);

        Assert.Equal(WorkflowInstanceStatus.Waiting, record!.Status);
        Assert.Null(record.ExpectedEventKey);
    }

    [Fact]
    public async Task DeliverPayloadToKeyedWait_GivenInstanceAddressedSignal()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Keyed", 1, () => WorkflowForge.CreateWorkflow("Keyed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
            .AddOperation("Done", (foundry, _) =>
            {
                foundry.SetProperty("approved", true);
                return Task.CompletedTask;
            })
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Keyed", 1);

        await runner.SignalAsync(id, "approve", payload: "manager-ok");

        var record = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Completed, record!.Status);
        Assert.True((bool)record.Properties["approved"]!);
    }

    [Fact]
    public async Task RePauseWithEventKey_GivenResumeWithoutPayload()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Keyed", 1, () => WorkflowForge.CreateWorkflow("Keyed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Keyed", 1);

        await runner.ResumeAsync(id);

        // The wait step still has no payload, so the run pauses again with the same key.
        var record = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Waiting, record!.Status);
        Assert.Equal("approve", record.ExpectedSignalName);
        Assert.Equal("order-42", record.ExpectedEventKey);
    }

    [Fact]
    public async Task ClearEventKeyOnSignal_GivenSignalAsync()
    {
        var registry = new WorkflowRegistry();
        registry.Register("Keyed", 1, () => WorkflowForge.CreateWorkflow("Keyed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
            .Build());
        var runner = new WorkflowInstanceRunner(registry);
        var id = await runner.StartAsync("Keyed", 1);

        await runner.SignalAsync(id, "approve");

        var record = await runner.TryGetAsync(id);
        Assert.Equal(WorkflowInstanceStatus.Completed, record!.Status);
        Assert.Null(record.ExpectedEventKey);
    }

    [Fact]
    public async Task KeepEventKeyAcrossJsonRoundTrip_GivenSerializingProvider()
    {
        var provider = new JsonRoundTripPersistenceProvider();
        var registry = new WorkflowRegistry();
        registry.Register("Keyed", 1, () => WorkflowForge.CreateWorkflow("Keyed")
            .AddOperation(new WaitForSignalWorkflowOperation("approve", "order-42"))
            .Build());
        var runner = new WorkflowInstanceRunner(provider, registry);
        var id = await runner.StartAsync("Keyed", 1);

        var record = await runner.TryGetAsync(id);

        Assert.Equal("order-42", record!.ExpectedEventKey);
    }
}
