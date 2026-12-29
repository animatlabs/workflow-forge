using System;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions.Observability.Performance.Configurations;

namespace WorkflowForge.Extensions.Observability.OpenTelemetry
{
    /// <summary>
    /// Applies <see cref="ObservabilitySettings"/> to the OpenTelemetry extension.
    /// </summary>
    public static class ObservabilitySettingsOpenTelemetryExtensions
    {
        /// <summary>
        /// Enables OpenTelemetry when tracing is enabled in the settings.
        /// </summary>
        /// <param name="foundry">The workflow foundry.</param>
        /// <param name="settings">The shared observability settings.</param>
        /// <param name="configure">Optional callback to customize the telemetry options.</param>
        /// <returns>
        /// True when OpenTelemetry was enabled; false when
        /// <see cref="ObservabilitySettings.EnableTracing"/> is false or it was already enabled.
        /// </returns>
        /// <exception cref="ArgumentNullException">Thrown when foundry or settings is null.</exception>
        public static bool EnableOpenTelemetryFromSettings(
            this IWorkflowFoundry foundry,
            ObservabilitySettings settings,
            Action<WorkflowForgeOpenTelemetryOptions>? configure = null)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));

            if (!settings.EnableTracing)
            {
                return false;
            }

            var options = new WorkflowForgeOpenTelemetryOptions();
            configure?.Invoke(options);
            return foundry.EnableOpenTelemetry(options);
        }
    }
}