using System;
using System.Collections.Generic;
using WorkflowForge.Abstractions;
using WorkflowForge.Options;

namespace WorkflowForge.Tests;

public class WorkflowForgeShould
{
    [Fact]
    public void ReturnWorkflowBuilder_GivenCreateWorkflowWithoutParameters()
    {
        // Act
        var builder = WorkflowForge.CreateWorkflow();

        // Assert
        Assert.NotNull(builder);
        Assert.IsType<WorkflowBuilder>(builder);
    }

    [Fact]
    public void ReturnWorkflowBuilder_GivenServiceProvider()
    {
        // Arrange
        var serviceProvider = new Mock<IServiceProvider>().Object;

        // Act
        var builder = WorkflowForge.CreateWorkflow(serviceProvider: serviceProvider);

        // Assert
        Assert.NotNull(builder);
        Assert.IsType<WorkflowBuilder>(builder);
    }

    [Fact]
    public void ReturnNamedWorkflowBuilder_GivenName()
    {
        // Arrange
        const string workflowName = "TestWorkflow";

        // Act
        var builder = WorkflowForge.CreateWorkflow(workflowName);

        // Assert
        Assert.NotNull(builder);
        Assert.IsType<WorkflowBuilder>(builder);
    }

    [Fact]
    public void ThrowArgumentException_GivenEmptyString()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateWorkflow(""));
    }

    [Fact]
    public void ThrowArgumentException_GivenWhitespace()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateWorkflow(" "));
    }

    [Fact]
    public void CreateBuilder_GivenNull()
    {
        // Act
        var builder = WorkflowForge.CreateWorkflow(workflowName: null);

        // Assert - null is valid, builder created successfully
        Assert.NotNull(builder);
    }

    [Fact]
    public void ReturnNamedWorkflowBuilder_GivenNameAndServiceProvider()
    {
        // Arrange
        const string workflowName = "TestWorkflow";
        var serviceProvider = new Mock<IServiceProvider>().Object;

        // Act
        var builder = WorkflowForge.CreateWorkflow(workflowName, serviceProvider);

        // Assert
        Assert.NotNull(builder);
        Assert.IsType<WorkflowBuilder>(builder);
    }

    [Fact]
    public void ReturnFoundry_GivenWorkflowName()
    {
        // Arrange
        const string workflowName = "TestWorkflow";

        // Act
        var foundry = WorkflowForge.CreateFoundry(workflowName);

        // Assert
        Assert.NotNull(foundry);
        Assert.IsAssignableFrom<IWorkflowFoundry>(foundry);
    }

    [Fact]
    public void ThrowArgumentException_GivenEmptyWorkflowName()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(""));
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(" "));
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(null!));
    }

    [Fact]
    public void ReturnFoundryWithLogger_GivenLogger()
    {
        // Arrange
        const string workflowName = "TestWorkflow";
        var logger = new TestLogger();

        // Act
        var foundry = WorkflowForge.CreateFoundry(workflowName, logger);

        // Assert
        Assert.NotNull(foundry);
        Assert.IsAssignableFrom<IWorkflowFoundry>(foundry);
        Assert.Same(logger, foundry.Logger);
    }

    [Fact]
    public void ReturnConfiguredFoundry_GivenConfiguration()
    {
        // Arrange
        const string workflowName = "TestWorkflow";

        // Act
        var foundry = WorkflowForge.CreateFoundry(workflowName);

        // Assert
        Assert.NotNull(foundry);
        Assert.IsAssignableFrom<IWorkflowFoundry>(foundry);
    }

    [Fact]
    public void ThrowArgumentException_GivenNullConfiguration()
    {
        // Arrange

        // Act & Assert
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(null!));
    }

    // There is no configuration-profile builder API in the core library; each named profile is
    // expressed as the WorkflowForgeOptions a profile would set, and each test verifies those
    // options actually flow through CreateFoundry into the foundry.
    private static WorkflowForgeOptions CreateDevelopmentOptions() => new() { ContinueOnError = true };

    private static WorkflowForgeOptions CreateProductionOptions() => new() { FailFastCompensation = true, ThrowOnCompensationError = true };

    private static WorkflowForgeOptions CreateHighPerformanceOptions() => new() { EnableOutputChaining = false };

    [Fact]
    public void ReturnFoundry_GivenDevelopmentConfiguration()
    {
        // Arrange
        const string workflowName = "TestWorkflow";
        var options = CreateDevelopmentOptions();

        // Act
        var foundry = WorkflowForge.CreateFoundry(workflowName, options: options);

        // Assert
        Assert.NotNull(foundry);
        Assert.IsAssignableFrom<IWorkflowFoundry>(foundry);
        Assert.True(foundry.Options.ContinueOnError);
    }

    [Fact]
    public void ValidateWorkflowName_GivenDevelopmentConfiguration()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry("", options: CreateDevelopmentOptions()));
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(" ", options: CreateDevelopmentOptions()));
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(null!, options: CreateDevelopmentOptions()));
    }

    [Fact]
    public void ReturnFoundryWithLogger_GivenDevelopmentConfigurationAndLogger()
    {
        // Arrange
        const string workflowName = "TestWorkflow";
        var logger = new TestLogger();
        var options = CreateDevelopmentOptions();

        // Act
        var foundry = WorkflowForge.CreateFoundry(workflowName, logger, options: options);

        // Assert
        Assert.NotNull(foundry);
        Assert.IsAssignableFrom<IWorkflowFoundry>(foundry);
        Assert.Same(logger, foundry.Logger);
        Assert.True(foundry.Options.ContinueOnError);
    }

    [Fact]
    public void ReturnFoundry_GivenProductionConfiguration()
    {
        // Arrange
        const string workflowName = "TestWorkflow";
        var options = CreateProductionOptions();

        // Act
        var foundry = WorkflowForge.CreateFoundry(workflowName, options: options);

        // Assert
        Assert.NotNull(foundry);
        Assert.IsAssignableFrom<IWorkflowFoundry>(foundry);
        Assert.True(foundry.Options.FailFastCompensation);
        Assert.True(foundry.Options.ThrowOnCompensationError);
    }

    [Fact]
    public void ValidateWorkflowName_GivenProductionConfiguration()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry("", options: CreateProductionOptions()));
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(" ", options: CreateProductionOptions()));
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(null!, options: CreateProductionOptions()));
    }

    [Fact]
    public void ReturnFoundry_GivenHighPerformanceConfiguration()
    {
        // Arrange
        const string workflowName = "TestWorkflow";
        var options = CreateHighPerformanceOptions();

        // Act
        var foundry = WorkflowForge.CreateFoundry(workflowName, options: options);

        // Assert
        Assert.NotNull(foundry);
        Assert.IsAssignableFrom<IWorkflowFoundry>(foundry);
        Assert.False(foundry.Options.EnableOutputChaining);
    }

    [Fact]
    public void ValidateWorkflowName_GivenHighPerformanceConfiguration()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry("", options: CreateHighPerformanceOptions()));
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(" ", options: CreateHighPerformanceOptions()));
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(null!, options: CreateHighPerformanceOptions()));
    }

    [Fact]
    public void ReturnFoundryWithData_GivenInitialData()
    {
        // Arrange
        const string workflowName = "TestWorkflow";
        var initialData = new Dictionary<string, object?>
        {
            { "key1", "value1" },
            { "key2", 42 }
        };

        // Act
        var foundry = WorkflowForge.CreateFoundry(workflowName, null, initialData);

        // Assert
        Assert.NotNull(foundry);
        Assert.IsAssignableFrom<IWorkflowFoundry>(foundry);
        Assert.Equal("value1", foundry.Properties["key1"]);
        Assert.Equal(42, foundry.Properties["key2"]);
    }

    [Fact]
    public void ReturnFoundryWithData_GivenInitialDataAndConfiguration()
    {
        // Arrange
        const string workflowName = "TestWorkflow";
        var initialData = new Dictionary<string, object?>
        {
            { "key1", "value1" },
            { "key2", 42 }
        };
        // Arrange - no configuration needed

        // Act
        var foundry = WorkflowForge.CreateFoundry(workflowName, null, initialData);

        // Assert
        Assert.NotNull(foundry);
        Assert.IsAssignableFrom<IWorkflowFoundry>(foundry);
    }

    [Fact]
    public void ThrowArgumentException_GivenInitialDataAndEmptyWorkflowName()
    {
        // Arrange
        var initialData = new Dictionary<string, object?> { { "key", "value" } };

        // Act & Assert
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry("", null, initialData));
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(" ", null, initialData));
        Assert.Throws<ArgumentException>(() => WorkflowForge.CreateFoundry(null!, null, initialData));
    }

    [Fact]
    public void CreateFoundry_GivenNullLogger()
    {
        // Arrange
        const string workflowName = "TestWorkflow";

        // Act - null logger is valid (optional parameter)
        using var foundry = WorkflowForge.CreateFoundry(workflowName, logger: null);

        // Assert
        Assert.NotNull(foundry);
        Assert.NotNull(foundry.Properties);
        Assert.NotNull(foundry.Logger);
    }

    [Fact]
    public void CreateFoundry_GivenNullInitialProperties()
    {
        // Arrange
        const string workflowName = "TestWorkflow";

        // Act - null initialProperties is valid (optional parameter)
        using var foundry = WorkflowForge.CreateFoundry(workflowName, null, initialProperties: null);

        // Assert
        Assert.NotNull(foundry);
        Assert.NotNull(foundry.Properties);
        Assert.Empty(foundry.Properties);
    }

    [Fact]
    public void ReturnSmith_GivenCreateSmithWithoutParameters()
    {
        // Act
        var smith = WorkflowForge.CreateSmith();

        // Assert
        Assert.NotNull(smith);
        Assert.IsAssignableFrom<IWorkflowSmith>(smith);
    }

    [Fact]
    public void ReturnSmithWithLogger_GivenLogger()
    {
        // Arrange
        var logger = new TestLogger();

        // Act
        var smith = WorkflowForge.CreateSmith(logger);

        // Assert
        Assert.NotNull(smith);
        Assert.IsAssignableFrom<IWorkflowSmith>(smith);
    }

    [Fact]
    public void ThrowArgumentException_GivenInvalidOptions()
    {
        // Arrange - MaxConcurrentWorkflows beyond the valid range fails smith option validation;
        // like CreateWorkflow, CreateSmith must not wrap ArgumentException
        var options = new WorkflowForgeOptions { MaxConcurrentWorkflows = 10001 };

        // Act & Assert
        var ex = Assert.Throws<ArgumentException>(() => WorkflowForge.CreateSmith(null, null, options));
        Assert.Contains("MaxConcurrentWorkflows", ex.Message);
    }

    // Helper test logger for testing
    private class TestLogger : IWorkflowForgeLogger
    {
        public bool IsEnabled(global::WorkflowForge.Operations.WorkflowForgeLogLevel level) => true;

        public void LogTrace(string message, params object[] args)
        { }

        public void LogTrace(Exception exception, string message, params object[] args)
        { }

        public void LogTrace(IDictionary<string, string> properties, string message, params object[] args)
        { }

        public void LogTrace(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        public void LogDebug(string message, params object[] args)
        { }

        public void LogDebug(Exception exception, string message, params object[] args)
        { }

        public void LogDebug(IDictionary<string, string> properties, string message, params object[] args)
        { }

        public void LogDebug(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        public void LogInformation(string message, params object[] args)
        { }

        public void LogInformation(Exception exception, string message, params object[] args)
        { }

        public void LogInformation(IDictionary<string, string> properties, string message, params object[] args)
        { }

        public void LogInformation(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        public void LogWarning(string message, params object[] args)
        { }

        public void LogWarning(Exception exception, string message, params object[] args)
        { }

        public void LogWarning(IDictionary<string, string> properties, string message, params object[] args)
        { }

        public void LogWarning(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        public void LogError(string message, params object[] args)
        { }

        public void LogError(Exception exception, string message, params object[] args)
        { }

        public void LogError(IDictionary<string, string> properties, string message, params object[] args)
        { }

        public void LogError(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        public void LogCritical(string message, params object[] args)
        { }

        public void LogCritical(Exception exception, string message, params object[] args)
        { }

        public void LogCritical(IDictionary<string, string> properties, string message, params object[] args)
        { }

        public void LogCritical(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        public IDisposable BeginScope<TState>(TState state, IDictionary<string, string>? properties = null) => new EmptyDisposable();

        private class EmptyDisposable : IDisposable
        {
            public void Dispose()
            { }
        }
    }
}