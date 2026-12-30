using System;

namespace WorkflowForge.Extensions.Instances.Models
{
    /// <summary>
    /// Describes one instance lifecycle transition raised by <see cref="WorkflowInstanceRunner"/>.
    /// Handlers are observers: exceptions they throw are isolated and never affect the run.
    /// </summary>
    public sealed class WorkflowInstanceLifecycleEventArgs : EventArgs
    {
        /// <summary>Instance the transition happened on.</summary>
        public Guid InstanceId { get; }

        /// <summary>Registered workflow name.</summary>
        public string WorkflowName { get; }

        /// <summary>Registered workflow version.</summary>
        public int WorkflowVersion { get; }

        /// <summary>The transition that occurred.</summary>
        public WorkflowInstanceTransition Transition { get; }

        /// <summary>
        /// Signal name for <see cref="WorkflowInstanceTransition.Waiting"/>,
        /// <see cref="WorkflowInstanceTransition.SignalReceived"/> and a
        /// <see cref="WorkflowInstanceTransition.Resumed"/> transition raised by
        /// <c>SignalAsync</c>/<c>PublishSignalAsync</c>; <c>null</c> for a resume without a signal.
        /// </summary>
        public string? SignalName { get; }

        /// <summary>Event key of the wait, when the wait was keyed; otherwise <c>null</c>.</summary>
        public string? EventKey { get; }

        /// <summary>Signal payload for <see cref="WorkflowInstanceTransition.SignalReceived"/>; otherwise <c>null</c>.</summary>
        public object? Payload { get; }

        /// <summary>The failure for <see cref="WorkflowInstanceTransition.Failed"/>; otherwise <c>null</c>.</summary>
        public Exception? Exception { get; }

        /// <summary>UTC instant the transition was observed.</summary>
        public DateTimeOffset OccurredAt { get; }

        /// <summary>Creates transition details.</summary>
        public WorkflowInstanceLifecycleEventArgs(
            Guid instanceId,
            string workflowName,
            int workflowVersion,
            WorkflowInstanceTransition transition,
            string? signalName = null,
            string? eventKey = null,
            object? payload = null,
            Exception? exception = null)
        {
            InstanceId = instanceId;
            WorkflowName = workflowName;
            WorkflowVersion = workflowVersion;
            Transition = transition;
            SignalName = signalName;
            EventKey = eventKey;
            Payload = payload;
            Exception = exception;
            OccurredAt = DateTimeOffset.UtcNow;
        }
    }
}
