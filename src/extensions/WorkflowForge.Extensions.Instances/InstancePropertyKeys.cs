using System;

namespace WorkflowForge.Extensions.Instances
{
    /// <summary>Reserved foundry property keys for the Instances extension.</summary>
    internal static class InstancePropertyKeys
    {
        /// <summary>Prefix shared by every reserved Instances property key.</summary>
        internal const string ReservedPrefix = "__wf_instance_";

        /// <summary>Prefix of the foundry key holding a delivered signal payload.</summary>
        internal const string SignalPayloadPrefix = "__wf_instance_signal__";

        /// <summary>Well-known key for workflow input passed to <see cref="WorkflowInstanceRunner.StartAsync"/>.</summary>
        public const string Input = "__wf_instance_input__";

        /// <summary>Foundry key holding a wait's timeout in <see cref="System.TimeSpan"/> ticks, set by a timed <see cref="Operations.WaitForSignalWorkflowOperation"/> before it pauses.</summary>
        public const string WaitTimeout = "__wf_instance_wait_timeout__";

        /// <summary>Foundry key for a delivered signal payload.</summary>
        /// <param name="signalName">Signal name.</param>
        /// <returns>Property key used by <see cref="Operations.WaitForSignalWorkflowOperation"/>.</returns>
        public static string SignalPayload(string signalName)
        {
            if (string.IsNullOrWhiteSpace(signalName))
            {
                throw new ArgumentException("Signal name is required.", nameof(signalName));
            }

            return SignalPayloadPrefix + signalName;
        }
    }
}