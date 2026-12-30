namespace WorkflowForge.Extensions.Instances.Models
{
    /// <summary>Lifecycle transitions reported by <see cref="WorkflowInstanceRunner"/> events.</summary>
    public enum WorkflowInstanceTransition
    {
        /// <summary>The instance was registered and its first run started.</summary>
        Started = 0,

        /// <summary>The run paused on a wait step; the instance now expects a signal.</summary>
        Waiting = 1,

        /// <summary>A signal was accepted for the instance.</summary>
        SignalReceived = 2,

        /// <summary>The instance transitioned back to running (via a signal or an explicit resume).</summary>
        Resumed = 3,

        /// <summary>The run reached the end of the workflow.</summary>
        Completed = 4,

        /// <summary>The run failed (or a wait timed out); the instance is terminal.</summary>
        Failed = 5,
    }
}
