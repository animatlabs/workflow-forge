using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using WorkflowForge.Extensions.Persistence.Relational;
using WorkflowForge.Extensions.Persistence.Sqlite.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Sqlite.Tests;

public class SqliteSchemaShould
{
    [Fact]
    public async Task CreateSnapshotsAndSchemaVersionTables_GivenFreshDatabase()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            await provider.EnsureSchemaCreatedAsync();

            var tables = ReadTableNames(databasePath);
            Assert.Contains("workflow_snapshots", tables);
            Assert.Contains("workflow_schema_version", tables);
            Assert.Equal(1L, ReadSchemaVersion(databasePath));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task BeIdempotent_GivenRepeatedCalls()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            await provider.EnsureSchemaCreatedAsync();
            await provider.EnsureSchemaCreatedAsync();
            await provider.EnsureSchemaCreatedAsync();

            Assert.Equal(1L, ReadSchemaVersion(databasePath));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task ApplyCustomMigrations_InVersionOrder()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = new TwoMigrationProvider(databasePath);
            await provider.EnsureSchemaCreatedAsync();

            Assert.Equal(2L, ReadSchemaVersion(databasePath));
            Assert.Contains("migration_probe", ReadColumnNames(databasePath));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task BeCreatedLazily_GivenFirstPersistenceOperation()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var snapshot = new global::WorkflowForge.Extensions.Persistence.Abstractions.WorkflowExecutionSnapshot
            {
                FoundryExecutionId = Guid.NewGuid(),
                WorkflowId = Guid.NewGuid(),
                WorkflowName = "LazySchema",
            };

            await provider.SaveAsync(snapshot);

            Assert.Contains("workflow_snapshots", ReadTableNames(databasePath));
            Assert.Equal(1L, ReadSchemaVersion(databasePath));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public async Task ApplyEachMigrationExactlyOnce_GivenConcurrentFirstUse()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            var first = new global::WorkflowForge.Extensions.Persistence.Abstractions.WorkflowExecutionSnapshot
            {
                FoundryExecutionId = Guid.NewGuid(),
                WorkflowId = Guid.NewGuid(),
                WorkflowName = "Race",
            };
            var second = new global::WorkflowForge.Extensions.Persistence.Abstractions.WorkflowExecutionSnapshot
            {
                FoundryExecutionId = Guid.NewGuid(),
                WorkflowId = Guid.NewGuid(),
                WorkflowName = "Race",
            };

            // Two operations racing on a cold provider both trigger first-use schema creation.
            await Task.WhenAll(provider.SaveAsync(first), provider.SaveAsync(second));

            Assert.Equal(1, CountSchemaVersionRows(databasePath));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public void DeclareVersionColumnUnique_GivenSchemaVersionTableDdl()
    {
        var provider = new DdlProbeProvider();

        Assert.Contains("UNIQUE", provider.SchemaVersionTableDdl);
    }

    [Fact]
    public async Task RejectDuplicateVersionRows_GivenSchemaVersionTable()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var provider = SqliteWorkflowPersistenceProvider.CreateFileBacked(databasePath);
            await provider.EnsureSchemaCreatedAsync();

            using (var connection = new SqliteConnection($"Data Source={databasePath}"))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "INSERT INTO workflow_schema_version (version) VALUES (1);";
                Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
            }

            Assert.Equal(1, CountSchemaVersionRows(databasePath));
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public void RejectEmptyTableNames_GivenOptions()
    {
        var options = new RelationalPersistenceOptions { SnapshotsTableName = " " };
        Assert.Throws<ArgumentException>(() => SqliteWorkflowPersistenceProvider.CreateFileBacked("unused.db", options));
    }

    private static List<string> ReadTableNames(string databasePath)
    {
        using var connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name;";
        var names = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private static List<string> ReadColumnNames(string databasePath)
    {
        using var connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info(workflow_snapshots);";
        var names = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            names.Add(reader.GetString(1));
        }

        return names;
    }

    private static long ReadSchemaVersion(string databasePath)
    {
        using var connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT MAX(version) FROM workflow_schema_version;";
        var result = command.ExecuteScalar();
        return result is null || result is DBNull ? 0 : (long)result;
    }

    private static int CountSchemaVersionRows(string databasePath)
    {
        using var connection = new SqliteConnection($"Data Source={databasePath}");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM workflow_schema_version;";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private sealed class DdlProbeProvider : SqliteWorkflowPersistenceProvider
    {
        public DdlProbeProvider()
            : base(new SqliteConnectionStringBuilder { DataSource = ":memory:", Pooling = false }.ConnectionString)
        {
        }

        public string SchemaVersionTableDdl => CreateSchemaVersionTableSql();
    }

    private sealed class TwoMigrationProvider : SqliteWorkflowPersistenceProvider
    {
        public TwoMigrationProvider(string databasePath)
            : base(new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ConnectionString)
        {
        }

        protected override IReadOnlyList<RelationalMigration> Migrations => new[]
        {
            new RelationalMigration(1, CreateSnapshotsTableSql()),
            new RelationalMigration(2, "ALTER TABLE workflow_snapshots ADD COLUMN migration_probe TEXT;"),
        };
    }
}
