using System;
using System.Collections.Generic;

namespace WorkflowForge.Extensions.Instances.Models
{
    /// <summary>
    /// Serializable orchestration state for one workflow instance.
    /// </summary>
    public sealed class WorkflowInstanceRecord
    {
        /// <summary>Unique instance identifier.</summary>
        public Guid InstanceId { get; set; }

        /// <summary>Registered workflow name.</summary>
        public string WorkflowName { get; set; } = string.Empty;

        /// <summary>Registered workflow version.</summary>
        public int WorkflowVersion { get; set; }

        /// <summary>Current status.</summary>
        public WorkflowInstanceStatus Status { get; set; }

        /// <summary>When <see cref="Status"/> is <see cref="WorkflowInstanceStatus.Waiting"/>, the expected signal name.</summary>
        public string? ExpectedSignalName { get; set; }

        /// <summary>When the wait was created with an event key, the expected key; otherwise <c>null</c>.</summary>
        public string? ExpectedEventKey { get; set; }

        /// <summary>Stored version reported by the persistence provider (0 when it has no version support).</summary>
        public long ConcurrencyVersion { get; set; }

        /// <summary>Foundry property bag snapshot (input, signal payloads, workflow data).</summary>
        public Dictionary<string, object?> Properties { get; set; } = new();
    }
}