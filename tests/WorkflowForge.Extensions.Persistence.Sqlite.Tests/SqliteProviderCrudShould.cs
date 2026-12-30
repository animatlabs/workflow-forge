using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Sqlite.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Sqlite.Tests;

public class SqliteProviderCrudShould
{
    [Fact]
    public async Task SaveThenLoad_RoundTripSnapshot()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var snapshot = new WorkflowExecutionSnapshot
            {
                FoundryExecutionId = Guid.NewGuid(),
                WorkflowId = Guid.NewGuid(),
                WorkflowName = "Crud",
                NextOperationIndex = 2,
                Properties = new Dictionary<string, object?> { ["count"] = 5, ["label"] = "five" },
            };

            await provider.SaveAsync(snapshot);
            var loaded = await provider.TryLoadAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId);

            Assert.NotNull(loaded);
            Assert.Equal("Crud", loaded.WorkflowName);
            Assert.Equal(2, loaded.NextOperationIndex);
            Assert.Equal(5, loaded.Properties["count"]);
            Assert.Equal("five", loaded.Properties["label"]);
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task ReturnNull_GivenMissingSnapshot()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            Assert.Null(await provider.TryLoadAsync(Guid.NewGuid(), Guid.NewGuid()));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task Delete_RemoveSnapshotAndTolerateMissing()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var snapshot = NewSnapshot();

            await provider.SaveAsync(snapshot);
            await provider.DeleteAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId);
            Assert.Null(await provider.TryLoadAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId));

            // Deleting an absent snapshot is a no-op, not an error.
            await provider.DeleteAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId);
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task Save_OverwriteExistingAndIncrementVersion()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var snapshot = NewSnapshot();

            await provider.SaveAsync(snapshot);
            Assert.Equal(1, await provider.GetStoredVersionAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId));

            snapshot.Properties["count"] = 6;
            await provider.SaveAsync(snapshot);
            Assert.Equal(2, await provider.GetStoredVersionAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId));

            var loaded = await provider.TryLoadAsync(snapshot.FoundryExecutionId, snapshot.WorkflowId);
            Assert.Equal(6, loaded!.Properties["count"]);
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task ThrowInvalidOperationExceptionWrappingTheDbError_GivenInsertFailsOnEverySaveAttempt()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            // Pre-create the snapshots table so the update matches no row and every insert
            // violates the check constraint, exhausting all save attempts.
            using (var connection = new SqliteConnection($"Data Source={databasePath}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE workflow_snapshots (
                      foundry_execution_id TEXT NOT NULL,
                      workflow_id TEXT NOT NULL,
                      workflow_name TEXT NOT NULL,
                      next_operation_index INTEGER NOT NULL,
                      properties_json TEXT NOT NULL,
                      status TEXT NULL,
                      version INTEGER NOT NULL,
                      updated_at_utc TEXT NOT NULL,
                      PRIMARY KEY (foundry_execution_id, workflow_id),
                      CHECK (1 = 0)
                    );
                    """;
                command.ExecuteNonQuery();
            }

            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);

            var error = await Assert.ThrowsAsync<InvalidOperationException>(
                () => provider.SaveAsync(NewSnapshot()));

            Assert.IsType<SqliteException>(error.InnerException);
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task ThrowArgumentNullException_GivenNullSnapshot()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            await Assert.ThrowsAsync<ArgumentNullException>(() => provider.SaveAsync(null!));
            await Assert.ThrowsAsync<ArgumentNullException>(
                () => provider.TrySaveIfVersionAsync(null!, expectedVersion: 0));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task ObserveCancellation_GivenCancelledToken()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await Assert.ThrowsAsync<OperationCanceledException>(
                () => provider.SaveAsync(NewSnapshot(), cancellation.Token));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    internal static WorkflowExecutionSnapshot NewSnapshot()
        => new()
        {
            FoundryExecutionId = Guid.NewGuid(),
            WorkflowId = Guid.NewGuid(),
            WorkflowName = "Crud",
            NextOperationIndex = 0,
            Properties = new Dictionary<string, object?> { ["count"] = 5 },
        };
}
