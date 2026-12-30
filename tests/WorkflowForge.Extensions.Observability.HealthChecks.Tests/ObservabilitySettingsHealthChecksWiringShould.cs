using System;
using WorkflowForge.Extensions.Observability.Performance.Configurations;

namespace WorkflowForge.Extensions.Observability.HealthChecks.Tests;

public class ObservabilitySettingsHealthChecksWiringShould
{
    [Fact]
    public void ReturnNull_GivenHealthChecksDisabled()
    {
        using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("HealthChecksDisabled");
        var settings = new ObservabilitySettings { EnableHealthChecks = false };

        Assert.Null(foundry.CreateHealthCheckServiceFromSettings(settings));
    }

    [Fact]
    public void CreateService_GivenHealthChecksEnabled()
    {
        using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("HealthChecksEnabled");
        var settings = new ObservabilitySettings { EnableHealthChecks = true };

        using var service = foundry.CreateHealthCheckServiceFromSettings(settings);

        Assert.NotNull(service);
    }

    [Fact]
    public void ThrowArgumentNullException_GivenNullArguments()
    {
        using var foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("HealthChecksNulls");
        var settings = new ObservabilitySettings();

        Assert.Throws<ArgumentNullException>(() => foundry.CreateHealthCheckServiceFromSettings(null!));
        Assert.Throws<ArgumentNullException>(() => ((global::WorkflowForge.Abstractions.IWorkflowFoundry)null!).CreateHealthCheckServiceFromSettings(settings));
    }
}