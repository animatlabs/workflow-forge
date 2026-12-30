using System;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Observability.Performance.Configurations;

namespace WorkflowForge.Extensions.Observability.Performance
{
    /// <summary>
    /// Applies <see cref="ObservabilitySettings"/> to a foundry.
    /// </summary>
    public static class ObservabilitySettingsExtensions
    {
        /// <summary>
        /// Applies the performance portion of the observability settings.
        /// </summary>
        /// <param name="foundry">The workflow foundry.</param>
        /// <param name="settings">The shared observability settings.</param>
        /// <returns>
        /// True when performance monitoring is active; false when
        /// <see cref="ObservabilitySettings.EnablePerformance"/> is false.
        /// </returns>
        /// <exception cref="ArgumentNullException">Thrown when foundry or settings is null.</exception>
        public static bool EnablePerformanceMonitoringFromSettings(this IWorkflowFoundry foundry, ObservabilitySettings settings)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));

            if (!settings.EnablePerformance)
            {
                return false;
            }

            return foundry.EnablePerformanceMonitoring();
        }
    }
}