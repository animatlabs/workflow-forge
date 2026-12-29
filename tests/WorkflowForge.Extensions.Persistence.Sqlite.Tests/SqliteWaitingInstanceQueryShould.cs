using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Relational;
using WorkflowForge.Extensions.Persistence.Sqlite.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Sqlite.Tests;

public class SqliteWaitingInstanceQueryShould
{
    [Fact]
    public async Task ReturnOnlyWaitingSnapshots_GivenMixedStatuses()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var waiting = await SaveWithStatusAsync(provider, "Waiting");
            await SaveWithStatusAsync(provider, "Running");
            await SaveWithStatusAsync(provider, "Completed");

            var results = await provider.FindWaitingAsync();

            Assert.Single(results);
            Assert.Equal(waiting.FoundryExecutionId, results[0].FoundryExecutionId);
            Assert.Equal(waiting.WorkflowId, results[0].WorkflowId);
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task RespectMaxResults_GivenMoreMatchesThanRequested()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            for (var i = 0; i < 5; i++)
            {
                await SaveWithStatusAsync(provider, "Waiting");
            }

            var results = await provider.FindWaitingAsync(maxResults: 2);

            Assert.Equal(2, results.Count);
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task FindByStatus_MatchArbitraryStatusValues()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var failed = await SaveWithStatusAsync(provider, "Failed");
            await SaveWithStatusAsync(provider, "Waiting");

            var results = await provider.FindByStatusAsync("Failed");

            Assert.Single(results);
            Assert.Equal(failed.FoundryExecutionId, results[0].FoundryExecutionId);
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task ReturnNothing_GivenStatusPromotionDisabled()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var options = new RelationalPersistenceOptions { StatusPropertyKey = null };
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath, options);
            await SaveWithStatusAsync(provider, "Waiting");

            Assert.Empty(await provider.FindWaitingAsync());
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task Throw_GivenInvalidArguments()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            await Assert.ThrowsAsync<ArgumentException>(() => provider.FindByStatusAsync(" "));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => provider.FindByStatusAsync("Waiting", maxResults: 0));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    private static async Task<WorkflowExecutionSnapshot> SaveWithStatusAsync(
        SqliteWorkflowPersistenceProvider provider,
        string status)
    {
        var snapshot = new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = Guid.NewGuid(),
            WorkflowId = Guid.NewGuid(),
            WorkflowName = "StatusQuery",
            NextOperationIndex = 0,
            Properties = new Dictionary<string, object?>
            {
                [RelationalPersistenceOptions.DefaultStatusPropertyKey] = status,
            },
        };
        await provider.SaveAsync(snapshot);
        return snapshot;
    }
}
