using System;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.InMemoryWorkflowPersistenceProviderTests;

public class TrySaveIfVersionShould
{
    [Fact]
    public async Task SaveSnapshot_GivenExpectedVersionZeroAndNoPriorEntry()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var foundryKey = Guid.NewGuid();
        var workflowKey = Guid.NewGuid();
        var snapshot = new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = foundryKey,
            WorkflowId = workflowKey,
            WorkflowName = "Test",
            NextOperationIndex = 1,
        };

        var saved = await provider.TrySaveIfVersionAsync(snapshot, expectedVersion: 0);

        Assert.True(saved);
        Assert.Equal(1, provider.GetStoredVersion(foundryKey, workflowKey));
        var loaded = await provider.TryLoadAsync(foundryKey, workflowKey);
        Assert.NotNull(loaded);
        Assert.Equal(1, loaded!.NextOperationIndex);
    }

    [Fact]
    public async Task NotSave_GivenExpectedVersionZeroButEntryAlreadyExists()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var foundryKey = Guid.NewGuid();
        var workflowKey = Guid.NewGuid();
        var snapshot = new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = foundryKey,
            WorkflowId = workflowKey,
            WorkflowName = "Test",
            NextOperationIndex = 1,
        };

        Assert.True(await provider.TrySaveIfVersionAsync(snapshot, 0));

        snapshot.NextOperationIndex = 2;
        Assert.False(await provider.TrySaveIfVersionAsync(snapshot, 0));
    }

    [Fact]
    public async Task UpdateSnapshot_GivenMatchingExpectedVersion()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var foundryKey = Guid.NewGuid();
        var workflowKey = Guid.NewGuid();
        var snapshot = new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = foundryKey,
            WorkflowId = workflowKey,
            WorkflowName = "Test",
            NextOperationIndex = 1,
        };

        Assert.True(await provider.TrySaveIfVersionAsync(snapshot, 0));

        snapshot.NextOperationIndex = 2;
        Assert.True(await provider.TrySaveIfVersionAsync(snapshot, 1));
        Assert.Equal(2, provider.GetStoredVersion(foundryKey, workflowKey));
    }

    [Fact]
    public async Task IsolateMutableValues_GivenSaveThenLoad()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var foundryKey = Guid.NewGuid();
        var workflowKey = Guid.NewGuid();
        var items = new System.Collections.Generic.List<string> { "a" };
        var snapshot = new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = foundryKey,
            WorkflowId = workflowKey,
            WorkflowName = "Test",
            NextOperationIndex = 1,
            Properties = new System.Collections.Generic.Dictionary<string, object?> { ["items"] = items },
        };

        await provider.SaveAsync(snapshot);
        items.Add("b");

        var firstLoad = await provider.TryLoadAsync(foundryKey, workflowKey);
        var secondLoad = await provider.TryLoadAsync(foundryKey, workflowKey);
        Assert.Equal(new[] { "a" }, Assert.IsType<System.Collections.Generic.List<string>>(firstLoad!.Properties["items"]));

        ((System.Collections.Generic.List<string>)firstLoad.Properties["items"]!).Add("mutated");
        Assert.Equal(new[] { "a" }, Assert.IsType<System.Collections.Generic.List<string>>(secondLoad!.Properties["items"]));
    }
}