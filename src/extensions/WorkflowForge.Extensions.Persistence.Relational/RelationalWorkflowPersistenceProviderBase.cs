using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence.Relational
{
    /// <summary>
    /// Database-agnostic persistence provider base built on <see cref="DbConnection"/>. Implements
    /// <see cref="IWorkflowPersistenceProvider"/> and <see cref="IWorkflowPersistenceConditionalSave"/>
    /// (optimistic concurrency with <see cref="GetStoredVersionAsync"/> as the version source of truth),
    /// plus schema creation and migrations, typed JSON snapshot serialization, and status-filtered
    /// snapshot queries for waiting instances. No ORM: correctness comes from single-statement
    /// conditional updates, so the same database safely serves multiple processes. Schema creation is
    /// serialized in process by a <see cref="SemaphoreSlim"/>; cross-process schema safety comes from
    /// idempotent DDL and the unique constraint on the schema-version table.
    /// </summary>
    public abstract class RelationalWorkflowPersistenceProviderBase :
        IWorkflowPersistenceProvider, IWorkflowPersistenceConditionalSave, IWorkflowInstanceQuery
    {
        /// <summary>
        /// Status value the Instances extension stores for an instance paused on a signal
        /// (<c>WorkflowInstanceStatus.Waiting</c>). Used by <see cref="FindWaitingAsync"/>.
        /// </summary>
        public const string WaitingStatusValue = "Waiting";

        private const int MaxSaveAttempts = 3;

        private readonly RelationalPersistenceOptions _options;
        private readonly SemaphoreSlim _schemaLock = new(1, 1);
        private volatile bool _schemaEnsured;

        /// <summary>
        /// Creates a provider base with the given options (or defaults).
        /// </summary>
        /// <param name="options">Table names and status promotion configuration; <c>null</c> uses defaults.</param>
        protected RelationalWorkflowPersistenceProviderBase(RelationalPersistenceOptions? options = null)
        {
            _options = options ?? new RelationalPersistenceOptions();
            if (string.IsNullOrWhiteSpace(_options.SnapshotsTableName)
                || string.IsNullOrWhiteSpace(_options.SchemaVersionTableName)
                || !IsIdentifier(_options.SnapshotsTableName)
                || !IsIdentifier(_options.SchemaVersionTableName))
            {
                throw new ArgumentException(
                    "SnapshotsTableName and SchemaVersionTableName must be valid unquoted SQL identifiers.");
            }
        }

        private static bool IsIdentifier(string value)
        {
            if (string.IsNullOrEmpty(value) || !(char.IsLetter(value[0]) || value[0] == '_'))
                return false;
            for (var i = 1; i < value.Length; i++)
            {
                if (!(char.IsLetterOrDigit(value[i]) || value[i] == '_'))
                    return false;
            }
            return true;
        }

        /// <summary>Configuration this provider was created with.</summary>
        protected RelationalPersistenceOptions Options => _options;

        /// <summary>Parameter name prefix used in generated SQL; the default <c>@</c> suits SQLite, MySQL, and PostgreSQL.</summary>
        protected virtual string ParameterPrefix => "@";

        /// <summary>
        /// SQL that limits a status query to <paramref name="maxResults"/> rows. The default
        /// <c>LIMIT</c> suits SQLite, MySQL, and PostgreSQL; override for <c>TOP</c>/<c>FETCH FIRST</c> dialects.
        /// </summary>
        /// <param name="maxResults">Maximum number of rows to return.</param>
        /// <returns>The limiting SQL clause.</returns>
        protected virtual string LimitClause(int maxResults) => "LIMIT " + maxResults.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Migrations applied by <see cref="EnsureSchemaCreatedAsync"/> in ascending version order.
        /// The default creates the snapshots table (version 1); override to append later migrations.
        /// </summary>
        protected virtual IReadOnlyList<RelationalMigration> Migrations => new[]
        {
            new RelationalMigration(1, CreateSnapshotsTableSql()),
        };

        /// <summary>Creates the snapshots table (migration version 1).</summary>
        /// <returns>SQL creating the snapshots table when it does not exist.</returns>
        protected virtual string CreateSnapshotsTableSql() =>
            $"""
             CREATE TABLE IF NOT EXISTS {_options.SnapshotsTableName} (
               foundry_execution_id TEXT NOT NULL,
               workflow_id TEXT NOT NULL,
               workflow_name TEXT NOT NULL,
               next_operation_index INTEGER NOT NULL,
               properties_json TEXT NOT NULL,
               status TEXT NULL,
               version INTEGER NOT NULL,
               updated_at_utc TEXT NOT NULL,
               PRIMARY KEY (foundry_execution_id, workflow_id)
             );
             """;

        /// <summary>Creates the schema-version table used to track applied migrations.</summary>
        /// <returns>SQL creating the schema-version table when it does not exist.</returns>
        protected virtual string CreateSchemaVersionTableSql() =>
            $"CREATE TABLE IF NOT EXISTS {_options.SchemaVersionTableName} (version INTEGER NOT NULL UNIQUE);";

        /// <summary>
        /// Opens a connection to the target database. Called once per persistence operation; the base
        /// owns disposing the returned connection.
        /// </summary>
        /// <returns>An open-ready, unopened <see cref="DbConnection"/>.</returns>
        protected abstract DbConnection CreateConnection();

        /// <summary>
        /// Creates the schema when missing and applies pending migrations. Idempotent: safe to call
        /// repeatedly and concurrently. Also runs lazily before the first persistence operation.
        /// </summary>
        /// <param name="cancellationToken">Token observed while creating the schema.</param>
        /// <returns>A task that completes when the schema is current.</returns>
        public async Task EnsureSchemaCreatedAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

            await ExecuteNonQueryAsync(connection, CreateSchemaVersionTableSql(), cancellationToken).ConfigureAwait(false);

            foreach (var migration in Migrations.OrderBy(m => m.Version))
            {
                // Re-check immediately before applying: a concurrent creator (another connection or
                // another process) may have applied this migration after this method started.
                if (migration.Version <= await ReadAppliedVersionAsync(connection, cancellationToken).ConfigureAwait(false))
                {
                    continue;
                }

                await ApplyMigrationAsync(connection, migration, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <inheritdoc />
        public async Task SaveAsync(WorkflowExecutionSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            cancellationToken.ThrowIfCancellationRequested();
            await EnsureSchemaCreatedOnceAsync(cancellationToken).ConfigureAwait(false);

            DbException? lastError = null;
            for (var attempt = 1; attempt <= MaxSaveAttempts; attempt++)
            {
                using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
                var updated = await ExecuteUpdateAsync(connection, snapshot, versionGuarded: false, expectedVersion: 0, cancellationToken)
                    .ConfigureAwait(false);
                if (updated == 1)
                {
                    return;
                }

                try
                {
                    await ExecuteInsertAsync(connection, snapshot, version: 1, cancellationToken).ConfigureAwait(false);
                    return;
                }
                catch (DbException ex)
                {
                    // A concurrent writer inserted the row between our update and insert; retry the update.
                    lastError = ex;
                }
            }

            throw new InvalidOperationException(
                $"Could not save snapshot for foundry '{snapshot.FoundryExecutionId}' after {MaxSaveAttempts} attempts.",
                lastError);
        }

        /// <inheritdoc />
        public async Task<WorkflowExecutionSnapshot?> TryLoadAsync(
            Guid foundryExecutionId,
            Guid workflowId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureSchemaCreatedOnceAsync(cancellationToken).ConfigureAwait(false);

            using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            using var command = CreateCommand(
                connection,
                $"""
                 SELECT workflow_name, next_operation_index, properties_json
                 FROM {_options.SnapshotsTableName}
                 WHERE foundry_execution_id = {P("f")} AND workflow_id = {P("w")};
                 """);
            AddParameter(command, "f", foundryExecutionId);
            AddParameter(command, "w", workflowId);

            using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            var workflowName = reader.GetString(0);
            var nextOperationIndex = reader.GetInt32(1);
            var propertiesJson = reader.GetString(2);
            var snapshot = RelationalSnapshotSerializer.Deserialize(propertiesJson);
            snapshot.WorkflowName = workflowName;
            snapshot.NextOperationIndex = nextOperationIndex;
            return snapshot;
        }

        /// <inheritdoc />
        public async Task DeleteAsync(
            Guid foundryExecutionId,
            Guid workflowId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureSchemaCreatedOnceAsync(cancellationToken).ConfigureAwait(false);

            using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            using var command = CreateCommand(
                connection,
                $"DELETE FROM {_options.SnapshotsTableName} WHERE foundry_execution_id = {P("f")} AND workflow_id = {P("w")};");
            AddParameter(command, "f", foundryExecutionId);
            AddParameter(command, "w", workflowId);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task<bool> TrySaveIfVersionAsync(
            WorkflowExecutionSnapshot snapshot,
            long expectedVersion,
            CancellationToken cancellationToken = default)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            cancellationToken.ThrowIfCancellationRequested();
            await EnsureSchemaCreatedOnceAsync(cancellationToken).ConfigureAwait(false);

            using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            var updated = await ExecuteUpdateAsync(connection, snapshot, versionGuarded: true, expectedVersion, cancellationToken)
                .ConfigureAwait(false);
            if (updated == 1)
            {
                return true;
            }

            var (rowExists, _) = await TryReadVersionAsync(connection, snapshot.FoundryExecutionId, snapshot.WorkflowId, cancellationToken)
                .ConfigureAwait(false);
            if (rowExists)
            {
                // The row is there with a different version: a genuine conflict, not a missing row.
                return false;
            }

            if (expectedVersion != 0)
            {
                return false;
            }

            try
            {
                await ExecuteInsertAsync(connection, snapshot, version: 1, cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (DbException)
            {
                var (existsAfterRace, _) = await TryReadVersionAsync(
                        connection, snapshot.FoundryExecutionId, snapshot.WorkflowId, cancellationToken)
                    .ConfigureAwait(false);
                if (existsAfterRace)
                {
                    // Another writer created the row first; the caller observed version 0, so this is a conflict.
                    return false;
                }

                throw;
            }
        }

        /// <inheritdoc />
        public async Task<long> GetStoredVersionAsync(
            Guid foundryExecutionId,
            Guid workflowId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureSchemaCreatedOnceAsync(cancellationToken).ConfigureAwait(false);

            using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            var (rowExists, version) = await TryReadVersionAsync(connection, foundryExecutionId, workflowId, cancellationToken)
                .ConfigureAwait(false);
            return rowExists ? version : 0;
        }

        /// <summary>
        /// Returns snapshots whose promoted status property equals <paramref name="status"/>, most
        /// recently updated first. With the default options this matches the Instances extension's
        /// reserved status key, so <see cref="FindWaitingAsync"/> lists instances paused on a signal.
        /// </summary>
        /// <param name="status">Status value to match, e.g. <see cref="WaitingStatusValue"/>.</param>
        /// <param name="maxResults">Maximum number of snapshots to return; must be positive.</param>
        /// <param name="cancellationToken">Token observed while querying.</param>
        /// <returns>Matching snapshots, most recently updated first.</returns>
        /// <exception cref="ArgumentException"><paramref name="status"/> is null/whitespace or <paramref name="maxResults"/> is not positive.</exception>
        public async Task<IReadOnlyList<WorkflowExecutionSnapshot>> FindByStatusAsync(
            string status,
            int maxResults = 100,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                throw new ArgumentException("Status is required.", nameof(status));
            }

            if (maxResults <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxResults), "Max results must be positive.");
            }

            cancellationToken.ThrowIfCancellationRequested();
            await EnsureSchemaCreatedOnceAsync(cancellationToken).ConfigureAwait(false);

            using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            using var command = CreateCommand(
                connection,
                $"""
                 SELECT foundry_execution_id, workflow_id, workflow_name, next_operation_index, properties_json
                 FROM {_options.SnapshotsTableName}
                 WHERE status = {P("s")}
                 ORDER BY updated_at_utc DESC
                 {LimitClause(maxResults)};
                 """);
            AddParameter(command, "s", status);

            var results = new List<WorkflowExecutionSnapshot>();
            using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var foundryExecutionId = reader.GetGuid(0);
                var workflowId = reader.GetGuid(1);
                var workflowName = reader.GetString(2);
                var nextOperationIndex = reader.GetInt32(3);
                var propertiesJson = reader.GetString(4);
                try
                {
                    var snapshot = RelationalSnapshotSerializer.Deserialize(propertiesJson);
                    snapshot.FoundryExecutionId = foundryExecutionId;
                    snapshot.WorkflowId = workflowId;
                    snapshot.WorkflowName = workflowName;
                    snapshot.NextOperationIndex = nextOperationIndex;
                    results.Add(snapshot);
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException)
                {
                    try
                    {
                        _options.OnMalformedSnapshot?.Invoke(foundryExecutionId, workflowId, ex);
                    }
                    catch
                    {
                        // Diagnostics must not turn one corrupt row back into a failed query.
                    }
                }
            }

            return results;
        }

        /// <summary>
        /// Returns instances paused on a signal: snapshots whose status equals
        /// <see cref="WaitingStatusValue"/> (the value the Instances extension stores for
        /// <c>WorkflowInstanceStatus.Waiting</c>).
        /// </summary>
        /// <param name="maxResults">Maximum number of snapshots to return; must be positive.</param>
        /// <param name="cancellationToken">Token observed while querying.</param>
        /// <returns>Waiting snapshots, most recently updated first.</returns>
        public Task<IReadOnlyList<WorkflowExecutionSnapshot>> FindWaitingAsync(
            int maxResults = 100,
            CancellationToken cancellationToken = default)
            => FindByStatusAsync(WaitingStatusValue, maxResults, cancellationToken);

        /// <inheritdoc />
        async Task<IReadOnlyList<Guid>> IWorkflowInstanceQuery.FindWaitingAsync(
            string? signalName,
            string? eventKey,
            CancellationToken cancellationToken)
        {
            var waiting = await FindWaitingAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            var matches = new List<Guid>();
            foreach (var snapshot in waiting)
            {
                snapshot.Properties.TryGetValue("__wf_instance_expected_signal__", out var signal);
                snapshot.Properties.TryGetValue("__wf_instance_expected_event_key__", out var key);
                if (signalName != null && !string.Equals(signal?.ToString(), signalName, StringComparison.Ordinal))
                    continue;
                if (signalName != null && !string.Equals(key?.ToString(), eventKey, StringComparison.Ordinal))
                    continue;
                matches.Add(snapshot.FoundryExecutionId);
            }
            return matches;
        }

        private async Task ApplyMigrationAsync(
            DbConnection connection,
            RelationalMigration migration,
            CancellationToken cancellationToken)
        {
            using var transaction = connection.BeginTransaction();
            try
            {
                foreach (var statement in migration.Statements)
                {
                    await ExecuteNonQueryAsync(connection, statement, cancellationToken, transaction).ConfigureAwait(false);
                }

                // The UNIQUE constraint on the version column makes this insert the cross-process
                // guard: when two creators race, the loser's insert violates the constraint instead
                // of duplicating the version row.
                using var record = CreateCommand(
                    connection,
                    $"INSERT INTO {_options.SchemaVersionTableName} (version) VALUES ({P("v")});");
                record.Transaction = transaction;
                AddParameter(record, "v", migration.Version);
                await record.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                transaction.Commit();
            }
            catch (DbException)
            {
                transaction.Rollback();

                // A concurrent creator may have recorded this version between our check and insert;
                // the migration statements are idempotent, so only fail when it is genuinely missing.
                if (migration.Version > await ReadAppliedVersionAsync(connection, cancellationToken).ConfigureAwait(false))
                {
                    throw;
                }
            }
        }

        private async Task<long> ReadAppliedVersionAsync(DbConnection connection, CancellationToken cancellationToken)
        {
            using var command = CreateCommand(connection, $"SELECT MAX(version) FROM {_options.SchemaVersionTableName}");
            var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return result is null || result is DBNull
                ? 0
                : Convert.ToInt64(result, CultureInfo.InvariantCulture);
        }

        private async Task EnsureSchemaCreatedOnceAsync(CancellationToken cancellationToken)
        {
            if (_schemaEnsured)
            {
                return;
            }

            // First use can be concurrent (several operations racing on a cold provider); serialize
            // and re-check so the migrations run exactly once per provider instance.
            await _schemaLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_schemaEnsured)
                {
                    return;
                }

                await EnsureSchemaCreatedAsync(cancellationToken).ConfigureAwait(false);
                _schemaEnsured = true;
            }
            finally
            {
                _schemaLock.Release();
            }
        }

        private async Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var connection = CreateConnection();
            if (connection == null)
            {
                throw new InvalidOperationException("CreateConnection returned null.");
            }

