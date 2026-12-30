using System;
using System.Data.Common;
using Microsoft.Data.Sqlite;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Relational;

namespace WorkflowForge.Extensions.Persistence.Sqlite
{
    /// <summary>
    /// SQLite-backed persistence provider built on <see cref="SqliteConnection"/> and the relational
    /// base: durable snapshots, optimistic concurrency (<see cref="IWorkflowPersistenceConditionalSave"/>),
    /// schema migrations, and waiting-instance queries. Each operation opens its own connection, so
    /// one provider instance is safe to share across threads and the same database file can serve
    /// several processes. The class is unsealed so hosts can append schema migrations by
    /// overriding <see cref="RelationalWorkflowPersistenceProviderBase.Migrations"/>.
    /// </summary>
    public class SqliteWorkflowPersistenceProvider : RelationalWorkflowPersistenceProviderBase
    {
        private readonly string _connectionString;

        /// <summary>
        /// Creates a provider for the given connection string. The schema is created lazily on the
        /// first persistence operation, or up front via <see cref="RelationalWorkflowPersistenceProviderBase.EnsureSchemaCreatedAsync"/>.
        /// </summary>
        /// <param name="connectionString">Any <see cref="SqliteConnectionStringBuilder"/> connection string.</param>
        /// <param name="options">Relational options (table names, status promotion); <c>null</c> uses defaults.</param>
        /// <exception cref="ArgumentException"><paramref name="connectionString"/> is null or whitespace.</exception>
        public SqliteWorkflowPersistenceProvider(string connectionString, RelationalPersistenceOptions? options = null)
            : base(options)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentException("Connection string is required.", nameof(connectionString));
            }

            _connectionString = connectionString;
        }

        /// <summary>
        /// Creates a provider for a database file, creating the file when missing. Pooling is off so
        /// the file can be deleted or moved after use on Windows, and the busy timeout is 30 seconds
        /// so concurrent writers queue instead of failing immediately.
        /// </summary>
        /// <param name="databasePath">Path to the SQLite database file.</param>
        /// <param name="options">Relational options (table names, status promotion); <c>null</c> uses defaults.</param>
        /// <returns>A file-backed provider.</returns>
        /// <exception cref="ArgumentException"><paramref name="databasePath"/> is null or whitespace.</exception>
        public static SqliteWorkflowPersistenceProvider CreateFileBacked(
            string databasePath,
            RelationalPersistenceOptions? options = null)
        {
            if (string.IsNullOrWhiteSpace(databasePath))
            {
                throw new ArgumentException("Database path is required.", nameof(databasePath));
            }

            var builder = new SqliteConnectionStringBuilder
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                // Pooling keeps the file handle open after connections close, which blocks deleting
                // or moving the database file on Windows.
                Pooling = false,
                DefaultTimeout = 30,
            };
            return new SqliteWorkflowPersistenceProvider(builder.ConnectionString, options);
        }

        /// <inheritdoc />
        protected override DbConnection CreateConnection() => new SqliteConnection(_connectionString);
    }
}
