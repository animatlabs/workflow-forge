using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Extensions.Persistence
{
    /// <summary>
    /// Reserved snapshot property keys that distinguish orchestration-owned snapshots from crash recovery.
    /// </summary>
    public static class PersistenceOrchestrationMarkers
    {
        /// <summary>
        /// When present on a snapshot, bulk recovery must not resume it as a generic crashed workflow.
        /// </summary>
        public const string InstanceOrchestration = "__wf_instance_orchestration__";

        /// <summary>
        /// Returns <c>true</c> when <paramref name="snapshot"/> is owned by the Instances extension.
        /// </summary>
        public static bool IsInstanceOrchestration(WorkflowExecutionSnapshot snapshot)
        {
            if (snapshot?.Properties == null)
            {
                return false;
            }

            if (!snapshot.Properties.TryGetValue(InstanceOrchestration, out var value) || value == null)
            {
                return false;
            }

            return value switch
            {
                bool b => b,
                string s => string.Equals(s, "true", System.StringComparison.OrdinalIgnoreCase),
                _ => false
            };
        }
    }
}