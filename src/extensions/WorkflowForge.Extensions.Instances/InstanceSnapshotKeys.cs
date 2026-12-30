namespace WorkflowForge.Extensions.Instances
{
    /// <summary>Reserved foundry and snapshot property keys for the Instances extension.</summary>
    internal static class InstanceSnapshotKeys
    {
        /// <summary>Prefix shared by every reserved Instances snapshot property key.</summary>
        internal const string ReservedPrefix = "__wf_instance_";

        /// <summary>Snapshot property: <see cref="Models.WorkflowInstanceStatus"/> as a string.</summary>
        public const string Status = "__wf_instance_status__";

        /// <summary>Snapshot property: signal name when status is waiting.</summary>
        public const string ExpectedSignal = "__wf_instance_expected_signal__";

        /// <summary>Snapshot property: optional event key when status is waiting on a keyed wait.</summary>
        public const string ExpectedEventKey = "__wf_instance_expected_event_key__";

        /// <summary>Snapshot property: UTC instant the instance paused, written whenever status becomes waiting.</summary>
        public const string WaitingSince = "__wf_instance_waiting_since__";

        /// <summary>Snapshot property: registered workflow name.</summary>
        public const string WorkflowName = "__wf_instance_workflow_name__";

        /// <summary>Snapshot property: registered workflow version.</summary>
        public const string WorkflowVersion = "__wf_instance_workflow_version__";

        /// <summary>Seed for the deterministic workflow snapshot GUID shared by all instance snapshots.</summary>
        public const string WorkflowKeyName = "WorkflowForge.Extensions.Instances";
    }
}