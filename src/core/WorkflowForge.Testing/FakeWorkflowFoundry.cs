using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Events;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions;
using WorkflowForge.Middleware;
using WorkflowForge.Options;
using WorkflowForge.Services;

namespace WorkflowForge.Testing
{
    /// <summary>
    /// A fake implementation of <see cref="IWorkflowFoundry"/> for unit testing workflow operations.
    /// Provides tracking for assertions and configurable behavior without full workflow infrastructure.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Use this class to test individual workflow operations in isolation. It implements
    /// the full <see cref="IWorkflowFoundry"/> interface with test-friendly behavior.
    /// </para>
    /// <para>
    /// Example usage:
    /// <code>
    /// var foundry = new FakeWorkflowFoundry();
    /// var operation = new MyCustomOperation();
    /// foundry.AddOperation(operation);
    ///
    /// await foundry.ForgeAsync();
    ///
    /// Assert.Contains(operation, foundry.ExecutedOperations);
    /// Assert.Equal(expectedValue, foundry.Properties["key"]);
    /// </code>
    /// </para>
    /// </remarks>
    public class FakeWorkflowFoundry : IWorkflowFoundry
    {
        private readonly object _sync = new object();
        private readonly List<IWorkflowOperation> _operations = new List<IWorkflowOperation>();
        private readonly List<IWorkflowOperationMiddleware> _middlewares = new List<IWorkflowOperationMiddleware>();
        private readonly List<IWorkflowOperation> _executedOperations = new List<IWorkflowOperation>();
        private readonly FoundryServices _services;
        private readonly OperationMiddlewarePipelineState _middlewarePipelineState = new();
        private int _executionState;
        private volatile bool _disposed;
        private volatile bool _isFrozen;
        private IWorkflowForgeLogger _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="FakeWorkflowFoundry"/> class.
        /// </summary>
        public FakeWorkflowFoundry()
        {
            ExecutionId = Guid.NewGuid();
            Properties = new ConcurrentDictionary<string, object?>();
            _logger = TestNullLogger.Instance;
            _services = new FoundryServices(_logger);
            Options = new WorkflowForgeOptions();
        }

        /// <inheritdoc />
        public Guid ExecutionId { get; set; }

        /// <inheritdoc />
        public ConcurrentDictionary<string, object?> Properties { get; }

        /// <inheritdoc />
        public IFoundryServices Services => _services;

        /// <inheritdoc />
        public IWorkflow? CurrentWorkflow { get; private set; }

        /// <inheritdoc />
        public IWorkflowForgeLogger Logger
        {
            get => _logger;
            set
            {
                _logger = value ?? TestNullLogger.Instance;
                _services.SetLogger(_logger);
            }
        }

        /// <inheritdoc />
        public WorkflowForgeOptions Options { get; set; }

        /// <inheritdoc />
        public IServiceProvider? ServiceProvider { get; set; }

        /// <inheritdoc />
        public bool IsFrozen => _isFrozen;

        /// <summary>
        /// Gets the list of operations that have been added to this foundry.
        /// </summary>
        public IReadOnlyList<IWorkflowOperation> Operations
        {
            get
            {
                lock (_sync) { return _operations.ToArray(); }
            }
        }

        /// <summary>
        /// Gets the list of middleware that have been added to this foundry.
        /// </summary>
        public IReadOnlyList<IWorkflowOperationMiddleware> Middlewares
        {
            get
            {
                lock (_sync) { return _middlewares.ToArray(); }
            }
        }

        /// <summary>
        /// Gets the list of operations that were executed during <see cref="ForgeAsync"/>.
        /// Use this for assertions in tests.
        /// </summary>
        public IReadOnlyList<IWorkflowOperation> ExecutedOperations
        {
            get
            {
                lock (_sync) { return _executedOperations.ToArray(); }
            }
        }

        /// <inheritdoc />
        public event EventHandler<OperationStartedEventArgs>? OperationStarted;

        /// <inheritdoc />
        public event EventHandler<OperationCompletedEventArgs>? OperationCompleted;

        /// <inheritdoc />
        public event EventHandler<OperationFailedEventArgs>? OperationFailed;

        /// <inheritdoc />
        public void SetCurrentWorkflow(IWorkflow? workflow)
        {
            ThrowIfDisposed();
            CurrentWorkflow = workflow;
        }

