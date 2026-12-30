namespace WorkflowForge.Extensions.Instances.Models
{
    /// <summary>High-level orchestration state for an instance.</summary>
    public enum WorkflowInstanceStatus
    {
        /// <summary>Execution is in progress.</summary>
        Running = 0,

        /// <summary>Paused until an external signal arrives.</summary>
        Waiting = 1,

        /// <summary>All operations completed successfully.</summary>
        Completed = 2,

        /// <summary>Execution failed (non-pause).</summary>
        Failed = 3,

        /// <summary>Execution was cancelled before completion.</summary>
        Interrupted = 4,
    }
}