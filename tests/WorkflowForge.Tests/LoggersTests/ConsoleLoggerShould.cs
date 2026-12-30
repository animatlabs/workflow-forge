using System;
using System.Collections.Generic;
using System.IO;
using WorkflowForge.Abstractions;
using WorkflowForge.Loggers;

namespace WorkflowForge.Tests.LoggersTests;

/// <summary>
/// Comprehensive tests for ConsoleLogger covering FormatMessage (via log methods),
/// ConvertTemplateToPositional (via structured templates), all log levels, and edge cases.
/// </summary>
[Collection(ConsoleOutputCollection.Name)]
public class ConsoleLoggerShould
{
    #region Constructor

    [Fact]
    public void SetPrefix_GivenPrefix()
    {
        var logger = new ConsoleLogger("TestPrefix");
        // Prefix is used in WriteToConsole - verify by logging and capturing output
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation("Message");
            var output = sw.ToString();
            Assert.Contains("TestPrefix", output);
            Assert.Contains("Message", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void ThrowArgumentNullException_GivenNullPrefix()
    {
        Assert.Throws<ArgumentNullException>(() => new ConsoleLogger(null!));
    }

    [Fact]
    public void UseProvidedProvider_GivenCustomTimeProvider()
    {
        var fixedTime = new DateTimeOffset(2025, 3, 1, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new Mock<ISystemTimeProvider>();
        timeProvider.Setup(t => t.Now).Returns(fixedTime);
        timeProvider.Setup(t => t.UtcNow).Returns(fixedTime);
        timeProvider.Setup(t => t.Today).Returns(fixedTime.Date);

        var logger = new ConsoleLogger("Test", timeProvider.Object);

        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation("Test");
            var output = sw.ToString();
            Assert.Contains("2025-03-01", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void UseDefaultProvider_GivenNullTimeProvider()
    {
        var logger = new ConsoleLogger("Test", null);
        Assert.NotNull(logger);
        var ex = Record.Exception(() => logger.LogInformation("test"));
        Assert.Null(ex);
    }

    #endregion Constructor

    #region FormatMessage / ConvertTemplateToPositional (via Log methods)

    [Fact]
    public void ReturnMessageAsIs_GivenNoArgs()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation("Simple message");
            var output = sw.ToString();
            Assert.Contains("Simple message", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void FormatCorrectly_GivenPositionalArgs()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation("Value: {0}", 42);
            var output = sw.ToString();
            Assert.Contains("Value: 42", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void ConvertToPositional_GivenStructuredTemplate()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation("User {UserName} did {Action}", "Alice", "login");
            var output = sw.ToString();
            Assert.Contains("Alice", output);
            Assert.Contains("login", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void ReturnOriginalMessage_GivenFormatException()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            // A positional placeholder with no matching argument makes string.Format throw
            // FormatException; the logger must fall back to the original message.
            logger.LogInformation("Value: {0} and {1}", 42);
            var output = sw.ToString();
            Assert.Contains("Value: {0} and {1}", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }


    [Fact]
    public void ConvertOnlyNamedPlaceholders_GivenMixedPositionalAndNamedTemplate()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation("Retry {0} for {OperationName}", "first", "OperationA");
            var output = sw.ToString();
            Assert.Contains("Retry first for OperationA", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void PreserveEscapedBraces_GivenStructuredTemplate()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation("Literal {{braces}} for {Name}", "Alice");
            var output = sw.ToString();
            Assert.Contains("Literal {braces} for Alice", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    #endregion FormatMessage / ConvertTemplateToPositional (via Log methods)

    #region Log Levels - Trace

    [Fact]
    public void WriteToConsole_GivenLogTraceMessage()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogTrace("Trace message");
            var output = sw.ToString();
            Assert.Contains("TRACE", output);
            Assert.Contains("Trace message", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeException_GivenLogTraceWithException()
    {
        var logger = new ConsoleLogger("Test");
        var ex = new InvalidOperationException("Test error");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogTrace(ex, "Trace with exception");
            var output = sw.ToString();
            Assert.Contains("Exception", output);
            Assert.Contains("Test error", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeProperties_GivenLogTraceWithProperties()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["Key"] = "Value" };
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogTrace(props, "Trace with props");
            var output = sw.ToString();
            Assert.Contains("Properties", output);
            Assert.Contains("Key=Value", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    #endregion Log Levels - Trace

    #region Log Levels - Debug

    [Fact]
    public void WriteToConsole_GivenLogDebugMessage()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogDebug("Debug message");
            var output = sw.ToString();
            Assert.Contains("DEBUG", output);
            Assert.Contains("Debug message", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeException_GivenLogDebugWithException()
    {
        var logger = new ConsoleLogger("Test");
        var ex = new ArgumentException("Arg error");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogDebug(ex, "Debug with ex");
            var output = sw.ToString();
            Assert.Contains("Exception", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    #endregion Log Levels - Debug

    #region Log Levels - Information

    [Fact]
    public void WriteToConsole_GivenLogInformationMessage()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation("Info message");
            var output = sw.ToString();
            Assert.Contains("INFO", output);
            Assert.Contains("Info message", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeProperties_GivenLogInformationWithProperties()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["A"] = "1", ["B"] = "2" };
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation(props, "Info");
            var output = sw.ToString();
            Assert.Contains("A=1", output);
            Assert.Contains("B=2", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    #endregion Log Levels - Information

    #region Log Levels - Warning

    [Fact]
    public void WriteToConsole_GivenLogWarningMessage()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogWarning("Warning message");
            var output = sw.ToString();
            Assert.Contains("WARN", output);
            Assert.Contains("Warning message", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeException_GivenLogWarningWithException()
    {
        var logger = new ConsoleLogger("Test");
        var ex = new Exception("Warn ex");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogWarning(ex, "Warn");
            var output = sw.ToString();
            Assert.Contains("Exception", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    #endregion Log Levels - Warning

    #region Log Levels - Error

    [Fact]
    public void WriteToConsole_GivenLogErrorMessage()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogError("Error message");
            var output = sw.ToString();
            Assert.Contains("ERROR", output);
            Assert.Contains("Error message", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeBoth_GivenLogErrorWithPropertiesAndException()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["ErrCode"] = "500" };
        var ex = new InvalidOperationException("Server error");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogError(props, ex, "Error occurred");
            var output = sw.ToString();
            Assert.Contains("ErrCode=500", output);
            Assert.Contains("Exception", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    #endregion Log Levels - Error

    #region Log Levels - Critical

    [Fact]
    public void WriteToConsole_GivenCriticalMessage()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogCritical("Critical message");
            var output = sw.ToString();
            Assert.Contains("CRITICAL", output);
            Assert.Contains("Critical message", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeException_GivenCriticalLogWithException()
    {
        var logger = new ConsoleLogger("Test");
        var ex = new OutOfMemoryException("OOM");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogCritical(ex, "Critical");
            var output = sw.ToString();
            Assert.Contains("Exception", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeProperties_GivenCriticalLogWithProperties()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["Severity"] = "Critical" };
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogCritical(props, "Critical event");
            var output = sw.ToString();
            Assert.Contains("Severity=Critical", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    #endregion Log Levels - Critical

    #region BeginScope

    [Fact]
    public void BeginScope_ReturnsEmptyDisposable()
    {
        var logger = new ConsoleLogger("Test");
        using var scope = logger.BeginScope("state");
        var ex = Record.Exception(() => scope.Dispose());
        Assert.Null(ex);
    }

    [Fact]
    public void ReturnEmptyDisposable_GivenBeginScopeWithProperties()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["Scope"] = "Test" };
        using var scope = logger.BeginScope("state", props);
        var ex = Record.Exception(() => scope.Dispose());
        Assert.Null(ex);
    }

    #endregion BeginScope

    #region Edge Cases - Empty/Null Properties

    [Fact]
    public void LogMessageWithoutPropertiesSection_GivenTraceWithEmptyProperties()
    {
        var logger = new ConsoleLogger("Test");
        var emptyProps = new Dictionary<string, string>();
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogTrace(emptyProps, "Message");
            var output = sw.ToString();
            Assert.Contains("Message", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void LogMessageOnly_GivenInformationWithEmptyProperties()
    {
        var logger = new ConsoleLogger("Test");
        var emptyProps = new Dictionary<string, string>();
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation(emptyProps, "Message");
            var output = sw.ToString();
            Assert.Contains("Message", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    #endregion Edge Cases - Empty/Null Properties

    #region Properties And Exception Overloads

    [Fact]
    public void IncludeBoth_GivenLogTraceWithPropertiesAndException()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["traceKey"] = "traceVal" };
        var ex = new InvalidOperationException("trace-err");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogTrace(props, ex, "Trace both");
            var output = sw.ToString();
            Assert.Contains("traceKey=traceVal", output);
            Assert.Contains("trace-err", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeProperties_GivenLogDebugWithProperties()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["dk"] = "dv" };
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogDebug(props, "Debug props");
            var output = sw.ToString();
            Assert.Contains("dk=dv", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeBoth_GivenLogDebugWithPropertiesAndException()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["dk"] = "dv" };
        var ex = new Exception("debug-err");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogDebug(props, ex, "Debug both");
            var output = sw.ToString();
            Assert.Contains("dk=dv", output);
            Assert.Contains("debug-err", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeException_GivenLogInformationWithException()
    {
        var logger = new ConsoleLogger("Test");
        var ex = new Exception("info-err");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation(ex, "Info with ex");
            var output = sw.ToString();
            Assert.Contains("info-err", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeBoth_GivenLogInformationWithPropertiesAndException()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["ik"] = "iv" };
        var ex = new Exception("info-err");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation(props, ex, "Info both");
            var output = sw.ToString();
            Assert.Contains("ik=iv", output);
            Assert.Contains("info-err", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeProperties_GivenLogWarningWithProperties()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["wk"] = "wv" };
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogWarning(props, "Warn props");
            var output = sw.ToString();
            Assert.Contains("wk=wv", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeBoth_GivenLogWarningWithPropertiesAndException()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["wk"] = "wv" };
        var ex = new Exception("warn-err");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogWarning(props, ex, "Warn both");
            var output = sw.ToString();
            Assert.Contains("wk=wv", output);
            Assert.Contains("warn-err", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeProperties_GivenLogErrorWithProperties()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["ek"] = "ev" };
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogError(props, "Error props");
            var output = sw.ToString();
            Assert.Contains("ek=ev", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeException_GivenLogErrorWithException()
    {
        var logger = new ConsoleLogger("Test");
        var ex = new Exception("err-ex");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogError(ex, "Error ex");
            var output = sw.ToString();
            Assert.Contains("err-ex", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void IncludeBoth_GivenLogCriticalWithPropertiesAndException()
    {
        var logger = new ConsoleLogger("Test");
        var props = new Dictionary<string, string> { ["ck"] = "cv" };
        var ex = new Exception("crit-err");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogCritical(props, ex, "Critical both");
            var output = sw.ToString();
            Assert.Contains("ck=cv", output);
            Assert.Contains("crit-err", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    #endregion Properties And Exception Overloads

    #region FormatMessage Edge Cases

    [Fact]
    public void HandleNullArgs_GivenLogWithNullArgs()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation("No args message");
            var output = sw.ToString();
            Assert.Contains("No args message", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void ConvertMixedTemplate_GivenStructuredAndPositionalPlaceholders()
    {
        var logger = new ConsoleLogger("Test");
        using var sw = new StringWriter();
        var originalOut = Console.Out;
        try
        {
            Console.SetOut(sw);
            logger.LogInformation("{Name} has {Count} items", "Alice", 5);
            var output = sw.ToString();
            Assert.Contains("Alice", output);
            Assert.Contains("5", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    #endregion FormatMessage Edge Cases
}