#pragma warning disable S8949 // netstandard2.0's DbConnection exposes no OpenAsync(CancellationToken) overload
            try
            {
                await connection.OpenAsync().ConfigureAwait(false);
#pragma warning restore S8949
                cancellationToken.ThrowIfCancellationRequested();
                return connection;
            }
            catch
            {
                connection.Dispose();
                throw;
            }
        }

        private async Task<int> ExecuteUpdateAsync(
            DbConnection connection,
            WorkflowExecutionSnapshot snapshot,
            bool versionGuarded,
            long expectedVersion,
            CancellationToken cancellationToken)
        {
            using var command = CreateCommand(
                connection,
                $"""
                 UPDATE {_options.SnapshotsTableName}
                 SET workflow_name = {P("n")},
                     next_operation_index = {P("i")},
                     properties_json = {P("j")},
                     status = {P("s")},
                     version = version + 1,
                     updated_at_utc = {P("u")}
                 WHERE foundry_execution_id = {P("f")} AND workflow_id = {P("w")}
                 {(versionGuarded ? $"AND version = {P("v")}" : string.Empty)};
                 """);
            AddParameter(command, "n", snapshot.WorkflowName);
            AddParameter(command, "i", snapshot.NextOperationIndex);
            AddParameter(command, "j", RelationalSnapshotSerializer.Serialize(snapshot));
            AddParameter(command, "s", ExtractStatus(snapshot));
            AddParameter(command, "u", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            AddParameter(command, "f", snapshot.FoundryExecutionId);
            AddParameter(command, "w", snapshot.WorkflowId);
            if (versionGuarded)
            {
                AddParameter(command, "v", expectedVersion);
            }

            return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private async Task ExecuteInsertAsync(
            DbConnection connection,
            WorkflowExecutionSnapshot snapshot,
            long version,
            CancellationToken cancellationToken)
        {
            using var command = CreateCommand(
                connection,
                $"""
                 INSERT INTO {_options.SnapshotsTableName}
                   (foundry_execution_id, workflow_id, workflow_name, next_operation_index, properties_json, status, version, updated_at_utc)
                 VALUES ({P("f")}, {P("w")}, {P("n")}, {P("i")}, {P("j")}, {P("s")}, {P("v")}, {P("u")});
                 """);
            AddParameter(command, "f", snapshot.FoundryExecutionId);
            AddParameter(command, "w", snapshot.WorkflowId);
            AddParameter(command, "n", snapshot.WorkflowName);
            AddParameter(command, "i", snapshot.NextOperationIndex);
            AddParameter(command, "j", RelationalSnapshotSerializer.Serialize(snapshot));
            AddParameter(command, "s", ExtractStatus(snapshot));
            AddParameter(command, "v", version);
            AddParameter(command, "u", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private async Task<(bool RowExists, long Version)> TryReadVersionAsync(
            DbConnection connection,
            Guid foundryExecutionId,
            Guid workflowId,
            CancellationToken cancellationToken)
        {
            using var command = CreateCommand(
                connection,
                $"SELECT version FROM {_options.SnapshotsTableName} WHERE foundry_execution_id = {P("f")} AND workflow_id = {P("w")};");
            AddParameter(command, "f", foundryExecutionId);
            AddParameter(command, "w", workflowId);
            var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            if (result is null || result is DBNull)
            {
                return (false, 0);
            }

            return (true, Convert.ToInt64(result, CultureInfo.InvariantCulture));
        }

        private static async Task ExecuteNonQueryAsync(
            DbConnection connection,
            string commandText,
            CancellationToken cancellationToken,
            DbTransaction? transaction = null)
        {
            using var command = CreateCommand(connection, commandText);
            command.Transaction = transaction;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static DbCommand CreateCommand(DbConnection connection, string commandText)
        {
            var command = connection.CreateCommand();
            command.CommandText = commandText;
            return command;
        }

        private void AddParameter(DbCommand command, string name, object? value)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = ParameterPrefix + name;
            parameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        private string P(string name) => ParameterPrefix + name;

        private string? ExtractStatus(WorkflowExecutionSnapshot snapshot)
        {
            var key = _options.StatusPropertyKey;
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }

            return snapshot.Properties.TryGetValue(key!, out var value) && value != null
                ? value.ToString()
                : null;
        }
    }
}
