using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.InMemoryWorkflowPersistenceProviderTests;

public class FindWaitingShould
{
    // These literals are the Instances extension's reserved snapshot keys; the provider
    // scans them, so the tests pin the wire format independently of that extension.
    private const string StatusKey = "__wf_instance_status__";
    private const string ExpectedSignalKey = "__wf_instance_expected_signal__";
    private const string ExpectedEventKeyKey = "__wf_instance_expected_event_key__";

    private static readonly Guid WorkflowKey = Guid.NewGuid();

    [Fact]
    public async Task ReturnWaitingInstance_GivenMatchingNameAndKey()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var id = Guid.NewGuid();
        await provider.SaveAsync(WaitingSnapshot(id, "approve", "order-42"));

        var found = await provider.FindWaitingAsync("approve", "order-42");

        Assert.Equal(new[] { id }, found);
    }

    [Fact]
    public async Task ReturnKeylessWait_GivenMatchingNameAndNullKey()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var id = Guid.NewGuid();
        await provider.SaveAsync(WaitingSnapshot(id, "approve", eventKey: null));

        var found = await provider.FindWaitingAsync("approve");

        Assert.Equal(new[] { id }, found);
    }

    [Fact]
    public async Task NotReturnKeyedWait_GivenNullKeyFilter()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var id = Guid.NewGuid();
        await provider.SaveAsync(WaitingSnapshot(id, "approve", "order-42"));

        var found = await provider.FindWaitingAsync("approve");

        Assert.Empty(found);
    }

    [Fact]
    public async Task NotReturnKeylessWait_GivenKeyFilter()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var id = Guid.NewGuid();
        await provider.SaveAsync(WaitingSnapshot(id, "approve", eventKey: null));

        var found = await provider.FindWaitingAsync("approve", "order-42");

        Assert.Empty(found);
    }

    [Fact]
    public async Task NotReturnInstance_GivenDifferentSignalName()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var id = Guid.NewGuid();
        await provider.SaveAsync(WaitingSnapshot(id, "approve", "order-42"));

        var found = await provider.FindWaitingAsync("reject", "order-42");

        Assert.Empty(found);
    }

    [Fact]
    public async Task ReturnAllWaiting_GivenNullSignalName()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await provider.SaveAsync(WaitingSnapshot(first, "approve", "order-42"));
        await provider.SaveAsync(WaitingSnapshot(second, "reject", eventKey: null));

        var found = await provider.FindWaitingAsync();

        Assert.Equal(2, found.Count);
        Assert.Contains(first, found);
        Assert.Contains(second, found);
    }

    [Fact]
    public async Task NotReturnInstance_GivenNonWaitingStatus()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var id = Guid.NewGuid();
        await provider.SaveAsync(WaitingSnapshot(id, "approve", "order-42", status: "Running"));

        var found = await provider.FindWaitingAsync("approve", "order-42");

        Assert.Empty(found);
    }

    [Fact]
    public async Task NotReturnSnapshot_GivenNoInstanceMetadata()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var id = Guid.NewGuid();
        await provider.SaveAsync(new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = id,
            WorkflowId = WorkflowKey,
            WorkflowName = "Plain",
            NextOperationIndex = 1,
        });

        var found = await provider.FindWaitingAsync();

        Assert.Empty(found);
    }

    [Fact]
    public async Task ReadJsonElementPropertyValues_GivenDeserializedSnapshot()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var id = Guid.NewGuid();
        var snapshot = WaitingSnapshot(id, "approve", "order-42");
        snapshot.Properties[StatusKey] = JsonSerializer.SerializeToElement("Waiting");
        snapshot.Properties[ExpectedSignalKey] = JsonSerializer.SerializeToElement("approve");
        snapshot.Properties[ExpectedEventKeyKey] = JsonSerializer.SerializeToElement("order-42");
        await provider.SaveAsync(snapshot);

        var found = await provider.FindWaitingAsync("approve", "order-42");

        Assert.Equal(new[] { id }, found);
    }

    private static WorkflowExecutionSnapshot WaitingSnapshot(
        Guid id,
        string signalName,
        string? eventKey,
        string status = "Waiting")
    {
        var properties = new Dictionary<string, object?>
        {
            [StatusKey] = status,
            [ExpectedSignalKey] = signalName,
        };
        if (eventKey != null)
        {
            properties[ExpectedEventKeyKey] = eventKey;
        }

        return new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = id,
            WorkflowId = WorkflowKey,
            WorkflowName = "Test",
            NextOperationIndex = 1,
            Properties = properties,
        };
    }
}
