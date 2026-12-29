using System;
using System.Collections.Generic;
using WorkflowForge.Abstractions;
using WorkflowForge.Operations;

namespace WorkflowForge.Extensions.Persistence.Tests.TestSupport;

/// <summary>Minimal logger double that records warning messages for persistence tests.</summary>
internal sealed class CapturingLogger : IWorkflowForgeLogger
{
    public List<(string Message, Exception? Exception)> Warnings { get; } = new();

    public bool IsEnabled(WorkflowForgeLogLevel level) => true;

    public void LogWarning(Exception exception, string message, params object[] args)
        => Warnings.Add((message, exception));

    public void LogWarning(string message, params object[] args) => Warnings.Add((message, null));

    public void LogWarning(IDictionary<string, string> properties, string message, params object[] args)
        => Warnings.Add((message, null));

    public void LogWarning(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        => Warnings.Add((message, exception));

    public IDisposable BeginScope<TState>(TState state, IDictionary<string, string>? properties = null) => NoOpScope.Instance;

    public void LogTrace(string message, params object[] args) { }

    public void LogTrace(Exception exception, string message, params object[] args) { }

    public void LogTrace(IDictionary<string, string> properties, string message, params object[] args) { }

    public void LogTrace(IDictionary<string, string> properties, Exception exception, string message, params object[] args) { }

    public void LogDebug(string message, params object[] args) { }

    public void LogDebug(Exception exception, string message, params object[] args) { }

    public void LogDebug(IDictionary<string, string> properties, string message, params object[] args) { }

    public void LogDebug(IDictionary<string, string> properties, Exception exception, string message, params object[] args) { }

    public void LogInformation(string message, params object[] args) { }

    public void LogInformation(Exception exception, string message, params object[] args) { }

    public void LogInformation(IDictionary<string, string> properties, string message, params object[] args) { }

    public void LogInformation(IDictionary<string, string> properties, Exception exception, string message, params object[] args) { }

    public void LogError(string message, params object[] args) { }

    public void LogError(Exception exception, string message, params object[] args) { }

    public void LogError(IDictionary<string, string> properties, string message, params object[] args) { }

    public void LogError(IDictionary<string, string> properties, Exception exception, string message, params object[] args) { }

    public void LogCritical(string message, params object[] args) { }

    public void LogCritical(Exception exception, string message, params object[] args) { }

    public void LogCritical(IDictionary<string, string> properties, string message, params object[] args) { }

    public void LogCritical(IDictionary<string, string> properties, Exception exception, string message, params object[] args) { }

    private sealed class NoOpScope : IDisposable
    {
        public static readonly NoOpScope Instance = new();

        public void Dispose()
        {
        }
    }
}