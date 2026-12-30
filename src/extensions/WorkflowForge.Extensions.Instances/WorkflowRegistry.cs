using System;
using System.Collections.Concurrent;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Instances.Abstractions;

namespace WorkflowForge.Extensions.Instances
{
    /// <summary>Thread-safe in-memory workflow registry.</summary>
    public sealed class WorkflowRegistry : IWorkflowRegistry
    {
        private readonly ConcurrentDictionary<(string Name, int Version), Func<IWorkflow>> _factories = new();

        /// <inheritdoc />
        public void Register(string workflowName, int workflowVersion, Func<IWorkflow> factory)
        {
            if (string.IsNullOrWhiteSpace(workflowName))
            {
                throw new ArgumentException("Workflow name is required.", nameof(workflowName));
            }

            if (factory == null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            if (workflowVersion < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(workflowVersion));
            }

            _factories[(workflowName, workflowVersion)] = factory;
        }

        /// <inheritdoc />
        public bool TryResolve(string workflowName, int workflowVersion, out Func<IWorkflow>? factory)
        {
            if (string.IsNullOrWhiteSpace(workflowName))
            {
                factory = null;
                return false;
            }

            return _factories.TryGetValue((workflowName, workflowVersion), out factory);
        }
    }
}