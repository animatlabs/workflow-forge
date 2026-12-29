using System;
using System.Linq;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.InMemoryWorkflowPersistenceProviderTests;

public class SaveAsyncConcurrencyShould
{
    [Fact]
    public async Task IncrementVersionOncePerSave_GivenConcurrentSaves()
    {
        var provider = new InMemoryWorkflowPersistenceProvider();
        var foundryKey = Guid.NewGuid();
        var workflowKey = Guid.NewGuid();
        const int workers = 4;
        const int savesPerWorker = 250;

        var tasks = Enumerable.Range(0, workers).Select(worker => Task.Run(async () =>
        {
            var snapshot = new WorkflowExecutionSnapshot
            {
                FoundryExecutionId = foundryKey,
                WorkflowId = workflowKey,
                WorkflowName = "Test",
                NextOperationIndex = worker,
            };

            for (var i = 0; i < savesPerWorker; i++)
            {
                await provider.SaveAsync(snapshot);
            }
        }));
        await Task.WhenAll(tasks);

        Assert.Equal(
            workers * savesPerWorker,
            provider.GetStoredVersion(foundryKey, workflowKey));
    }
}
