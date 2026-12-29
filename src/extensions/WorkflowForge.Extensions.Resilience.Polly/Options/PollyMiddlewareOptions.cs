using System;
using System.Collections.Generic;
using WorkflowForge.Options;

namespace WorkflowForge.Extensions.Resilience.Polly.Options
{
    /// <summary>
    /// Configuration options for Polly resilience middleware.
    /// Provides resilience configuration for workflows including retry, circuit breaker and timeout.
    /// Inherits common options functionality from <see cref="WorkflowForgeOptionsBase"/>.
    /// </summary>
    public sealed class PollyMiddlewareOptions : WorkflowForgeOptionsBase
    {
        /// <summary>
        /// Default configuration section name for binding from appsettings.json.
        /// </summary>
        public const string DefaultSectionName = "WorkflowForge:Extensions:Polly";

        /// <summary>
        /// Initializes a new instance with default section name.
        /// </summary>
        public PollyMiddlewareOptions() : base(null, DefaultSectionName)
        {
        }

        /// <summary>
        /// Initializes a new instance with custom section name.
        /// </summary>
        /// <param name="sectionName">Custom configuration section name.</param>
        public PollyMiddlewareOptions(string sectionName) : base(sectionName, DefaultSectionName)
        {
        }

        /// <summary>Gets or sets the retry configuration.</summary>
        public PollyRetrySettings Retry { get; set; } = new();

        /// <summary>Gets or sets the circuit breaker configuration.</summary>
        public PollyCircuitBreakerSettings CircuitBreaker { get; set; } = new();

        /// <summary>Gets or sets the timeout configuration.</summary>
        public PollyTimeoutSettings Timeout { get; set; } = new();

        /// <summary>Gets or sets whether to enable comprehensive policies by default.</summary>
        public bool EnableComprehensivePolicies { get; set; } = false;

        /// <summary>Gets or sets the default tags to apply to all Polly metrics.</summary>
        public Dictionary<string, string> DefaultTags { get; set; } = new();

        /// <summary>Gets or sets whether to enable detailed Polly logging.</summary>
        public bool EnableDetailedLogging { get; set; } = true;

        /// <summary>
        /// Validates the configuration settings and returns any validation errors.
        /// </summary>
        /// <returns>A list of validation error messages, empty if valid.</returns>
        public override IList<string> Validate()
        {
            var errors = new List<string>();
            ValidateRetry(errors);
            ValidateCircuitBreaker(errors);
            ValidateTimeout(errors);
            return errors;
        }

        private void ValidateRetry(IList<string> errors)
        {
            if (!Retry.IsEnabled)
                return;

            AddRetryMaxAttemptsErrorIfInvalid(errors);
            AddRetryBaseDelayErrorIfInvalid(errors);
            AddRetryMaxDelayErrorIfInvalid(errors);
        }

        private void AddRetryMaxAttemptsErrorIfInvalid(IList<string> errors)
        {
            if (Retry.MaxRetryAttempts >= 1 && Retry.MaxRetryAttempts <= 100)
                return;
            errors.Add($"{SectionName}:Retry:MaxRetryAttempts must be between 1 and 100 (current value: {Retry.MaxRetryAttempts}). Disable retry with IsEnabled=false instead of 0.");
        }

        private void AddRetryBaseDelayErrorIfInvalid(IList<string> errors)
        {
            if (Retry.BaseDelay >= TimeSpan.Zero && Retry.BaseDelay <= TimeSpan.FromMinutes(10))
                return;
            errors.Add($"{SectionName}:Retry:BaseDelay must be between 0 and 10 minutes (current value: {Retry.BaseDelay})");
        }

        private void AddRetryMaxDelayErrorIfInvalid(IList<string> errors)
        {
            if (Retry.MaxDelay is null || Retry.MaxDelay >= Retry.BaseDelay)
                return;
            errors.Add($"{SectionName}:Retry:MaxDelay must be greater than or equal to BaseDelay (current value: {Retry.MaxDelay})");
        }

        private void ValidateCircuitBreaker(IList<string> errors)
        {
            if (!CircuitBreaker.IsEnabled)
                return;

            AddCircuitBreakerFailureThresholdErrorIfInvalid(errors);
            AddCircuitBreakerBreakDurationErrorIfInvalid(errors);
            AddCircuitBreakerSamplingDurationErrorIfInvalid(errors);
        }

        private void AddCircuitBreakerFailureThresholdErrorIfInvalid(IList<string> errors)
        {
            if (CircuitBreaker.FailureThreshold >= 1 && CircuitBreaker.FailureThreshold <= 1000)
                return;
            errors.Add($"{SectionName}:CircuitBreaker:FailureThreshold must be between 1 and 1000 (current value: {CircuitBreaker.FailureThreshold})");
        }

        private void AddCircuitBreakerBreakDurationErrorIfInvalid(IList<string> errors)
        {
            if (CircuitBreaker.BreakDuration >= TimeSpan.FromMilliseconds(500) && CircuitBreaker.BreakDuration <= TimeSpan.FromHours(24))
                return;
            errors.Add($"{SectionName}:CircuitBreaker:BreakDuration must be between 0.5 seconds and 24 hours (current value: {CircuitBreaker.BreakDuration})");
        }

