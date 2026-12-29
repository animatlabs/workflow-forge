using System;
using System.ComponentModel.DataAnnotations;
using WorkflowForge.Extensions.Observability.Performance.Configurations;

namespace WorkflowForge.Extensions.Observability.Performance.Tests;

public class ObservabilitySettingsWiringShould
{
    [Fact]
    public void ReturnFalse_GivenPerformanceDisabled()
    {
        using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("ObservabilityDisabled");
        var settings = new ObservabilitySettings { EnablePerformance = false };

        Assert.False(foundry.EnablePerformanceMonitoringFromSettings(settings));
        Assert.Null(foundry.GetPerformanceStatistics());
    }

    [Fact]
    public void EnableMonitoring_GivenPerformanceEnabled()
    {
        using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("ObservabilityEnabled");
        var settings = new ObservabilitySettings { EnablePerformance = true };

        Assert.True(foundry.EnablePerformanceMonitoringFromSettings(settings));
        Assert.NotNull(foundry.GetPerformanceStatistics());
    }

    [Fact]
    public void ExposeSectionNameAndClone()
    {
        var settings = new ObservabilitySettings
        {
            EnablePerformance = false,
            EnableTracing = false,
            EnableHealthChecks = false
        };

        var clone = settings.Clone();

        Assert.Equal("WorkflowForge:Observability", ObservabilitySettings.SectionName);
        Assert.NotSame(settings, clone);
        Assert.Equal(settings.EnablePerformance, clone.EnablePerformance);
        Assert.Equal(settings.EnableTracing, clone.EnableTracing);
        Assert.Equal(settings.EnableHealthChecks, clone.EnableHealthChecks);
        Assert.Empty(settings.Validate());
        Assert.Empty(((IValidatableObject)settings).Validate(new ValidationContext(settings)));
        Assert.Same(typeof(ObservabilitySettings).Assembly, typeof(global::WorkflowForge.WorkflowForge).Assembly);
    }

    [Fact]
    public void ThrowArgumentNullException_GivenNullArguments()
    {
        using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("ObservabilityNulls");
        var settings = new ObservabilitySettings();

        Assert.Throws<ArgumentNullException>(() => foundry.EnablePerformanceMonitoringFromSettings(null!));
        Assert.Throws<ArgumentNullException>(() => ((global::WorkflowForge.Abstractions.IWorkflowFoundry)null!).EnablePerformanceMonitoringFromSettings(settings));
    }
}