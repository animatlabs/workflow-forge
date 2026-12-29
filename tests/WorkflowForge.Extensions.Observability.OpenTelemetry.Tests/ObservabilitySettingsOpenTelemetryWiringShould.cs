using System;
using WorkflowForge.Extensions.Observability.Performance.Configurations;

namespace WorkflowForge.Extensions.Observability.OpenTelemetry.Tests;

public class ObservabilitySettingsOpenTelemetryWiringShould
{
    [Fact]
    public void ReturnFalse_GivenTracingDisabled()
    {
        using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("TracingDisabled");
        var settings = new ObservabilitySettings { EnableTracing = false };

        Assert.False(foundry.EnableOpenTelemetryFromSettings(settings));
        Assert.Null(foundry.GetOpenTelemetryService());
    }

    [Fact]
    public void EnableTelemetry_GivenTracingEnabled()
    {
        using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("TracingEnabled");
        var settings = new ObservabilitySettings { EnableTracing = true };

        var enabled = foundry.EnableOpenTelemetryFromSettings(settings, options =>
        {
            options.ServiceName = "ObservabilityTests";
            options.EnableSystemMetrics = false;
        });

        Assert.True(enabled);
        Assert.Equal("ObservabilityTests", foundry.GetOpenTelemetryService()?.ServiceName);
        foundry.DisableOpenTelemetry();
    }

    [Fact]
    public void ThrowArgumentNullException_GivenNullArguments()
    {
        using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("TelemetryNulls");
        var settings = new ObservabilitySettings();

        Assert.Throws<ArgumentNullException>(() => foundry.EnableOpenTelemetryFromSettings(null!));
        Assert.Throws<ArgumentNullException>(() => ((global::WorkflowForge.Abstractions.IWorkflowFoundry)null!).EnableOpenTelemetryFromSettings(settings));
    }
}