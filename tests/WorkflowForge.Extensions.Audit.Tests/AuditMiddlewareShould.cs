using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Operations;
using WorkflowForge.Extensions.Audit.Options;
using WF = WorkflowForge;

namespace WorkflowForge.Extensions.Audit.Tests
{
    public class AuditMiddlewareShould : IDisposable
    {
        private readonly IWorkflowFoundry _foundry;
        private readonly InMemoryAuditProvider _auditProvider;
        private readonly TestOperation _operation;
        private readonly ISystemTimeProvider _timeProvider;

        public AuditMiddlewareShould()
        {
            _timeProvider = SystemTimeProvider.Instance;
            _foundry = WF.WorkflowForge.CreateFoundry("AuditTest");
            _foundry.Properties["Workflow.Name"] = "TestWorkflow";
            _auditProvider = new InMemoryAuditProvider();
            _operation = new TestOperation();
        }

        public void Dispose()
        {
            (_foundry as IDisposable)?.Dispose();
        }

        [Fact]
        public async Task CreateStartedAndCompletedEntries_GivenExecuteAsyncSuccessfulOperation()
        {
            var options = new AuditMiddlewareOptions { DetailLevel = AuditDetailLevel.Standard };
            var middleware = new AuditMiddleware(_auditProvider, options, _timeProvider, "test-user");

            var nextCalled = false;
            Task<object?> Next(CancellationToken _)
            { nextCalled = true; return Task.FromResult<object?>("result"); }

            var result = await middleware.ExecuteAsync(_operation, _foundry, null, Next, CancellationToken.None);

            Assert.True(nextCalled);
            Assert.Equal("result", result);
            Assert.Equal(2, _auditProvider.Entries.Count);

            var startedEntry = _auditProvider.Entries.First(e => e.EventType == AuditEventType.OperationStarted);
            Assert.Equal(_operation.Name, startedEntry.OperationName);
            Assert.Equal("TestWorkflow", startedEntry.WorkflowName);
            Assert.Equal("Started", startedEntry.Status);
            Assert.Equal("test-user", startedEntry.InitiatedBy);

            var completedEntry = _auditProvider.Entries.First(e => e.EventType == AuditEventType.OperationCompleted);
            Assert.Equal(_operation.Name, completedEntry.OperationName);
            Assert.Equal("Completed", completedEntry.Status);
            Assert.NotNull(completedEntry.DurationMs);
            Assert.True(completedEntry.DurationMs >= 0);
        }

        [Fact]
        public async Task CreateFailedEntry_GivenExecuteAsyncFailedOperation()
        {
            var options = new AuditMiddlewareOptions { DetailLevel = AuditDetailLevel.Standard };
            var middleware = new AuditMiddleware(_auditProvider, options, _timeProvider, "test-user");

            Task<object?> Next(CancellationToken _) => throw new InvalidOperationException("Test error");

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                middleware.ExecuteAsync(_operation, _foundry, null, Next, CancellationToken.None));

            Assert.Equal(2, _auditProvider.Entries.Count);

            var failedEntry = _auditProvider.Entries.First(e => e.EventType == AuditEventType.OperationFailed);
            Assert.Equal(_operation.Name, failedEntry.OperationName);
            Assert.Equal("Failed", failedEntry.Status);
            Assert.Equal("Test error", failedEntry.ErrorMessage);
            Assert.NotNull(failedEntry.DurationMs);
        }

        [Fact]
        public async Task IncludeFoundryProperties_GivenExecuteAsyncWithMetadata()
        {
            _foundry.Properties["CustomProperty"] = "CustomValue";
            var options = new AuditMiddlewareOptions { DetailLevel = AuditDetailLevel.Verbose };
            var middleware = new AuditMiddleware(_auditProvider, options, _timeProvider, "test-user");

            Task<object?> Next(CancellationToken _) => Task.FromResult<object?>(null);

            await middleware.ExecuteAsync(_operation, _foundry, null, Next, CancellationToken.None);

            var completedEntry = _auditProvider.Entries.First(e => e.EventType == AuditEventType.OperationCompleted);
            Assert.NotEmpty(completedEntry.Metadata);
            Assert.True(completedEntry.Metadata.ContainsKey("CustomProperty"));
            Assert.Equal("CustomValue", completedEntry.Metadata["CustomProperty"]);
        }

