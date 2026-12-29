using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace WorkflowForge.Extensions.Observability.Performance.Configurations
{
    /// <summary>
    /// Configuration settings shared by the WorkflowForge observability extensions.
    /// Bind the <see cref="SectionName"/> configuration section, then pass the same instance to
    /// the Performance, HealthChecks, and OpenTelemetry extension methods.
    /// </summary>
    public sealed class ObservabilitySettings : IValidatableObject
    {
        /// <summary>
        /// Configuration section name for binding.
        /// </summary>
        public const string SectionName = "WorkflowForge:Observability";

        /// <summary>
        /// Gets or sets whether performance metrics collection is enabled.
        /// Default is true.
        /// </summary>
        public bool EnablePerformance { get; set; } = true;

        /// <summary>
        /// Gets or sets whether distributed tracing is enabled.
        /// Default is true.
        /// </summary>
        public bool EnableTracing { get; set; } = true;

        /// <summary>
        /// Gets or sets whether health checks are enabled.
        /// Default is true.
        /// </summary>
        public bool EnableHealthChecks { get; set; } = true;

        /// <summary>
        /// Validates the observability settings through <see cref="IValidatableObject"/>.
        /// </summary>
        /// <param name="validationContext">The validation context.</param>
        /// <returns>An empty sequence: all switches are independent, so no combination is invalid.</returns>
        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => Array.Empty<ValidationResult>();

        /// <summary>
        /// Validates the observability settings.
        /// </summary>
        /// <returns>An empty list: all switches are independent, so no combination is invalid.</returns>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("CodeQuality", "S2325", Justification = "Instance validation matches the other settings types in the observability extensions.")]
        public IList<string> Validate() => Array.Empty<string>();

        /// <summary>
        /// Creates a deep copy of the current settings.
        /// </summary>
        /// <returns>A new <see cref="ObservabilitySettings"/> instance with copied values.</returns>
        public ObservabilitySettings Clone()
        {
            return new ObservabilitySettings
            {
                EnablePerformance = EnablePerformance,
                EnableTracing = EnableTracing,
                EnableHealthChecks = EnableHealthChecks
            };
        }
    }
}