        /// <inheritdoc />
        public void AddOperation(IWorkflowOperation operation)
        {
            ThrowIfDisposed();
            if (operation == null)
                throw new ArgumentNullException(nameof(operation));
            lock (_sync)
            {
                ThrowIfFrozen();
                _operations.Add(operation);
            }
        }

        /// <inheritdoc />
        public void AddMiddleware(IWorkflowOperationMiddleware middleware)
        {
            ThrowIfDisposed();
            if (middleware == null)
                throw new ArgumentNullException(nameof(middleware));
            lock (_sync)
            {
                ThrowIfFrozen();
                _middlewares.Add(middleware);
            }
        }

        /// <inheritdoc />
        public void AddMiddlewares(IEnumerable<IWorkflowOperationMiddleware> middlewares)
        {
            ThrowIfDisposed();
            if (middlewares == null)
                throw new ArgumentNullException(nameof(middlewares));
            foreach (var middleware in middlewares)
            {
                AddMiddleware(middleware);
            }
        }

        /// <inheritdoc />
        public void ReplaceOperations(IEnumerable<IWorkflowOperation> operations)
        {
            ThrowIfDisposed();
            if (operations == null)
                throw new ArgumentNullException(nameof(operations));
            lock (_sync)
            {
                ThrowIfFrozen();
                _operations.Clear();
                foreach (var operation in operations)
                {
                    _operations.Add(operation);
                }
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// This fake implementation executes all operations sequentially and tracks them
        /// in <see cref="ExecutedOperations"/> for assertions. Middleware registered via
        /// <see cref="AddMiddleware"/> runs around every operation with the same semantics
        /// as the production foundry: the first middleware added is the outermost layer,
        /// and a middleware that does not invoke <c>next</c> short-circuits the operation.
        /// Execution-progress properties (<c>CurrentOperationIndex</c>, <c>LastCompleted*</c>,
        /// <c>LastFailed*</c>) are written and cleared exactly like the production foundry.
        /// </remarks>
        public async Task ForgeAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            if (Interlocked.Exchange(ref _executionState, 1) == 1)
            {
                throw new InvalidOperationException("Foundry is already executing.");
            }

            IWorkflowOperation[] operationsSnapshot;
            IWorkflowOperationMiddleware[] middlewareSnapshot;
            lock (_sync)
            {
                _isFrozen = true;
                // Snapshot once per run, mirroring the production foundry's per-run snapshot.
                operationsSnapshot = _operations.ToArray();
                middlewareSnapshot = _middlewares.ToArray();
            }

            try
            {

                var shouldAggregate = Options.ContinueOnError;
                var errors = shouldAggregate ? new List<Exception>() : null;

                // Progress from an earlier run must not survive into this run.
                ClearProgressProperties();

                object? previousOutput = null;

                for (int i = 0; i < operationsSnapshot.Length; i++)
                {
                    var operation = operationsSnapshot[i];
                    cancellationToken.ThrowIfCancellationRequested();

                    var startTime = DateTime.UtcNow;
                    var operationInput = previousOutput;
                    RaiseOperationStarted(operation, operationInput);
                    Properties[FoundryPropertyKeys.CurrentOperationIndex] = i;

                    try
                    {
                        var result = await ForgeOperationAsync(operation, operationInput, middlewareSnapshot, cancellationToken)
                            .ConfigureAwait(false);
                        previousOutput = ApplyOutputChaining(operationInput, result);
                        lock (_sync)
                        {
                            _executedOperations.Add(operation);
                        }

                        Properties[string.Format(FoundryPropertyKeys.OperationOutputFormat, i, operation.Name)] = result;
                        Properties[FoundryPropertyKeys.LastCompletedIndex] = i;
                        Properties[FoundryPropertyKeys.LastCompletedName] = operation.Name;
                        Properties[FoundryPropertyKeys.LastCompletedId] = operation.Id;
                        var duration = DateTime.UtcNow - startTime;
                        RaiseOperationCompleted(operation, operationInput, result, duration);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException and not WorkflowPausedException)
                    {
                        Properties[FoundryPropertyKeys.LastFailedIndex] = i;
                        Properties[FoundryPropertyKeys.LastFailedName] = operation.Name;
                        Properties[FoundryPropertyKeys.LastFailedId] = operation.Id;
                        var duration = DateTime.UtcNow - startTime;
                        RaiseOperationFailed(operation, operationInput, ex, duration);

                        if (errors != null)
                        {
                            errors.Add(ex);
                            continue;
                        }

                        throw;
                    }
                }

                if (errors != null && errors.Count > 0)
                {
                    throw new AggregateException("One or more operations failed during execution.", errors);
                }
            }
            finally
            {
                lock (_sync)
                {
                    _isFrozen = false;
                }

                Interlocked.Exchange(ref _executionState, 0);
            }
        }

        /// <summary>
        /// Removes the progress keys a previous run of this foundry may have left behind, mirroring
        /// the production foundry's run prologue.
        /// </summary>
        private void ClearProgressProperties()
        {
            Properties.TryRemove(FoundryPropertyKeys.LastCompletedIndex, out _);
            Properties.TryRemove(FoundryPropertyKeys.LastCompletedName, out _);
            Properties.TryRemove(FoundryPropertyKeys.LastCompletedId, out _);
            Properties.TryRemove(FoundryPropertyKeys.LastFailedIndex, out _);
            Properties.TryRemove(FoundryPropertyKeys.LastFailedName, out _);
            Properties.TryRemove(FoundryPropertyKeys.LastFailedId, out _);
            Properties.TryRemove(FoundryPropertyKeys.CurrentOperationIndex, out _);

            Properties.TryRemove(FoundryPropertyKeys.ErrorMessage, out _);
            Properties.TryRemove(FoundryPropertyKeys.ErrorType, out _);
            Properties.TryRemove(FoundryPropertyKeys.ErrorException, out _);
            Properties.TryRemove(FoundryPropertyKeys.ErrorTimestamp, out _);
            Properties.TryRemove(FoundryPropertyKeys.ErrorStackTrace, out _);

            Properties.TryRemove(FoundryPropertyKeys.WorkflowTimedOut, out _);
            Properties.TryRemove(FoundryPropertyKeys.WorkflowTimeoutDuration, out _);
            Properties.TryRemove(FoundryPropertyKeys.WorkflowTimeoutCancellationToken, out _);
            Properties.TryRemove(FoundryPropertyKeys.OperationTimedOut, out _);
            Properties.TryRemove(FoundryPropertyKeys.OperationTimeoutDuration, out _);

            var timeoutKeys = Properties.Keys
                .Where(key => key.StartsWith("Operation.", StringComparison.Ordinal)
                    && key.EndsWith(".Timeout", StringComparison.Ordinal))
                .ToArray();
            foreach (var key in timeoutKeys)
            {
                Properties.TryRemove(key, out _);
            }
        }

        private object? ApplyOutputChaining(object? inputData, object? result)
        {
            return Options.EnableOutputChaining ? result : inputData;
        }

        /// <summary>
        /// Forges a single operation directly, or through the shared middleware pipeline when
        /// middleware is registered, so the fake's execution semantics match production.
        /// </summary>
        private Task<object?> ForgeOperationAsync(
            IWorkflowOperation operation,
            object? inputData,
            IWorkflowOperationMiddleware[] middlewareSnapshot,
            CancellationToken cancellationToken)
        {
            if (middlewareSnapshot.Length == 0)
            {
                return operation.ForgeAsync(inputData, this, cancellationToken);
            }

            _middlewarePipelineState.Initialize(this, operation, inputData, middlewareSnapshot);
            return _middlewarePipelineState.InvokeAsync(cancellationToken);
        }

        /// <summary>
        /// Releases the references this foundry holds and disposes everything registered on
        /// <see cref="Services"/>. Caller-supplied operations and middleware are not disposed,
        /// matching the production foundry. Safe to call more than once.
        /// </summary>
        /// <param name="disposing">True if called from <see cref="Dispose()"/>.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (_disposed)
                return;

            if (disposing)
            {
                lock (_sync)
                {
                    _operations.Clear();
                    _middlewares.Clear();
                }

                _services.DisposeAll();
                Properties.Clear();
                OperationStarted = null;
                OperationCompleted = null;
                OperationFailed = null;
                _disposed = true;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Clears all tracked state - executed operations, properties, operations and middleware -
        /// and disposes everything registered on <see cref="Services"/>. Caller-supplied operations
        /// and middleware are not disposed. Call this between test cases.
        /// </summary>
        /// <exception cref="ObjectDisposedException">Thrown when the foundry has been disposed.</exception>
        /// <exception cref="InvalidOperationException">Thrown while the foundry is executing a run.</exception>
        public void Reset()
        {
            ThrowIfDisposed();
            ThrowIfFrozen();

            lock (_sync)
            {
                _executedOperations.Clear();
                _operations.Clear();
                _middlewares.Clear();
                _isFrozen = false;
            }

            _services.DisposeAll();
            Properties.Clear();
            CurrentWorkflow = null;
        }

        /// <summary>
        /// Tracks an operation as executed. Useful when testing operations directly
        /// without going through <see cref="ForgeAsync"/>.
        /// </summary>
        /// <param name="operation">The operation to track as executed.</param>
        public void TrackExecution(IWorkflowOperation operation)
        {
            if (operation == null)
                throw new ArgumentNullException(nameof(operation));
            lock (_sync)
            {
                _executedOperations.Add(operation);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(FakeWorkflowFoundry));
        }

        private void ThrowIfFrozen()
        {
            if (IsFrozen)
            {
                throw new InvalidOperationException("Foundry pipeline is frozen during execution.");
            }
        }

        private void RaiseOperationStarted(IWorkflowOperation operation, object? inputData)
        {
            try
            {
                OperationStarted?.Invoke(this, new OperationStartedEventArgs(operation, this, inputData));
            }
            catch (Exception ex)
            {
                Logger.LogError(Logger.CreateErrorProperties(ex, "OperationStarted"), ex, "OperationStarted event handler error");
            }
        }

        private void RaiseOperationCompleted(IWorkflowOperation operation, object? inputData, object? result, TimeSpan duration)
        {
            try
            {
                OperationCompleted?.Invoke(this, new OperationCompletedEventArgs(operation, this, inputData, result, duration));
            }
            catch (Exception ex)
            {
                Logger.LogError(Logger.CreateErrorProperties(ex, "OperationCompleted"), ex, "OperationCompleted event handler error");
            }
        }

        private void RaiseOperationFailed(IWorkflowOperation operation, object? inputData, Exception exception, TimeSpan duration)
        {
            try
            {
                OperationFailed?.Invoke(this, new OperationFailedEventArgs(operation, this, inputData, exception, duration));
            }
            catch (Exception ex)
            {
                Logger.LogError(Logger.CreateErrorProperties(ex, "OperationFailed"), ex, "OperationFailed event handler error");
            }
        }
    }

    /// <summary>
    /// A null logger implementation for testing that discards all log messages.
    /// </summary>
    public sealed class TestNullLogger : IWorkflowForgeLogger
    {
        /// <summary>
        /// Gets the singleton instance of the test null logger.
        /// </summary>
        public static readonly TestNullLogger Instance = new TestNullLogger();

        private TestNullLogger()
        { }

        /// <inheritdoc />
        public bool IsEnabled(Operations.WorkflowForgeLogLevel level) => false;

        /// <inheritdoc />
        public void LogTrace(string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogTrace(Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogTrace(IDictionary<string, string> properties, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogTrace(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogDebug(string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogDebug(Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogDebug(IDictionary<string, string> properties, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogDebug(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogInformation(string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogInformation(Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogInformation(IDictionary<string, string> properties, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogInformation(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogWarning(string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogWarning(Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogWarning(IDictionary<string, string> properties, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogWarning(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogError(string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogError(Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogError(IDictionary<string, string> properties, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogError(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogCritical(string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogCritical(Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogCritical(IDictionary<string, string> properties, string message, params object[] args)
        { }

        /// <inheritdoc />
        public void LogCritical(IDictionary<string, string> properties, Exception exception, string message, params object[] args)
        { }

        /// <inheritdoc />
        public IDisposable BeginScope<TState>(TState state, IDictionary<string, string>? properties = null)
            => new EmptyDisposable();

        private sealed class EmptyDisposable : IDisposable
        {
            public void Dispose()
            { }
        }
    }
}
