using System;

namespace WorkflowForge.Extensions.Instances.Models
{
    /// <summary>
    /// External signal directed at a workflow instance. With <see cref="InstanceId"/> set it addresses one
    /// instance; with an empty <see cref="InstanceId"/> it publishes by <see cref="SignalName"/> and
    /// <see cref="EventKey"/> to every matching waiter.
    /// </summary>
    public sealed class WorkflowSignalEnvelope
    {
        /// <summary>Target instance; leave empty to publish to every matching waiter.</summary>
        public Guid InstanceId { get; set; }

        /// <summary>Signal name (must match the paused operation).</summary>
        public string SignalName { get; set; } = string.Empty;

        /// <summary>Optional event key for a published envelope; ignored when <see cref="InstanceId"/> addresses the target.</summary>
        public string? EventKey { get; set; }

        /// <summary>Optional payload stored on the foundry before resume.</summary>
        public object? Payload { get; set; }
    }
}