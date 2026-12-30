using System;
using System.Linq;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence.Sqlite.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Sqlite.Tests;

public class SqliteConditionalSaveShould
{
    [Fact]
    public async Task CreateRow_GivenExpectedVersionZero()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var snapshot = SqliteProviderCrudShould.NewSnapshot();

            Assert.True(await provider.TrySaveIfVersionAsync(snapshot, expectedVersion: 0));
            Assert.Equal(1, await provider.GetStoredVersionAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task RefuseCreate_GivenNonZeroExpectedVersionWithoutRow()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var snapshot = SqliteProviderCrudShould.NewSnapshot();

            Assert.False(await provider.TrySaveIfVersionAsync(snapshot, expectedVersion: 3));
            Assert.Equal(0, await provider.GetStoredVersionAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task RefuseSave_GivenStaleExpectedVersion()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var snapshot = SqliteProviderCrudShould.NewSnapshot();
            Assert.True(await provider.TrySaveIfVersionAsync(snapshot, expectedVersion: 0));

            Assert.False(await provider.TrySaveIfVersionAsync(snapshot, expectedVersion: 0));
            Assert.Equal(1, await provider.GetStoredVersionAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task SaveAndIncrement_GivenCurrentExpectedVersion()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var snapshot = SqliteProviderCrudShould.NewSnapshot();
            Assert.True(await provider.TrySaveIfVersionAsync(snapshot, expectedVersion: 0));

            Assert.True(await provider.TrySaveIfVersionAsync(snapshot, expectedVersion: 1));
            Assert.Equal(2, await provider.GetStoredVersionAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId));

            Assert.True(await provider.TrySaveIfVersionAsync(snapshot, expectedVersion: 2));
            Assert.Equal(3, await provider.GetStoredVersionAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task ReturnZero_GivenMissingRow()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            Assert.Equal(0, await provider.GetStoredVersionAsync(Guid.NewGuid(), Guid.NewGuid()));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task LetOnlyOneWriterWin_GivenConcurrentCreates()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var snapshot = SqliteProviderCrudShould.NewSnapshot();

            var outcomes = await Task.WhenAll(
                provider.TrySaveIfVersionAsync(snapshot, expectedVersion: 0),
                provider.TrySaveIfVersionAsync(snapshot, expectedVersion: 0),
                provider.TrySaveIfVersionAsync(snapshot, expectedVersion: 0));

            Assert.Equal(1, outcomes.Count(won => won));
            Assert.Equal(1, await provider.GetStoredVersionAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }
}
