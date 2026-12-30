using System;
using System.Collections.Generic;

namespace WorkflowForge.Extensions.Persistence.Relational
{
    /// <summary>
    /// One numbered schema migration executed by
    /// <see cref="RelationalWorkflowPersistenceProviderBase.EnsureSchemaCreatedAsync"/>.
    /// Statements run in order inside a transaction, then the version is recorded.
    /// </summary>
    public sealed class RelationalMigration
    {
        /// <summary>
        /// Creates a migration.
        /// </summary>
        /// <param name="version">Positive, increasing migration number; <c>1</c> creates the snapshots table.</param>
        /// <param name="statements">SQL statements executed in order. Dialect defaults use
        /// <c>CREATE TABLE IF NOT EXISTS</c>; override the base provider's SQL for dialects without that syntax.</param>
        public RelationalMigration(int version, params string[] statements)
        {
            if (version <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(version), "Migration version must be positive.");
            }

            if (statements == null || statements.Length == 0)
            {
                throw new ArgumentException("At least one SQL statement is required.", nameof(statements));
            }

            Version = version;
            Statements = new List<string>(statements);
        }

        /// <summary>Migration number. Applied in ascending order; each runs at most once.</summary>
        public int Version { get; }

        /// <summary>SQL statements executed in order for this migration.</summary>
        public IReadOnlyList<string> Statements { get; }
    }
}
