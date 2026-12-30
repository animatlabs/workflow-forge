using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Events;
using WorkflowForge.Exceptions;
using WorkflowForge.Extensions;
using WorkflowForge.Loggers;
using WorkflowForge.Options;

namespace WorkflowForge
{
    /// <summary>
    /// Main orchestration smith that forges workflow operations in sequence.
    /// Supports dependency injection, compensation logic, and comprehensive error handling.
    /// In the WorkflowForge metaphor, the smith is the skilled craftsman who coordinates the forging process.
    ///
    /// Supports both simple pattern (smith manages foundry) and advanced pattern (reusable foundry).
    /// </summary>
    internal sealed class WorkflowSmith : IWorkflowSmith
    {
        private readonly IWorkflowForgeLogger _logger;
        private readonly IServiceProvider? _serviceProvider;
        private readonly WorkflowForgeOptions _options;
        private readonly ISystemTimeProvider _timeProvider;
        private readonly SemaphoreSlim? _concurrencyLimiter;
        private readonly CancellationTokenSource? _disposeCts;
        private int _pendingSlotWaits;
        private readonly List<IWorkflowMiddleware> _workflowMiddlewares = new();
        private readonly object _workflowMiddlewareLock = new();
        private IWorkflowMiddleware[]? _cachedWorkflowMiddlewares;
        private readonly ConcurrentBag<IWorkflowFoundry> _foundryPool = new();
        private static readonly int MaxPoolSize = Environment.ProcessorCount * 2;
        private int _poolCount;
        private volatile bool _disposed;
        private int _disposeGate;

        // ==================================================================================
        // WORKFLOW + COMPENSATION LIFECYCLE EVENTS
        // ==================================================================================
        public event EventHandler<WorkflowStartedEventArgs>? WorkflowStarted;

        public event EventHandler<WorkflowCompletedEventArgs>? WorkflowCompleted;

        public event EventHandler<WorkflowFailedEventArgs>? WorkflowFailed;

        public event EventHandler<CompensationTriggeredEventArgs>? CompensationTriggered;

        public event EventHandler<CompensationCompletedEventArgs>? CompensationCompleted;

        public event EventHandler<OperationRestoreStartedEventArgs>? OperationRestoreStarted;

        public event EventHandler<OperationRestoreCompletedEventArgs>? OperationRestoreCompleted;

        public event EventHandler<OperationRestoreFailedEventArgs>? OperationRestoreFailed;

        /// <summary>
        /// Initializes a new instance of the <see cref="WorkflowSmith"/> class.
        /// </summary>
        /// <param name="logger">The logger to use for workflow forging events.</param>
        /// <param name="serviceProvider">Optional service provider for dependency injection.</param>
        /// <param name="options">Optional workflow forge options.</param>
        /// <param name="timeProvider">The time provider to use for timestamps.</param>
        public WorkflowSmith(
            IWorkflowForgeLogger logger,
            IServiceProvider? serviceProvider = null,
            WorkflowForgeOptions? options = null,
            ISystemTimeProvider? timeProvider = null)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _serviceProvider = serviceProvider;
            _timeProvider = timeProvider ?? SystemTimeProvider.Instance;
            _options = options?.CloneTyped() ?? new WorkflowForgeOptions();

            // Validate options
            var validationErrors = _options.Validate();
            if (validationErrors.Count > 0)
            {
                var errorMessage = string.Format("Invalid WorkflowForge options: {0}", string.Join("; ", validationErrors));
                _logger.LogError("Invalid WorkflowForge options: {ValidationErrors}", string.Join("; ", validationErrors));
                throw new ArgumentException(errorMessage, nameof(options));
            }

            // Initialize concurrency limiter if MaxConcurrentWorkflows is configured (> 0)
            if (_options.MaxConcurrentWorkflows > 0)
            {
                _concurrencyLimiter = new SemaphoreSlim(
                    _options.MaxConcurrentWorkflows,
                    _options.MaxConcurrentWorkflows);
                // Cancelling this source releases workflows still queued on the limiter when the
                // smith is disposed, instead of leaving them waiting forever.
                _disposeCts = new CancellationTokenSource();

                _logger.LogInformation(
                    "WorkflowSmith initialized with MaxConcurrentWorkflows={MaxConcurrentWorkflows}", _options.MaxConcurrentWorkflows);
            }
            else
            {
                _concurrencyLimiter = null; // Unlimited concurrency
            }
        }