        private void AddCircuitBreakerSamplingDurationErrorIfInvalid(IList<string> errors)
        {
            if (CircuitBreaker.SamplingDuration >= TimeSpan.FromMilliseconds(500) && CircuitBreaker.SamplingDuration <= TimeSpan.FromHours(24))
                return;
            errors.Add($"{SectionName}:CircuitBreaker:SamplingDuration must be between 0.5 seconds and 24 hours (current value: {CircuitBreaker.SamplingDuration})");
        }

        private void ValidateTimeout(IList<string> errors)
        {
            if (!Timeout.IsEnabled)
                return;

            AddTimeoutDefaultTimeoutErrorIfInvalid(errors);
        }

        private void AddTimeoutDefaultTimeoutErrorIfInvalid(IList<string> errors)
        {
            if (Timeout.DefaultTimeout > TimeSpan.Zero && Timeout.DefaultTimeout <= TimeSpan.FromHours(24))
                return;
            errors.Add($"{SectionName}:Timeout:DefaultTimeout must be greater than zero and at most 24 hours (current value: {Timeout.DefaultTimeout})");
        }

        /// <summary>
        /// Creates a deep copy of this options instance.
        /// </summary>
        /// <returns>A new instance with the same configuration values.</returns>
        public override object Clone()
        {
            return new PollyMiddlewareOptions(SectionName)
            {
                Enabled = Enabled,
                Retry = Retry.Clone(),
                CircuitBreaker = CircuitBreaker.Clone(),
                Timeout = Timeout.Clone(),
                EnableComprehensivePolicies = EnableComprehensivePolicies,
                DefaultTags = new Dictionary<string, string>(DefaultTags),
                EnableDetailedLogging = EnableDetailedLogging
            };
        }
    }

    // Keep nested settings classes in same file for consistency with original

    #region Nested Settings Classes

    /// <summary>
    /// Configuration settings for Polly retry behavior.
    /// </summary>
    public sealed class PollyRetrySettings
    {
        /// <summary>Gets or sets whether retry is enabled.</summary>
        public bool IsEnabled { get; set; } = true;

        /// <summary>Gets or sets the maximum number of retry attempts.</summary>
        public int MaxRetryAttempts { get; set; } = 3;

        /// <summary>Gets or sets the base delay between retries.</summary>
        public TimeSpan BaseDelay { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Gets or sets the maximum delay between retries (a cap for exponential backoff).
        /// When null, the computed delay is not capped.
        /// </summary>
        public TimeSpan? MaxDelay { get; set; }

        /// <summary>Gets or sets the backoff strategy (Linear, Exponential, etc.).</summary>
        public string BackoffType { get; set; } = "Exponential";

        /// <summary>Gets or sets whether to use jitter for retry delays.</summary>
        public bool UseJitter { get; set; } = true;

        /// <summary>Creates a shallow copy of this <see cref="PollyRetrySettings"/> instance.</summary>
        public PollyRetrySettings Clone() => new()
        {
            IsEnabled = IsEnabled,
            MaxRetryAttempts = MaxRetryAttempts,
            BaseDelay = BaseDelay,
            MaxDelay = MaxDelay,
            BackoffType = BackoffType,
            UseJitter = UseJitter
        };
    }

    /// <summary>
    /// Configuration settings for Polly circuit breaker.
    /// </summary>
    public sealed class PollyCircuitBreakerSettings
    {
        /// <summary>Gets or sets whether circuit breaker is enabled.</summary>
        public bool IsEnabled { get; set; } = false;

        /// <summary>
        /// Gets or sets the number of failures expected within the <see cref="MinimumThroughput"/>
        /// sampling window before the circuit opens. When greater than or equal to
        /// <see cref="MinimumThroughput"/>, the circuit opens once every call in the window has failed.
        /// </summary>
        public int FailureThreshold { get; set; } = 5;

        /// <summary>Gets or sets the duration to keep the circuit open.</summary>
        public TimeSpan BreakDuration { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Gets or sets the sampling duration for failure rate calculation.</summary>
        public TimeSpan SamplingDuration { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Gets or sets the minimum throughput before circuit can break.</summary>
        public int MinimumThroughput { get; set; } = 10;

        /// <summary>Creates a shallow copy of this <see cref="PollyCircuitBreakerSettings"/> instance.</summary>
        public PollyCircuitBreakerSettings Clone() => new()
        {
            IsEnabled = IsEnabled,
            FailureThreshold = FailureThreshold,
            BreakDuration = BreakDuration,
            SamplingDuration = SamplingDuration,
            MinimumThroughput = MinimumThroughput
        };
    }

    /// <summary>
    /// Configuration settings for Polly timeout.
    /// </summary>
    public sealed class PollyTimeoutSettings
    {
        /// <summary>Gets or sets whether timeout is enabled.</summary>
        public bool IsEnabled { get; set; } = false;

        /// <summary>Gets or sets the default timeout duration.</summary>
        public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Creates a shallow copy of this <see cref="PollyTimeoutSettings"/> instance.</summary>
        public PollyTimeoutSettings Clone() => new()
        {
            IsEnabled = IsEnabled,
            DefaultTimeout = DefaultTimeout
        };
    }

    #endregion Nested Settings Classes
}
