using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using WorkflowForge.Abstractions;
using WorkflowForge.Operations;

namespace WorkflowForge.Loggers
{
    /// <summary>
    /// A simple console logger implementation for WorkflowForge core.
    /// For full structured logging with scope support, use WorkflowForge.Extensions.Logging.Serilog.
    /// </summary>
    public sealed class ConsoleLogger : IWorkflowForgeLogger
    {
        private const string LevelTrace = "TRACE";
        private const string LevelDebug = "DEBUG";
        private const string LevelInfo = "INFO";
        private const string LevelWarn = "WARN";
        private const string LevelError = "ERROR";
        private const string LevelCritical = "CRITICAL";

        private readonly string _prefix;
        private readonly ISystemTimeProvider _timeProvider;

        /// <summary>
        /// Initializes a new instance of the <see cref="ConsoleLogger"/> class.
        /// </summary>
        /// <param name="prefix">Optional prefix for log messages.</param>
        /// <param name="timeProvider">The time provider to use for timestamps.</param>
        public ConsoleLogger(string prefix = "WorkflowForge", ISystemTimeProvider? timeProvider = null)
        {
            _prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
            _timeProvider = timeProvider ?? SystemTimeProvider.Instance;
        }

        /// <inheritdoc />
        public bool IsEnabled(WorkflowForgeLogLevel level) => true;

        /// <inheritdoc />
        public void LogTrace(string message, params object[] args)
        {
            WriteToConsole(LevelTrace, FormatMessage(message, args), ConsoleColor.DarkGray);
        }

        /// <inheritdoc />
        public void LogTrace(Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelTrace, $"{FormatMessage(message, args)} | Exception: {exception}", ConsoleColor.DarkGray);
        }

        /// <inheritdoc />
        public void LogTrace(IDictionary<string, string> properties, string message, params object[] args)
        {
            WriteToConsole(LevelTrace, FormatMessageWithProperties(message, properties, args), ConsoleColor.DarkGray);
        }

