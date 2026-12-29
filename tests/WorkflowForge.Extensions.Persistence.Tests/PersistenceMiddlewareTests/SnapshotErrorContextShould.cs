using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using WorkflowForge.Constants;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Tests.PersistenceMiddlewareTests;

/// <summary>
/// Regression tests for snapshot property exclusions: error context from a failed run
/// (message, type, exception instance, timestamp, stack trace) must not be persisted or restored.
/// </summary>
public class SnapshotErrorContextShould
{
    private static readonly string[] ErrorKeys =
    {
        FoundryPropertyKeys.ErrorMessage,
        FoundryPropertyKeys.ErrorType,
        FoundryPropertyKeys.ErrorException,
        FoundryPropertyKeys.ErrorTimestamp,
        FoundryPropertyKeys.ErrorStackTrace
    };

    [Fact]
    public async Task ExcludeErrorContext_FromFailureCheckpoints()
    {
        var provider = new TestPersistenceProvider();
        var workflow = WorkflowForge.CreateWorkflow("Order")
            .AddOperation("Failing", async (foundry, ct) =>
            {
                foundry.Properties[FoundryPropertyKeys.ErrorMessage] = "boom";
                foundry.Properties[FoundryPropertyKeys.ErrorType] = nameof(InvalidOperationException);
                foundry.Properties[FoundryPropertyKeys.ErrorException] = new InvalidOperationException("boom");
                foundry.Properties[FoundryPropertyKeys.ErrorTimestamp] = DateTimeOffset.UtcNow;
                foundry.Properties[FoundryPropertyKeys.ErrorStackTrace] = "at Failing";
                throw new InvalidOperationException("boom");
            })
            .Build();

        using var foundry = WorkflowForge.CreateFoundry("Order");
        foundry.UsePersistence(provider);
        using var smith = WorkflowForge.CreateSmith();

        await Assert.ThrowsAnyAsync<Exception>(() => smith.ForgeAsync(workflow, foundry));

        var snapshot = await provider.TryLoadAsync(foundry.ExecutionId, workflow.Id);
        Assert.NotNull(snapshot);
        foreach (var key in ErrorKeys)
        {
            Assert.DoesNotContain(key, snapshot!.Properties);
        }
    }

    [Fact]
    public async Task NotRestoreErrorContext_GivenSnapshotContainsIt()
    {
        var provider = new TestPersistenceProvider();
        var workflow = WorkflowForge.CreateWorkflow("Resume")
            .AddOperation("First", async (foundry, ct) => foundry.SetProperty("p", 1))
            .AddOperation("Second", async (foundry, ct) => foundry.SetProperty("p", 2))
            .Build();

        var staleProperties = new Dictionary<string, object?>
        {
            ["p"] = 1,
            [FoundryPropertyKeys.ErrorMessage] = "old failure",
            [FoundryPropertyKeys.ErrorType] = nameof(InvalidOperationException),
            [FoundryPropertyKeys.ErrorException] = new InvalidOperationException("old failure"),
            [FoundryPropertyKeys.ErrorTimestamp] = DateTimeOffset.UtcNow,
            [FoundryPropertyKeys.ErrorStackTrace] = "at Old"
        };
        using var foundry = WorkflowForge.CreateFoundry("Resume");
        foundry.UsePersistence(provider);
        await provider.SaveAsync(new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = foundry.ExecutionId,
            WorkflowId = workflow.Id,
            WorkflowName = "Resume",
            NextOperationIndex = 1,
            Properties = staleProperties
        });
        using var smith = WorkflowForge.CreateSmith();

        await smith.ForgeAsync(workflow, foundry);

        foreach (var key in ErrorKeys)
        {
            Assert.False(foundry.Properties.ContainsKey(key), $"Restored foundry must not carry '{key}' from the failed run.");
        }

        Assert.Equal(2, foundry.GetPropertyOrDefault<int>("p"));
    }
}