        /// <summary>
        /// Initializes a new WorkflowSmith with minimal dependencies (for standalone scenarios).
        /// </summary>
        public WorkflowSmith() : this(NullLogger.Instance)
        {
        }

        /// <inheritdoc />
        public async Task ForgeAsync(IWorkflow workflow, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            if (workflow == null)
                throw new ArgumentNullException(nameof(workflow));

            IWorkflowFoundry? foundry = null;
            if (!_foundryPool.TryTake(out foundry))
            {
                foundry = CreateFoundryFor(workflow);
            }
            else
            {
                Interlocked.Decrement(ref _poolCount);
                ((WorkflowFoundry)foundry).Reset(Guid.NewGuid(), _logger, _serviceProvider, _options, workflow);
            }

            try
            {
                await ForgeAsync(workflow, foundry, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (_disposed)
                {
                    foundry.Dispose();
                }
                else
                {
                    var newPoolCount = Interlocked.Increment(ref _poolCount);
                    if (newPoolCount <= MaxPoolSize)
                    {
                        ((WorkflowFoundry)foundry).Reset(Guid.NewGuid(), _logger, _serviceProvider, _options, null);
                        _foundryPool.Add(foundry);

                        // Guard against a Dispose() that ran after the _disposed check above and already
                        // drained the pool: re-drain so this just-added foundry cannot leak un-disposed.
                        if (_disposed)
                        {
                            DrainFoundryPool();
                        }
                    }
                    else
                    {
                        Interlocked.Decrement(ref _poolCount);
                        foundry.Dispose();
                    }
                }
            }
        }

        /// <inheritdoc />
        public async Task ForgeAsync(
            IWorkflow workflow,
            ConcurrentDictionary<string, object?> data,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            if (workflow == null)
                throw new ArgumentNullException(nameof(workflow));
            if (data == null)
                throw new ArgumentNullException(nameof(data));

            // Create foundry with provided data
            using var foundry = CreateFoundryWithData(data);
            foundry.SetCurrentWorkflow(workflow);
            await ForgeAsync(workflow, foundry, cancellationToken).ConfigureAwait(false);
        }

        /// <inheritdoc />
        public async Task ForgeAsync(
            IWorkflow workflow,
            IWorkflowFoundry foundry,
            CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            if (workflow == null)
                throw new ArgumentNullException(nameof(workflow));
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));

            // Apply concurrency throttling if configured
            if (_concurrencyLimiter != null)
            {
                await WaitForExecutionSlotAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    await ExecuteWorkflowAsync(workflow, foundry, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    try
                    { _concurrencyLimiter.Release(); }
                    catch (ObjectDisposedException) { /* Smith disposed during execution */ }
                }
            }
            else
            {
                // No throttling - execute directly
                await ExecuteWorkflowAsync(workflow, foundry, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Waits for an execution slot on the concurrency limiter. A smith disposed while this
        /// workflow is still queued surfaces as <see cref="OperationCanceledException"/> rather
        /// than a bare <see cref="ObjectDisposedException"/> or an abandoned wait.
        /// </summary>
        private async Task WaitForExecutionSlotAsync(CancellationToken cancellationToken)
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposeCts!.Token);

            // Count the waiter before touching the limiter: Dispose drains this counter, and
            // incrementing first (then re-checking disposal) closes the race with a Dispose that
            // runs between the entry check and the wait.
            Interlocked.Increment(ref _pendingSlotWaits);
            try
            {
                if (_disposed)
                    throw new OperationCanceledException(cancellationToken);

                await _concurrencyLimiter!.WaitAsync(linkedCts.Token).ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                // The limiter was disposed between the entry check and the wait.
                throw new OperationCanceledException(cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref _pendingSlotWaits);
            }
        }