        /// <inheritdoc />
        public void LogTrace(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelTrace, $"{FormatMessageWithProperties(message, properties, args)} | Exception: {exception}", ConsoleColor.DarkGray);
        }

        /// <inheritdoc />
        public void LogDebug(string message, params object[] args)
        {
            WriteToConsole(LevelDebug, FormatMessage(message, args), ConsoleColor.Gray);
        }

        /// <inheritdoc />
        public void LogDebug(Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelDebug, $"{FormatMessage(message, args)} | Exception: {exception}", ConsoleColor.Gray);
        }

        /// <inheritdoc />
        public void LogDebug(IDictionary<string, string> properties, string message, params object[] args)
        {
            WriteToConsole(LevelDebug, FormatMessageWithProperties(message, properties, args), ConsoleColor.Gray);
        }

        /// <inheritdoc />
        public void LogDebug(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelDebug, $"{FormatMessageWithProperties(message, properties, args)} | Exception: {exception}", ConsoleColor.Gray);
        }

        /// <inheritdoc />
        public void LogInformation(string message, params object[] args)
        {
            WriteToConsole(LevelInfo, FormatMessage(message, args), ConsoleColor.White);
        }

        /// <inheritdoc />
        public void LogInformation(Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelInfo, $"{FormatMessage(message, args)} | Exception: {exception}", ConsoleColor.White);
        }

        /// <inheritdoc />
        public void LogInformation(IDictionary<string, string> properties, string message, params object[] args)
        {
            WriteToConsole(LevelInfo, FormatMessageWithProperties(message, properties, args), ConsoleColor.White);
        }

        /// <inheritdoc />
        public void LogInformation(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelInfo, $"{FormatMessageWithProperties(message, properties, args)} | Exception: {exception}", ConsoleColor.White);
        }

        /// <inheritdoc />
        public void LogWarning(string message, params object[] args)
        {
            WriteToConsole(LevelWarn, FormatMessage(message, args), ConsoleColor.Yellow);
        }

        /// <inheritdoc />
        public void LogWarning(Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelWarn, $"{FormatMessage(message, args)} | Exception: {exception}", ConsoleColor.Yellow);
        }

        /// <inheritdoc />
        public void LogWarning(IDictionary<string, string> properties, string message, params object[] args)
        {
            WriteToConsole(LevelWarn, FormatMessageWithProperties(message, properties, args), ConsoleColor.Yellow);
        }

        /// <inheritdoc />
        public void LogWarning(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelWarn, $"{FormatMessageWithProperties(message, properties, args)} | Exception: {exception}", ConsoleColor.Yellow);
        }

        /// <inheritdoc />
        public void LogError(string message, params object[] args)
        {
            WriteToConsole(LevelError, FormatMessage(message, args), ConsoleColor.Red);
        }

        /// <inheritdoc />
        public void LogError(Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelError, $"{FormatMessage(message, args)} | Exception: {exception}", ConsoleColor.Red);
        }

        /// <inheritdoc />
        public void LogError(IDictionary<string, string> properties, string message, params object[] args)
        {
            WriteToConsole(LevelError, FormatMessageWithProperties(message, properties, args), ConsoleColor.Red);
        }

        /// <inheritdoc />
        public void LogError(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelError, $"{FormatMessageWithProperties(message, properties, args)} | Exception: {exception}", ConsoleColor.Red);
        }

        /// <inheritdoc />
        public void LogCritical(string message, params object[] args)
        {
            WriteToConsole(LevelCritical, FormatMessage(message, args), ConsoleColor.Magenta);
        }

        /// <inheritdoc />
        public void LogCritical(Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelCritical, $"{FormatMessage(message, args)} | Exception: {exception}", ConsoleColor.Magenta);
        }

        /// <inheritdoc />
        public void LogCritical(IDictionary<string, string> properties, string message, params object[] args)
        {
            WriteToConsole(LevelCritical, FormatMessageWithProperties(message, properties, args), ConsoleColor.Magenta);
        }

        /// <inheritdoc />
        public void LogCritical(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        {
            WriteToConsole(LevelCritical, $"{FormatMessageWithProperties(message, properties, args)} | Exception: {exception}", ConsoleColor.Magenta);
        }

        /// <inheritdoc />
        public IDisposable BeginScope<TState>(TState state, IDictionary<string, string>? properties = null)
        {
            // ConsoleLogger doesn't support real scope management.
            // For full scope support, use Serilog extension.
            return EmptyDisposable.Instance;
        }

        private static string FormatMessage(string message, params object[] args)
        {
            if (args == null || args.Length == 0)
                return message;

            try
            {
                var positionalMessage = ConvertTemplateToPositional(message);
                return string.Format(positionalMessage, args);
            }
            catch (FormatException)
            {
                return message;
            }
        }

        /// <summary>
        /// Converts structured logging templates (e.g., "{OperationName}") to positional
        /// format strings (e.g., "{0}") so that <see cref="string.Format(string, object[])"/>
        /// can process them. Already-positional placeholders like "{0}" are preserved.
        /// </summary>
        private static string ConvertTemplateToPositional(string template)
        {
            int index = 0;
            int pos = 0;
            var sb = new StringBuilder(template.Length);

            while (pos < template.Length)
            {
                var ch = template[pos];

                if (ch == '{' && pos + 1 < template.Length && template[pos + 1] == '{')
                {
                    // Escaped literal brace: string.Format renders "{{". as one "{".
                    sb.Append("{{");
                    pos += 2;
                    continue;
                }

                if (ch == '}' && pos + 1 < template.Length && template[pos + 1] == '}')
                {
                    sb.Append("}}");
                    pos += 2;
                    continue;
                }

                if (ch == '{')
                {
                    int end = template.IndexOf('}', pos + 1);
                    if (end > pos)
                    {
                        var token = template.Substring(pos + 1, end - pos - 1);
                        if (int.TryParse(token, out var positionalIndex))
                        {
                            sb.Append('{').Append(token).Append('}');
                            if (positionalIndex >= index)
                            {
                                index = positionalIndex + 1;
                            }
                        }
                        else
                        {
                            sb.Append('{').Append(index++).Append('}');
                        }
                        pos = end + 1;
                        continue;
                    }
                }

                sb.Append(ch);
                pos++;
            }

            return sb.ToString();
        }

        private static string FormatMessageWithProperties(string message, IDictionary<string, string>? properties, params object[] args)
        {
            var formattedMessage = FormatMessage(message, args);

            if (properties != null && properties.Count > 0)
            {
                var propertiesString = string.Join(", ", properties.Select(kvp => $"{kvp.Key}={kvp.Value}"));
                return $"{formattedMessage} | Properties: {propertiesString}";
            }

            return formattedMessage;
        }

        private void WriteToConsole(string level, string message, ConsoleColor color)
        {
            var timestamp = _timeProvider.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            var originalColor = Console.ForegroundColor;

            try
            {
                Console.ForegroundColor = color;
                Console.WriteLine($"[{timestamp}] [{_prefix}] [{level}] {message}");
            }
            finally
            {
                Console.ForegroundColor = originalColor;
            }
        }

        /// <summary>
        /// Empty disposable for scope operations that don't require cleanup.
        /// </summary>
        private sealed class EmptyDisposable : IDisposable
        {
            public static readonly EmptyDisposable Instance = new();

            private EmptyDisposable()
            { }

            public void Dispose()
            { }
        }
    }
}