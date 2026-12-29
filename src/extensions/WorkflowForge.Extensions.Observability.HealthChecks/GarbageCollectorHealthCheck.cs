using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Extensions.Observability.HealthChecks.Abstractions;

namespace WorkflowForge.Extensions.Observability.HealthChecks
{
    /// <summary>
    /// Built-in health check for monitoring garbage collection performance.
    /// </summary>
    public sealed class GarbageCollectorHealthCheck : IHealthCheck
    {
        /// <summary>
        /// Gets the name of the health check.
        /// </summary>
        public string Name => "GarbageCollector";

        /// <summary>
        /// Gets the description of what this health check validates.
        /// </summary>
        public string Description => "Monitors garbage collection performance and pressure";

        /// <summary>
        /// Executes the health check asynchronously.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task representing the health check result.</returns>
        public Task<HealthCheckResult> CheckHealthAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var gen0Collections = GC.CollectionCount(0);
                var gen1Collections = GC.CollectionCount(1);
                var gen2Collections = GC.CollectionCount(2);
                var totalMemory = GC.GetTotalMemory(forceFullCollection: false);

                var data = new Dictionary<string, object>
                {
                    ["Gen0Collections"] = gen0Collections,
                    ["Gen1Collections"] = gen1Collections,
                    ["Gen2Collections"] = gen2Collections,
                    ["TotalMemoryMB"] = totalMemory / (1024.0 * 1024.0)
                };

                // Assess GC pressure
                HealthStatus status;
                string description;

                // Process-lifetime average, not a current-window rate: GC.CollectionCount
                // returns totals since process start, so a long-running host trends toward
                // Degraded regardless of recent pressure.
                var gen2Ratio = gen0Collections > 0 ? (double)gen2Collections / gen0Collections : 0;

                // Both tiers report Degraded; only the description distinguishes heavy
                // from moderate pressure. Escalating the >10% tier to Unhealthy would
                // change observable status and is deferred to 3.0.
                if (gen2Ratio > 0.05)
                {
                    status = HealthStatus.Degraded;
                    description = gen2Ratio > 0.1
                        ? $"High GC pressure: {gen2Collections} Gen2 collections ({gen2Ratio:P1} ratio)"
                        : $"Moderate GC pressure: {gen2Collections} Gen2 collections ({gen2Ratio:P1} ratio)";
                }
                else
                {
                    status = HealthStatus.Healthy;
                    description = $"GC performance normal: {gen2Collections} Gen2 collections";
                }

                return Task.FromResult(new HealthCheckResult(status, description, data: data));
            }
            catch (Exception ex)
            {
                return Task.FromResult(HealthCheckResult.Unhealthy("Failed to check GC status", ex));
            }
        }
    }
}