        /// <summary>
        /// Gets the number of workflows currently queued for a concurrency slot.
        /// </summary>
        internal int PendingSlotWaits => Volatile.Read(ref _pendingSlotWaits);

        /// <summary>
        /// Waits until no workflow is queued on the concurrency limiter, so disposal-triggered
        /// cancellation can reach them first. Disposing a <see cref="SemaphoreSlim"/> orphans
        /// the cancellation callbacks of its pending waiters, which would leave them waiting
        /// forever; the wait is bounded and best-effort.
        /// </summary>
        private void WaitForQueuedSlotWaitsToDrain()
        {
            var deadline = Environment.TickCount + SlotWaitDrainTimeoutMs;
            while (Volatile.Read(ref _pendingSlotWaits) > 0 && Environment.TickCount - deadline < 0)
            {
                Thread.Sleep(10);
            }
        }

        /// <summary>
        /// Links the caller's token with a timeout token published by workflow-level middleware,
        /// or returns null when no timeout is in effect.
        /// </summary>
        private static CancellationTokenSource? CreateTimeoutLink(
            IWorkflowFoundry foundry,
            CancellationToken cancellationToken)
        {
            if (foundry.Properties.TryGetValue(FoundryPropertyKeys.WorkflowTimeoutCancellationToken, out var value)
                && value is CancellationToken timeoutToken
                && timeoutToken.CanBeCanceled)
            {
                return CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutToken);
            }

