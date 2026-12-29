using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Instances.Models;

namespace WorkflowForge.Extensions.Instances.Abstractions
{
    /// <summary>
    /// Ingest path for external signals before they reach <see cref="WorkflowInstanceRunner"/>.
    /// </summary>
    public interface IWorkflowSignalDelivery
    {
        /// <summary>Delivers a signal envelope to the runner.</summary>
        /// <param name="envelope">Signal target and payload.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        Task DeliverAsync(WorkflowSignalEnvelope envelope, CancellationToken cancellationToken = default);
    }
}