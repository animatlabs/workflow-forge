using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace WorkflowForge.Extensions.Persistence.Abstractions
{
    /// <summary>
    /// Optional lookup of waiting workflow instances by expected signal, for providers that can scan
    /// their snapshots. Implemented by <see cref="InMemoryWorkflowPersistenceProvider"/>; used by
    /// WorkflowForge.Extensions.Instances to fan a published signal out to every matching waiter.
    /// Providers without this capability keep instance-id-addressed signaling.
    /// </summary>
    public interface IWorkflowInstanceQuery
    {
        /// <summary>
        /// Returns the ids of instances currently waiting for a signal. When <paramref name="signalName"/>
        /// is null, every waiting instance is returned and <paramref name="eventKey"/> is ignored.
        /// When <paramref name="signalName"/> is set, only waits on that signal name are returned, and a
        /// null <paramref name="eventKey"/> matches keyless waits only (keyed waits require the exact key).
        /// </summary>
        /// <param name="signalName">Expected signal name to match, or null for every waiting instance.</param>
        /// <param name="eventKey">Expected event key to match; null matches only keyless waits.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Matching instance ids in unspecified order.</returns>
        Task<IReadOnlyList<Guid>> FindWaitingAsync(
            string? signalName = null,
            string? eventKey = null,
            CancellationToken cancellationToken = default);
    }
}