        [Fact]
        public async Task HaveEmptyMetadata_GivenExecuteAsyncWithoutMetadata()
        {
            _foundry.Properties["CustomProperty"] = "CustomValue";
            var options = new AuditMiddlewareOptions
            {
                DetailLevel = AuditDetailLevel.Standard,
                IncludeTimestamps = false,
                IncludeUserContext = false
            };
            var middleware = new AuditMiddleware(_auditProvider, options, _timeProvider, "test-user");

            Task<object?> Next(CancellationToken _) => Task.FromResult<object?>(null);

            await middleware.ExecuteAsync(_operation, _foundry, null, Next, CancellationToken.None);

            var completedEntry = _auditProvider.Entries.First(e => e.EventType == AuditEventType.OperationCompleted);
            Assert.Empty(completedEntry.Metadata);
        }

        [Fact]
        public void ThrowArgumentNullException_GivenConstructorWithNullAuditProvider()
        {
            var options = new AuditMiddlewareOptions();
            Assert.Throws<ArgumentNullException>(() =>
                new AuditMiddleware(null!, options, _timeProvider));
        }

        [Fact]
        public async Task UseSystemTime_GivenExecuteAsyncWithDefaultTimeProvider()
        {
            var options = new AuditMiddlewareOptions();
            var middleware = new AuditMiddleware(_auditProvider, options);

            Task<object?> Next(CancellationToken _) => Task.FromResult<object?>(null);

            var beforeExecution = DateTimeOffset.UtcNow;
            await middleware.ExecuteAsync(_operation, _foundry, null, Next, CancellationToken.None);
            var afterExecution = DateTimeOffset.UtcNow;

            var entry = _auditProvider.Entries.First();
            Assert.True(entry.Timestamp >= beforeExecution);
            Assert.True(entry.Timestamp <= afterExecution);
        }

        [Fact]
        public async Task ContinueExecution_GivenAuditProviderThrowsDuringWrite()
        {
            var capturingLogger = new CapturingErrorLogger();
            using var foundry = WF.WorkflowForge.CreateFoundry("AuditTest-ThrowingProvider", capturingLogger);
            var options = new AuditMiddlewareOptions { DetailLevel = AuditDetailLevel.Standard };
            var throwingProvider = new ThrowingAuditProvider();
            var middleware = new AuditMiddleware(throwingProvider, options, _timeProvider, "test-user");

            var nextCalled = false;
            Task<object?> Next(CancellationToken _)
            {
                nextCalled = true;
                return Task.FromResult<object?>("ok");
            }

            var result = await middleware.ExecuteAsync(_operation, foundry, null, Next, CancellationToken.None);

            Assert.True(nextCalled);
            Assert.Equal("ok", result);
            Assert.NotEmpty(capturingLogger.Errors);
            Assert.IsType<InvalidOperationException>(capturingLogger.Errors[0]);
        }

        [Fact]
        public async Task WriteStartedAndFailedEntries_GivenOperationThrowsOperationCanceledException()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var options = new AuditMiddlewareOptions { DetailLevel = AuditDetailLevel.Standard };
            var provider = new CancellationTokenHonoringAuditProvider();
            var middleware = new AuditMiddleware(provider, options, _timeProvider, "test-user");