            return null;
        }

        /// <summary>
        /// Internal workflow execution logic (extracted for semaphore wrapping).
        /// Executes workflow through workflow-level middleware pipeline.
        /// </summary>
        private async Task ExecuteWorkflowAsync(
            IWorkflow workflow,
            IWorkflowFoundry foundry,
            CancellationToken cancellationToken)
        {
            // Advanced pattern: use provided foundry and set current workflow
            foundry.SetCurrentWorkflow(workflow);

            var executeStartTime = _timeProvider.UtcNow;
            var failureHandled = false;
            // Tracks whether the foundry pipeline was reached during THIS run. Workflow-level
            // middleware that fails before invoking next() must not drive compensation with
            // progress left over from an earlier run on a reused foundry.
            var foundryReachedThisRun = false;

            // Build workflow middleware pipeline (Russian Doll pattern)
            Func<Task> workflowExecution = async () =>
            {
                // Create workflow scope using helper
                using var workflowScope = _logger.CreateWorkflowScope(workflow, foundry);

                var startTime = _timeProvider.UtcNow;
                _logger.LogInformation(WorkflowLogMessageConstants.WorkflowExecutionStarted);

                // FIRE: WorkflowStarted event
                RaiseEvent(() => WorkflowStarted?.Invoke(this, new WorkflowStartedEventArgs(foundry, _timeProvider.UtcNow)), "WorkflowStarted");

                // A workflow-level middleware may have published a timeout token before calling
                // next(); honour it so the timeout can actually stop the run.
                using var timeoutLink = CreateTimeoutLink(foundry, cancellationToken);
                var executionToken = timeoutLink?.Token ?? cancellationToken;

                try
                {
                    // Route execution through foundry pipeline so operation middlewares are applied
                    foundry.ReplaceOperations(workflow.Operations);
                    foundryReachedThisRun = true;
                    await foundry.ForgeAsync(executionToken).ConfigureAwait(false);

                    // Log workflow completion
                    _logger.LogInformation(WorkflowLogMessageConstants.WorkflowExecutionCompleted);

                    // FIRE: WorkflowCompleted event
                    var duration = _timeProvider.UtcNow - startTime;
                    RaiseEvent(() =>
                    {
                        if (WorkflowCompleted is null)
                            return;

                        var finalProperties = new Dictionary<string, object?>(foundry.Properties);
                        WorkflowCompleted.Invoke(this, new WorkflowCompletedEventArgs(
                            foundry,
                            _timeProvider.UtcNow,
                            finalProperties,
                            duration));
                    }, "WorkflowCompleted");
                }
                catch (OperationCanceledException oce) when (executionToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    // The run was stopped by a workflow timeout, not by the caller: side effects
                    // already forged must be rolled back like any other failure.
                    failureHandled = true;
                    await HandleWorkflowFailureAsync(
                        oce, workflow, foundry, startTime, cancellationToken, foundryReachedThisRun).ConfigureAwait(false);
                    throw;
                }
                catch (OperationCanceledException)
                {
                    // Caller-requested cancellation is control flow: it does not compensate, so
                    // already-forged side effects stay in place and the caller decides next steps.
                    _logger.LogWarning(WorkflowLogMessageConstants.WorkflowExecutionCancelled);
                    throw;
                }
                catch (WorkflowPausedException)
                {
                    _logger.LogInformation(WorkflowLogMessageConstants.WorkflowExecutionPaused);
                    throw;
                }
                catch (Exception ex)
                {
                    failureHandled = true;
                    await HandleWorkflowFailureAsync(
                        ex, workflow, foundry, startTime, cancellationToken, foundryReachedThisRun).ConfigureAwait(false);
                    throw;
                }
            };

            // Snapshot workflow middlewares under lock for thread safety
            IWorkflowMiddleware[] middlewareSnapshot;
            lock (_workflowMiddlewareLock)
            {
                _cachedWorkflowMiddlewares ??= _workflowMiddlewares.ToArray();
                middlewareSnapshot = _cachedWorkflowMiddlewares;
            }

            // Wrap with workflow middlewares (Russian Doll pattern - reverse order)
            for (int i = middlewareSnapshot.Length - 1; i >= 0; i--)
            {
                var middleware = middlewareSnapshot[i];
                var currentNext = workflowExecution;
                workflowExecution = () => middleware.ExecuteAsync(workflow, foundry, currentNext, cancellationToken);
            }

            // Execute workflow with middleware pipeline. Workflow middleware runs OUTSIDE the
            // inner pipeline, so an exception it throws itself (e.g. a timeout rejection) never
            // reaches the inner handlers; route it through the same failure path here.
            try
            {
                await workflowExecution().ConfigureAwait(false);
            }
            catch (Exception ex) when (!failureHandled && ex is not OperationCanceledException and not WorkflowPausedException)
            {
                await HandleWorkflowFailureAsync(
                    ex, workflow, foundry, executeStartTime, cancellationToken, foundryReachedThisRun).ConfigureAwait(false);
                throw;
            }
        }

        /// <summary>
        /// Handles workflow failure by logging, firing events, and running compensation.
        /// Throws <see cref="AggregateException"/> if compensation also fails and the foundry options require it.
        /// </summary>
        /// <param name="ex">The exception that failed the workflow.</param>
        /// <param name="workflow">The workflow that was being forged.</param>
        /// <param name="foundry">The foundry the workflow ran on.</param>
        /// <param name="startTime">When the workflow execution started.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <param name="foundryReachedThisRun">
        /// Whether the foundry pipeline was reached during this run. When false (workflow-level
        /// middleware failed before invoking <c>next</c>), no operation was forged by this run and
        /// compensation must not run: progress properties may still hold indices from an earlier
        /// run on a reused foundry.
        /// </param>
        private async Task HandleWorkflowFailureAsync(
            Exception ex,
            IWorkflow workflow,
            IWorkflowFoundry foundry,
            DateTimeOffset startTime,
            CancellationToken cancellationToken,
            bool foundryReachedThisRun)
        {
            var errorProperties = _logger.CreateErrorProperties(ex, "WorkflowExecution");
            _logger.LogError(errorProperties, ex, WorkflowLogMessageConstants.WorkflowExecutionFailed);

            // FIRE: WorkflowFailed event
            var duration = _timeProvider.UtcNow - startTime;
            // LastFailedName is only meaningful when the foundry pipeline ran this run; a
            // workflow-level middleware failure before next() leaves a prior run's value behind.
            var failedOperationName = foundryReachedThisRun
                && foundry.Properties.TryGetValue(FoundryPropertyKeys.LastFailedName, out var failedNameValue)
                ? failedNameValue?.ToString() ?? FoundryPropertyKeys.UnknownValue
                : FoundryPropertyKeys.UnknownValue;
            RaiseEvent(() => WorkflowFailed?.Invoke(this, new WorkflowFailedEventArgs(
                foundry,
                _timeProvider.UtcNow,
                ex,
                failedOperationName,
                duration)), "WorkflowFailed");

            // Always attempt compensation — the base class no-op handles non-restorable operations
            var lastForgedIndex = -1;
            if (foundryReachedThisRun)
            {
                if (foundry is WorkflowFoundry workflowFoundry)
                {
                    // The foundry resets its live index when its run starts, so this value only
                    // covers operations this run forged.
                    lastForgedIndex = workflowFoundry.LastCompletedIndex;
                }
                else if (foundry.Properties.TryGetValue(FoundryPropertyKeys.LastCompletedIndex, out var lastCompletedValue)
                    && lastCompletedValue is int completedIndex)
                {
                    lastForgedIndex = completedIndex;
                }
            }

            var compensationErrors = await CompensateForgedOperationsAsync(
                workflow.Operations,
                lastForgedIndex,
                foundry,
                failedOperationName,
                ex,
                cancellationToken).ConfigureAwait(false);

            if (compensationErrors.Count > 0 && (foundry.Options.FailFastCompensation || foundry.Options.ThrowOnCompensationError))
            {
                throw new AggregateException(
                    "Workflow failed and compensation encountered errors.",
                    PrependOriginalException(ex, compensationErrors));
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// <para><strong>Isolation:</strong> Creates a NEW ConcurrentDictionary for Properties,
        /// ensuring complete isolation between foundry instances. Parallel foundries never share state.</para>
        /// <para><strong>Ambient Services:</strong> The foundry inherits Logger/ServiceProvider from this WorkflowSmith
        /// enabling the Ambient Context pattern where services flow: Smith → Foundry → Operations.</para>
        /// </remarks>
        public IWorkflowFoundry CreateFoundry(IWorkflowForgeLogger? logger = null, IServiceProvider? serviceProvider = null)
        {
            ThrowIfDisposed();

            // NEW ConcurrentDictionary per foundry = complete isolation
            var properties = new ConcurrentDictionary<string, object?>();

            return new WorkflowFoundry(
                Guid.NewGuid(),                                    // Unique execution ID
                properties,                                         // Isolated properties
                logger ?? _logger,                                  // Logger (override or use smith's)
                serviceProvider ?? _serviceProvider,                // ServiceProvider (override or use smith's)
                options: _options);                                 // Options are cloned per foundry
        }

        /// <inheritdoc />
        /// <remarks>
        /// <para><strong>Isolation:</strong> Creates a NEW ConcurrentDictionary for Properties,
        /// ensuring complete isolation. Each foundry has its own isolated state.</para>
        /// </remarks>
        public IWorkflowFoundry CreateFoundryFor(IWorkflow workflow, IWorkflowForgeLogger? logger = null, IServiceProvider? serviceProvider = null)
        {
            ThrowIfDisposed();
            if (workflow == null)
                throw new ArgumentNullException(nameof(workflow));

            // NEW ConcurrentDictionary per foundry = complete isolation
            var properties = new ConcurrentDictionary<string, object?>();

            return new WorkflowFoundry(
                Guid.NewGuid(),                                    // Unique execution ID
                properties,                                         // Isolated properties
                logger ?? _logger,                                  // Logger (override or use smith's)
                serviceProvider ?? _serviceProvider,                // ServiceProvider (override or use smith's)
                workflow,
                options: _options);                                 // Pre-associate + options
        }

        /// <inheritdoc />
        public IWorkflowFoundry CreateFoundryWithData(ConcurrentDictionary<string, object?> data, IWorkflowForgeLogger? logger = null, IServiceProvider? serviceProvider = null)
        {
            ThrowIfDisposed();
            if (data == null)
                throw new ArgumentNullException(nameof(data));

            // The dictionary belongs to the caller and stays observable after the run, so the
            // foundry must not clear it when the lease ends.
            return new WorkflowFoundry(
                Guid.NewGuid(),
                data,
                logger ?? _logger,
                serviceProvider ?? _serviceProvider,
                options: _options,
                ownsProperties: false);
        }

        /// <summary>
        /// Compensates (rolls back) previously forged operations in reverse order.
        /// </summary>
        /// <param name="operations">The list of all operations.</param>
        /// <param name="lastForgedIndex">The index of the last successfully forged operation.</param>
        /// <param name="foundry">The workflow foundry.</param>
        /// <param name="failedOperationName">The name of the operation that failed this run.</param>
        /// <param name="failureException">The exception that triggered compensation.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        private async Task<IReadOnlyList<Exception>> CompensateForgedOperationsAsync(
            IReadOnlyList<IWorkflowOperation> operations,
            int lastForgedIndex,
            IWorkflowFoundry foundry,
            string failedOperationName,
            Exception? failureException,
            CancellationToken cancellationToken)
        {
            if (lastForgedIndex < 0)
                return Array.Empty<Exception>();

            var failFast = GetFailFastCompensation(foundry);
            var errors = new List<Exception>();

            // Create compensation scope using helper
            using var compensationScope = _logger.CreateCompensationScope(lastForgedIndex + 1);

            _logger.LogInformation(WorkflowLogMessageConstants.CompensationProcessStarted);

            // FIRE: CompensationTriggered event
            RaiseEvent(() => CompensationTriggered?.Invoke(this, new CompensationTriggeredEventArgs(
                foundry,
                _timeProvider.UtcNow,
                "Operation failed, initiating compensation",
                failedOperationName,
                failureException)), "CompensationTriggered");

            int successCount = 0;
            int failureCount = 0;
            var compensationStartTime = _timeProvider.UtcNow;
            var compensatedIndices = new List<int>();
            foundry.Properties.TryRemove(FoundryPropertyKeys.PersistenceResumeBlockedReason, out _);

            // Compensate in reverse order
            for (int i = lastForgedIndex; i >= 0; i--)
            {
                var operation = operations[i];

                var operationProperties = new Dictionary<string, string>
                {
                    [PropertyNameConstants.ExecutionId] = operation.Id.ToString(),
                    [PropertyNameConstants.ExecutionName] = operation.Name,
                    [PropertyNameConstants.ExecutionType] = operation.GetType().Name
                };

                using var operationScope = _logger.BeginScope("CompensationAction", operationProperties);

                var restoreStartTime = _timeProvider.UtcNow;

                try
                {
                    _logger.LogDebug(WorkflowLogMessageConstants.CompensationActionStarted);

                    // FIRE: OperationRestoreStarted event
                    RaiseEvent(() => OperationRestoreStarted?.Invoke(this, new OperationRestoreStartedEventArgs(operation, foundry)), "OperationRestoreStarted");

                    object? outputData = null;
                    var outputKey = string.Format(FoundryPropertyKeys.OperationOutputFormat, i, operation.Name);
                    if (foundry.Properties.TryGetValue(outputKey, out var storedOutput))
                    {
                        outputData = storedOutput;
                    }

                    await operation.RestoreAsync(outputData, foundry, cancellationToken).ConfigureAwait(false);

                    _logger.LogDebug(WorkflowLogMessageConstants.CompensationActionCompleted);

                    var restoreDuration = _timeProvider.UtcNow - restoreStartTime;

                    // FIRE: OperationRestoreCompleted event
                    RaiseEvent(() => OperationRestoreCompleted?.Invoke(this, new OperationRestoreCompletedEventArgs(
                        operation,
                        foundry,
                        restoreDuration)), "OperationRestoreCompleted");

                    successCount++;
                    if (OperationUsesCustomRestore(operation))
                    {
                        compensatedIndices.Add(i);
                    }
                }
                catch (NotSupportedException)
                {
                    // Backward compatibility: direct IWorkflowOperation implementors may still throw
                    // NotSupportedException from RestoreAsync. Treat as a skip (no-op).
                    _logger.LogDebug(operationProperties, WorkflowLogMessageConstants.CompensationActionSkipped);
                }
                catch (Exception compensationEx)
                {
                    var errorProperties = _logger.CreateErrorProperties(compensationEx, "CompensationFailure");

                    _logger.LogError(errorProperties, compensationEx, WorkflowLogMessageConstants.CompensationActionFailed);

                    var restoreDuration = _timeProvider.UtcNow - restoreStartTime;

                    // FIRE: OperationRestoreFailed event
                    RaiseEvent(() => OperationRestoreFailed?.Invoke(this, new OperationRestoreFailedEventArgs(
                        operation,
                        foundry,
                        compensationEx,
                        restoreDuration)), "OperationRestoreFailed");

                    failureCount++;
                    errors.Add(compensationEx);

                    if (failFast)
                    {
                        break;
                    }
                }
            }

            var completionProperties = _logger.CreateCompensationResultProperties(successCount, failureCount);

            _logger.LogInformation(completionProperties, WorkflowLogMessageConstants.CompensationProcessCompleted);

            var totalCompensationDuration = _timeProvider.UtcNow - compensationStartTime;

            // Steps past this run's progress may still be marked as undone by an earlier run. Keep those marks.
            if (foundry.Properties.TryGetValue(FoundryPropertyKeys.PersistenceCompensatedIndices, out var earlier)
                && earlier is IEnumerable<int> earlierIndices)
            {
                compensatedIndices.AddRange(earlierIndices.Where(index => index > lastForgedIndex));
            }

            if (compensatedIndices.Count > 0)
            {
                foundry.Properties[FoundryPropertyKeys.PersistenceCompensatedIndices] = compensatedIndices;
            }
            else
            {
                foundry.Properties.TryRemove(FoundryPropertyKeys.PersistenceCompensatedIndices, out _);
            }

            if (failureCount > 0)
            {
                foundry.Properties[FoundryPropertyKeys.PersistenceResumeBlockedReason] =
                    "Compensation failed for one or more operations; resume is not safe until state is corrected.";
            }

            // FIRE: CompensationCompleted event
            RaiseEvent(() => CompensationCompleted?.Invoke(this, new CompensationCompletedEventArgs(
                foundry,
                _timeProvider.UtcNow,
                successCount,
                failureCount,
                TimeSpan.FromMilliseconds(totalCompensationDuration.TotalMilliseconds))), "CompensationCompleted");

            return errors;
        }

        private static IEnumerable<Exception> PrependOriginalException(Exception original, IReadOnlyList<Exception> compensationErrors)
        {
            yield return original;
            foreach (var error in compensationErrors)
            {
                yield return error;
            }
        }

        private static bool GetFailFastCompensation(IWorkflowFoundry foundry)
        {
            return foundry.Options.FailFastCompensation;
        }

        private static readonly ConcurrentDictionary<Type, bool> CustomRestoreOverrideCache = new();

        /// <summary>Upper bound for how long disposal waits for queued limiter waiters to observe cancellation.</summary>
        private const int SlotWaitDrainTimeoutMs = 5000;

        private static bool OperationUsesCustomRestore(IWorkflowOperation operation)
        {
            return CustomRestoreOverrideCache.GetOrAdd(operation.GetType(), static type =>
            {
                try
                {
                    var method = type.GetMethod(
                        nameof(IWorkflowOperation.RestoreAsync),
                        new[] { typeof(object), typeof(IWorkflowFoundry), typeof(CancellationToken) });
                    if (method == null)
                    {
                        return true; // Direct interface implementors own their RestoreAsync.
                    }

                    if (method.DeclaringType == typeof(Operations.WorkflowOperationBase))
                    {
                        return false; // The untyped base no-op restore.
                    }

                    // For typed operations the object-signature RestoreAsync is a sealed adapter
                    // declared on the closed generic base, so it never matches the untyped base
                    // above and would classify every typed operation as compensation-implementing.
                    // Probe the typed RestoreAsync(TOutput, ...) on the operation's own type
                    // instead: when the user did not override it, the restore is the base no-op
                    // and nothing was undone.
                    var declaringType = method.DeclaringType;
                    if (declaringType != null
                        && declaringType.IsGenericType
                        && declaringType.GetGenericTypeDefinition() == typeof(Operations.WorkflowOperationBase<,>))
                    {
                        var typedMethod = type.GetMethod(
                            nameof(IWorkflowOperation.RestoreAsync),
                            new[] { declaringType.GetGenericArguments()[1], typeof(IWorkflowFoundry), typeof(CancellationToken) });
                        return typedMethod != null && typedMethod.DeclaringType != declaringType;
                    }

                    return true;
                }
                catch (AmbiguousMatchException)
                {
                    return true; // Ambiguous probe: prefer over-marking to skipping a real restore.
                }
            });
        }

        private IWorkflowFoundry CreateFoundryFor(IWorkflow workflow)
        {
            var properties = new ConcurrentDictionary<string, object?>();

            return new WorkflowFoundry(
                Guid.NewGuid(),
                properties,
                _logger,
                _serviceProvider,
                workflow,
                options: _options);
        }

        private IWorkflowFoundry CreateFoundryWithData(ConcurrentDictionary<string, object?> properties)
        {
            // The dictionary belongs to the caller and stays observable after the run, so the
            // foundry must not clear it when the lease ends.
            return new WorkflowFoundry(
                Guid.NewGuid(),
                properties,
                _logger,
                _serviceProvider,
                options: _options,
                ownsProperties: false);
        }

        /// <inheritdoc />
        public void AddWorkflowMiddleware(IWorkflowMiddleware middleware)
        {
            ThrowIfDisposed();
            if (middleware == null)
                throw new ArgumentNullException(nameof(middleware));
            lock (_workflowMiddlewareLock)
            {
                _workflowMiddlewares.Add(middleware);
                _cachedWorkflowMiddlewares = null;
            }
        }

        /// <summary>
        /// Raises a lifecycle event, isolating subscriber exceptions. A throwing handler must not
        /// replace the workflow's real outcome, nor abort the compensation loop partway through.
        /// Handler failures are logged and swallowed.
        /// </summary>
        private void RaiseEvent(Action raise, string eventName)
        {
            try
            {
                raise();
            }
            catch (Exception ex)
            {
                _logger.LogError(_logger.CreateErrorProperties(ex, eventName), ex, eventName + " event handler error");
            }
        }

        /// <summary>
        /// Releases all resources used by the WorkflowSmith.
        /// </summary>
        public void Dispose()
        {
            // Interlocked gate: two concurrent Dispose calls must not both proceed past the
            // check and dispose user middleware twice.
            if (Interlocked.Exchange(ref _disposeGate, 1) == 1)
                return;
            _disposed = true;
            _logger.LogTrace("WorkflowSmith disposal initiated");

            // Release workflows still queued on the limiter before tearing it down, so they
            // observe cancellation instead of waiting on a disposed semaphore.
            try
            { _disposeCts?.Cancel(); }
            catch (ObjectDisposedException) { /* Already disposed */ }

            WaitForQueuedSlotWaitsToDrain();

            _concurrencyLimiter?.Dispose();
            _disposeCts?.Dispose();

            DrainFoundryPool();

            WorkflowStarted = null;
            WorkflowCompleted = null;
            WorkflowFailed = null;
            CompensationTriggered = null;
            CompensationCompleted = null;
            OperationRestoreStarted = null;
            OperationRestoreCompleted = null;
            OperationRestoreFailed = null;

            // Take the same lock every other access to _workflowMiddlewares uses, to avoid a
            // torn read / "collection modified" if AddWorkflowMiddleware runs concurrently.
            // The smith does not take ownership of caller-supplied workflow middleware, matching
            // the foundry's operation-middleware contract. Just drop the references.
            lock (_workflowMiddlewareLock)
            {
                _workflowMiddlewares.Clear();
                _cachedWorkflowMiddlewares = null;
            }

            GC.SuppressFinalize(this);
        }

        private void DrainFoundryPool()
        {
            while (_foundryPool.TryTake(out var pooledFoundry))
            {
                Interlocked.Decrement(ref _poolCount);
                try
                { pooledFoundry.Dispose(); }
                catch (Exception ex) { _logger.LogWarning(ex, "Pooled foundry disposal failed"); }
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(WorkflowSmith));
        }
    }
}
