using System;

namespace WorkflowForge.Extensions.Persistence.Relational
{
    /// <summary>
    /// Options for <see cref="RelationalWorkflowPersistenceProviderBase"/> and its derived providers.
    /// </summary>
    public sealed class RelationalPersistenceOptions
    {
        /// <summary>Default name of the table holding workflow snapshots.</summary>
        public const string DefaultSnapshotsTableName = "workflow_snapshots";

        /// <summary>Default name of the table tracking applied schema migrations.</summary>
        public const string DefaultSchemaVersionTableName = "workflow_schema_version";

        /// <summary>
        /// Default snapshot property key promoted to the queryable status column. Matches the
        /// reserved status key of the Instances extension (<c>InstanceSnapshotKeys.Status</c>).
        /// </summary>
        public const string DefaultStatusPropertyKey = "__wf_instance_status__";

        /// <summary>Table holding one row per persisted snapshot. Must be a valid unquoted identifier.</summary>
        public string SnapshotsTableName { get; set; } = DefaultSnapshotsTableName;

        /// <summary>Table tracking applied schema migrations. Must be a valid unquoted identifier.</summary>
        public string SchemaVersionTableName { get; set; } = DefaultSchemaVersionTableName;

        /// <summary>
        /// Snapshot property key whose value is promoted to the status column for
        /// <see cref="RelationalWorkflowPersistenceProviderBase.FindByStatusAsync"/> queries.
        /// Defaults to the Instances extension's reserved status key; set to <c>null</c> to stop
        /// promoting any property (the status column stays empty and status queries return nothing).
        /// </summary>
        public string? StatusPropertyKey { get; set; } = DefaultStatusPropertyKey;

        /// <summary>
        /// Optional best-effort notification for a snapshot row that could not be deserialized
        /// during a status query. Callback exceptions are ignored so other valid rows are returned.
        /// </summary>
        public Action<Guid, Guid, Exception>? OnMalformedSnapshot { get; set; }
    }
}