            Task<object?> Next(CancellationToken _) => throw new OperationCanceledException(cts.Token);

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                middleware.ExecuteAsync(_operation, _foundry, null, Next, cts.Token));

            Assert.Equal(2, provider.Entries.Count);
            Assert.Contains(provider.Entries, e => e.EventType == AuditEventType.OperationStarted);
            var failedEntry = provider.Entries.Find(e => e.EventType == AuditEventType.OperationFailed);
            Assert.NotNull(failedEntry);
            Assert.Equal("Failed", failedEntry!.Status);
        }

        [Fact]
        public async Task WriteCompletedEntry_GivenTokenCancelsAfterSuccessfulOperation()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var options = new AuditMiddlewareOptions { DetailLevel = AuditDetailLevel.Standard };
            var provider = new CancellationTokenHonoringAuditProvider();
            var middleware = new AuditMiddleware(provider, options, _timeProvider, "test-user");

            Task<object?> Next(CancellationToken _) => Task.FromResult<object?>("ok");

            var result = await middleware.ExecuteAsync(_operation, _foundry, null, Next, cts.Token);

            Assert.Equal("ok", result);
            Assert.Equal(2, provider.Entries.Count);
            Assert.Contains(provider.Entries, e => e.EventType == AuditEventType.OperationCompleted);
        }

        private class TestOperation : IWorkflowOperation
        {
            public Guid Id { get; } = Guid.NewGuid();
            public string Name => "TestOperation";

            public Task<object?> ForgeAsync(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            {
                return Task.FromResult<object?>(null);
            }

            public Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            {
                return Task.CompletedTask;
            }

            public void Dispose()
            { }
        }


        [Fact]
        public async Task ContinueExecution_GivenPayloadToStringThrows()
        {
            var options = new AuditMiddlewareOptions { DetailLevel = AuditDetailLevel.Complete };
            var capturingLogger = new CapturingErrorLogger();
            using var foundry = WF.WorkflowForge.CreateFoundry("AuditTest-ThrowingPayload", capturingLogger);
            var middleware = new AuditMiddleware(_auditProvider, options, _timeProvider, "test-user");
            var payload = new ThrowingToString();

            Task<object?> Next(CancellationToken _) => Task.FromResult<object?>(payload);

            var result = await middleware.ExecuteAsync(_operation, foundry, payload, Next, CancellationToken.None);

            Assert.Same(payload, result);
            Assert.Equal(2, _auditProvider.Entries.Count);
            Assert.Empty(capturingLogger.Errors);
            Assert.Contains(
                "<ToString failed: InvalidOperationException>",
                _auditProvider.Entries[0].Metadata["InputData"] as string);
        }

        [Fact]
        public async Task FlushAfterEveryWrite_GivenFlushTrackingProvider()
        {
            var provider = new FlushTrackingAuditProvider();
            var options = new AuditMiddlewareOptions { DetailLevel = AuditDetailLevel.Standard };
            var middleware = new AuditMiddleware(provider, options, _timeProvider, "test-user");

            Task<object?> Next(CancellationToken _) => Task.FromResult<object?>("result");
            await middleware.ExecuteAsync(_operation, _foundry, null, Next, CancellationToken.None);

            Assert.Equal(2, provider.WriteCount);
            Assert.Equal(2, provider.FlushCount);
        }

        private sealed class ThrowingToString
        {
            public override string ToString() => throw new InvalidOperationException("formatter failed");
        }

        private sealed class FlushTrackingAuditProvider : IAuditProvider
        {
            public int WriteCount { get; private set; }
            public int FlushCount { get; private set; }

            public Task WriteAuditEntryAsync(AuditEntry entry, CancellationToken cancellationToken = default)
            {
                WriteCount++;
                return Task.CompletedTask;
            }

            public Task FlushAsync(CancellationToken cancellationToken = default)
            {
                FlushCount++;
                return Task.CompletedTask;
            }
        }

        private sealed class ThrowingAuditProvider : IAuditProvider
        {
            public Task WriteAuditEntryAsync(AuditEntry entry, CancellationToken cancellationToken = default)
            {
                throw new InvalidOperationException("audit-write-failed");
            }

            public Task FlushAsync(CancellationToken cancellationToken = default)
            {
                return Task.CompletedTask;
            }
        }

        /// <summary>Provider that honors the token the way a DB/HTTP-backed provider would.</summary>
        private sealed class CancellationTokenHonoringAuditProvider : IAuditProvider
        {
            public List<AuditEntry> Entries { get; } = new();

            public Task WriteAuditEntryAsync(AuditEntry entry, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Entries.Add(entry);
                return Task.CompletedTask;
            }

            public Task FlushAsync(CancellationToken cancellationToken = default)
            {
                return Task.CompletedTask;
            }
        }

        private sealed class CapturingErrorLogger : IWorkflowForgeLogger
        {
            public List<Exception> Errors { get; } = new();

            public bool IsEnabled(WorkflowForgeLogLevel level) => true;

            public void LogError(Exception exception, string message, params object[] args) => Errors.Add(exception);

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

            public void LogWarning(string message, params object[] args) { }

            public void LogWarning(Exception exception, string message, params object[] args) { }

            public void LogWarning(IDictionary<string, string> properties, string message, params object[] args) { }

            public void LogWarning(IDictionary<string, string> properties, Exception exception, string message, params object[] args) { }

            public void LogError(string message, params object[] args) { }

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
    }
}
