using System;
using WorkflowForge.Abstractions;

namespace WorkflowForge.Extensions.Instances.Abstractions
{
    /// <summary>
    /// Maps workflow name and version to a factory that builds a runnable workflow.
    /// </summary>
    public interface IWorkflowRegistry
    {
        /// <summary>Registers a workflow factory for the given name and version.</summary>
        /// <param name="workflowName">Logical workflow name.</param>
        /// <param name="workflowVersion">Version number (typically starts at 1).</param>
        /// <param name="factory">
        /// Creates a runnable workflow definition. Invoked once per run; the caller takes ownership
        /// of the returned workflow and disposes it, so factories must build a fresh instance each time.
        /// </param>
        void Register(string workflowName, int workflowVersion, Func<IWorkflow> factory);

        /// <summary>Resolves a factory when registered.</summary>
        /// <param name="workflowName">Logical workflow name.</param>
        /// <param name="workflowVersion">Version number.</param>
        /// <param name="factory">Resolved factory, or <c>null</c> when not registered.</param>
        /// <returns><c>true</c> when a factory was found.</returns>
        bool TryResolve(string workflowName, int workflowVersion, out Func<IWorkflow>? factory);
    }
}