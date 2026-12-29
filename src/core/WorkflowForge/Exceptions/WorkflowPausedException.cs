using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Serialization;

namespace WorkflowForge.Exceptions
{
    /// <summary>
    /// Control-flow exception indicating the workflow intentionally paused (for example waiting for an external signal).
    /// The smith does not run compensation for this exception.
    /// </summary>
    /// <remarks>
    /// Typically thrown by <c>WorkflowForge.Extensions.Instances</c> wait operations or custom operations.
    /// Callers should persist orchestration state and resume later; this is not a workflow failure.
    /// </remarks>
    [Serializable]
    public sealed class WorkflowPausedException : WorkflowForgeException
    {
        /// <summary>
        /// Initializes a new instance waiting for the given signal name.
        /// </summary>
        /// <param name="signalName">The signal the workflow expects before resuming.</param>
        /// <param name="message">Optional message; a default is used when null.</param>
        /// <exception cref="ArgumentNullException"><paramref name="signalName"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="signalName"/> is empty or whitespace.</exception>
        public WorkflowPausedException(string signalName, string? message = null)
            : base(message ?? $"Workflow paused waiting for signal '{signalName}'.")
        {
            if (signalName is null)
            {
                throw new ArgumentNullException(nameof(signalName));
            }

            if (string.IsNullOrWhiteSpace(signalName))
            {
                throw new ArgumentException("Signal name is required.", nameof(signalName));
            }

            SignalName = signalName;
        }

        /// <summary>
        /// Initializes a new instance waiting for the given signal name and optional event key.
        /// </summary>
        /// <param name="signalName">The signal the workflow expects before resuming.</param>
        /// <param name="eventKey">Optional correlation key distinguishing this wait from other waits on the same signal name.</param>
        /// <param name="message">Optional message; a default is used when null.</param>
        /// <exception cref="ArgumentNullException"><paramref name="signalName"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="signalName"/> is empty or whitespace.</exception>
        public WorkflowPausedException(string signalName, string? eventKey, string? message)
            : base(message ?? (eventKey is null
                ? $"Workflow paused waiting for signal '{signalName}'."
                : $"Workflow paused waiting for signal '{signalName}' (event key '{eventKey}')."))
        {
            if (signalName is null)
            {
                throw new ArgumentNullException(nameof(signalName));
            }

            if (string.IsNullOrWhiteSpace(signalName))
            {
                throw new ArgumentException("Signal name is required.", nameof(signalName));
            }

            SignalName = signalName;
            EventKey = eventKey;
        }

        /// <summary>Gets the signal name this pause expects.</summary>
        public string SignalName { get; }

        /// <summary>
        /// Gets the optional event key this pause expects. When set, only a signal matching both
        /// <see cref="SignalName"/> and this key satisfies the wait; <c>null</c> waits accept any
        /// instance-addressed delivery of <see cref="SignalName"/>.
        /// </summary>
        public string? EventKey { get; }

        /// <summary>Initializes a new instance with serialized data.</summary>
        private WorkflowPausedException(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
            SignalName = info.GetString(nameof(SignalName)) ?? string.Empty;
            EventKey = info.GetString(nameof(EventKey));
        }

        /// <inheritdoc />
#pragma warning disable SYSLIB0051 // Required for .NET Framework 4.8 serialization compatibility

        [SuppressMessage("Usage", "CA2236:Call base class methods on ISerializable types", Justification = "Required for .NET Framework 4.8 binary serialization")]
        public override void GetObjectData(SerializationInfo info, StreamingContext context)
        {
            base.GetObjectData(info, context);
            info.AddValue(nameof(SignalName), SignalName);
            info.AddValue(nameof(EventKey), EventKey);
        }

#pragma warning restore SYSLIB0051
    }
}