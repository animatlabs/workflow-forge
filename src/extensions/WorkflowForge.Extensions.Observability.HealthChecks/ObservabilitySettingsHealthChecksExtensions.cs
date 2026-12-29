using System;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Observability.Performance.Configurations;

namespace WorkflowForge.Extensions.Observability.HealthChecks
{
    /// <summary>
    /// Applies <see cref="ObservabilitySettings"/> to the health-check extension.
    /// </summary>
    public static class ObservabilitySettingsHealthChecksExtensions
    {
        /// <summary>
        /// Creates a health-check service when health checks are enabled in the settings.
        /// </summary>
        /// <param name="foundry">The workflow foundry.</param>
        /// <param name="settings">The shared observability settings.</param>
        /// <param name="checkInterval">Optional interval for periodic health checks.</param>
        /// <returns>
        /// A new <see cref="HealthCheckService"/>, or null when
        /// <see cref="ObservabilitySettings.EnableHealthChecks"/> is false.
        /// </returns>
        /// <exception cref="ArgumentNullException">Thrown when foundry or settings is null.</exception>
        public static HealthCheckService? CreateHealthCheckServiceFromSettings(
            this IWorkflowFoundry foundry,
            ObservabilitySettings settings,
            TimeSpan? checkInterval = null)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));

            return settings.EnableHealthChecks
                ? foundry.CreateHealthCheckService(checkInterval)
                : null;
        }
    }
}