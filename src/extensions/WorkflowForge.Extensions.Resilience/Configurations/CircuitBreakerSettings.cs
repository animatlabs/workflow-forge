using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace WorkflowForge.Extensions.Resilience.Configurations
{
    /// <summary>
    /// Configuration settings for circuit breaker behavior in WorkflowForge operations.
    /// </summary>
    public sealed class CircuitBreakerSettings : IValidatableObject
    {
        /// <summary>
        /// Gets or sets a value indicating whether circuit breaker is enabled.
        /// </summary>
        public bool IsEnabled { get; set; } = false;

        /// <summary>
        /// Gets or sets the number of failures within <see cref="TimeWindow"/> that opens the circuit.
        /// </summary>
        [Range(1, 1000, ErrorMessage = "FailureThreshold must be between 1 and 1000")]
        public int FailureThreshold { get; set; } = 5;

        /// <summary>
        /// Gets or sets the time window for failure counting.
        /// </summary>
        [Range(typeof(TimeSpan), "00:00:01", "01:00:00",
               ErrorMessage = "TimeWindow must be between 1 second and 1 hour")]
        public TimeSpan TimeWindow { get; set; } = TimeSpan.FromMinutes(1);

        /// <summary>
        /// Gets or sets the duration to keep the circuit open before allowing a probe request.
        /// </summary>
        [Range(typeof(TimeSpan), "00:00:01", "01:00:00",
               ErrorMessage = "OpenDuration must be between 1 second and 1 hour")]
        public TimeSpan OpenDuration { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Gets or sets the number of concurrent test requests allowed in the half-open state.
        /// </summary>
        [Range(1, 100, ErrorMessage = "HalfOpenTestRequests must be between 1 and 100")]
        public int HalfOpenTestRequests { get; set; } = 1;

        /// <summary>
        /// Validates the circuit breaker settings.
        /// </summary>
        /// <param name="validationContext">The validation context.</param>
        /// <returns>A collection of validation results.</returns>
        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            var results = new List<ValidationResult>();

            if (FailureThreshold < 1)
            {
                results.Add(new ValidationResult(
                    "FailureThreshold must be at least 1.",
                    new[] { nameof(FailureThreshold) }));
            }

            if (TimeWindow < TimeSpan.FromSeconds(1) || TimeWindow > TimeSpan.FromHours(1))
            {
                results.Add(new ValidationResult(
                    "TimeWindow must be between 1 second and 1 hour.",
                    new[] { nameof(TimeWindow) }));
            }

            if (OpenDuration < TimeSpan.FromSeconds(1) || OpenDuration > TimeSpan.FromHours(1))
            {
                results.Add(new ValidationResult(
                    "OpenDuration must be between 1 second and 1 hour.",
                    new[] { nameof(OpenDuration) }));
            }

            if (HalfOpenTestRequests < 1)
            {
                results.Add(new ValidationResult(
                    "HalfOpenTestRequests must be at least 1.",
                    new[] { nameof(HalfOpenTestRequests) }));
            }

            return results;
        }

        /// <summary>
        /// Creates a deep copy of the current settings.
        /// </summary>
        /// <returns>A new <see cref="CircuitBreakerSettings"/> instance with copied values.</returns>
        public CircuitBreakerSettings Clone()
        {
            return new CircuitBreakerSettings
            {
                IsEnabled = IsEnabled,
                FailureThreshold = FailureThreshold,
                TimeWindow = TimeWindow,
                OpenDuration = OpenDuration,
                HalfOpenTestRequests = HalfOpenTestRequests
            };
        }
    }
}