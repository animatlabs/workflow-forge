using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;
using WorkflowForge.Exceptions;

namespace WorkflowForge.Operations
{
    /// <summary>
    /// Runs a fixed set of operations over the input, distributing items to operations by index
    /// according to the configured data strategy. Supports parallel and sequential execution with
    /// resource management and error handling.
    /// </summary>
    public sealed class ForEachWorkflowOperation : WorkflowOperationBase
    {
        private readonly List<IWorkflowOperation> _operations;
        private readonly ISystemTimeProvider _timeProvider;
        private readonly TimeSpan? _timeout;
        private readonly ForEachDataStrategy _dataStrategy;
        private readonly int? _maxConcurrency;
        private volatile bool _disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="ForEachWorkflowOperation"/> class.
        /// </summary>
        /// <param name="operations">The operations to execute in parallel.</param>
        /// <param name="timeout">Optional timeout for the entire foreach operation. TimeSpan.Zero disables the timeout.</param>
        /// <param name="dataStrategy">Strategy for distributing input data among operations.</param>
        /// <param name="maxConcurrency">Optional maximum number of concurrent operations (throttling).</param>
        /// <param name="name">Optional name for the operation.</param>
        /// <param name="id">Optional operation ID. If null, a new GUID is generated.</param>
        /// <param name="timeProvider">The time provider to use for timestamps.</param>
        /// <exception cref="ArgumentNullException">Thrown when operations is null.</exception>
        /// <exception cref="ArgumentException">Thrown when operations is empty or maxConcurrency is invalid.</exception>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when timeout is negative.</exception>
        public ForEachWorkflowOperation(
            IEnumerable<IWorkflowOperation> operations,
            TimeSpan? timeout = null,
            ForEachDataStrategy dataStrategy = ForEachDataStrategy.SharedInput,
            int? maxConcurrency = null,
            string? name = null,
            Guid? id = null,
            ISystemTimeProvider? timeProvider = null)
        {
            if (operations == null)
                throw new ArgumentNullException(nameof(operations));

            // Materialize once: the caller's sequence may be a lazy generator, so validating and
            // storing must not enumerate it twice.
            var materialized = operations.ToList();
            if (materialized.Contains(null!))
                throw new ArgumentException("Operations collection contains null elements.", nameof(operations));

            _operations = materialized;
            if (_operations.Count == 0)
                throw new ArgumentException("At least one operation must be provided.", nameof(operations));

            if (maxConcurrency.HasValue && maxConcurrency.Value <= 0)
                throw new ArgumentException("Max concurrency must be greater than zero.", nameof(maxConcurrency));

            if (timeout.HasValue && timeout.Value < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(
                    nameof(timeout),
                    timeout.Value,
                    "Timeout cannot be negative. Use TimeSpan.Zero for no timeout.");

            _timeProvider = timeProvider ?? SystemTimeProvider.Instance;

            // TimeSpan.Zero means "no timeout", matching the sibling timeout middlewares.
            _timeout = timeout.HasValue && timeout.Value > TimeSpan.Zero ? timeout : null;
            _dataStrategy = dataStrategy;
            _maxConcurrency = maxConcurrency;

            Id = id ?? Guid.NewGuid();
            Name = name ?? $"ForEach[{_operations.Count}]";
        }

        /// <inheritdoc />
        public override Guid Id { get; }

        /// <inheritdoc />
        public override string Name { get; }

        /// <inheritdoc />
        protected override async Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(ForEachWorkflowOperation));
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));

            // Use operation-specific concurrency setting (from constructor)
            var effectiveMaxConcurrency = _maxConcurrency;

            var workflowId = foundry.CurrentWorkflow?.Id ?? Guid.Empty;
            var workflowName = foundry.CurrentWorkflow?.Name ?? FoundryPropertyKeys.UnknownValue;

            foundry.Logger.LogInformation(
                "Starting ForEach operation {OperationName} for workflow {WorkflowName} ({WorkflowId}) with {ChildOperationCount} operations, max concurrency: {EffectiveMaxConcurrency}",
                Name, workflowName, workflowId, _operations.Count, effectiveMaxConcurrency?.ToString() ?? "unlimited");

            object?[] results;
            var completedResults = new ConcurrentDictionary<int, object?>();
            var completionOrder = new ConcurrentQueue<int>();
            var splitInputCache = CreateSplitInputCache(inputData);
            using var timeoutCts = _timeout.HasValue ? new CancellationTokenSource(_timeout.Value) : null;
            using var combinedCts = _timeout.HasValue
                ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts!.Token)
                : null;
            var effectiveToken = combinedCts?.Token ?? cancellationToken;

            try
            {
                if (effectiveMaxConcurrency.HasValue)
                {
                    // Execute with throttling
                    using var semaphore = new SemaphoreSlim(effectiveMaxConcurrency.Value, effectiveMaxConcurrency.Value);
                    var tasks = _operations.Select((op, index) =>
                        ForgeAndTrackAsync(op, inputData, splitInputCache, index, foundry, effectiveToken, completedResults, completionOrder, semaphore)).ToArray();

                    results = await ExecuteChildrenAsync(tasks, foundry).ConfigureAwait(false);
                }
                else
                {
                    // Execute without throttling
                    var tasks = _operations.Select((op, index) =>
                        ForgeAndTrackAsync(op, inputData, splitInputCache, index, foundry, effectiveToken, completedResults, completionOrder, null)).ToArray();

                    results = await ExecuteChildrenAsync(tasks, foundry).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (_timeout.HasValue
                                                     && timeoutCts!.IsCancellationRequested
                                                     && !cancellationToken.IsCancellationRequested)
            {
                // The operation's own timeout fired, not the caller's token: surface TimeoutException
                // (mirroring OperationTimeoutMiddleware) so the smith treats this as a failure and
                // runs compensation instead of classifying it as caller cancellation.
                await RestoreCompletedChildrenAsync(completedResults, completionOrder, foundry).ConfigureAwait(false);
                throw new TimeoutException(string.Format(
                    "ForEach operation '{0}' exceeded the configured timeout of {1} seconds.",
                    Name,
                    _timeout.Value.TotalSeconds));
            }
            catch
            {
                await RestoreCompletedChildrenAsync(completedResults, completionOrder, foundry).ConfigureAwait(false);
                throw;
            }

            foundry.Logger.LogInformation(
                "Completed ForEach operation {OperationName} for workflow {WorkflowName} ({WorkflowId}) with {ResultCount} results",
                Name, workflowName, workflowId, results.Length);

            return CombineResults(results);
        }

        private async Task<object?> ForgeAndTrackAsync(
            IWorkflowOperation operation, object? inputData, object? splitInputCache, int index,
            IWorkflowFoundry foundry, CancellationToken token, ConcurrentDictionary<int, object?> results,
            ConcurrentQueue<int> completionOrder, SemaphoreSlim? semaphore)
        {
            if (semaphore != null) await semaphore.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var result = await ForgeOperationAsync(operation, inputData, splitInputCache, index, foundry, token).ConfigureAwait(false);
                results[index] = result;
                completionOrder.Enqueue(index);
                return result;
            }
            finally
            {
                semaphore?.Release();
            }
        }

        private async Task RestoreCompletedChildrenAsync(
            ConcurrentDictionary<int, object?> results, ConcurrentQueue<int> completionOrder, IWorkflowFoundry foundry)
        {
            var failures = new List<Exception>();
            foreach (var index in completionOrder.ToArray().Reverse())
            {
                try
                {
                    await _operations[index].RestoreAsync(results[index], foundry, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) { failures.Add(ex); }
            }
            if (failures.Count > 0) throw new AggregateException("ForEach child compensation failed.", failures);
        }

        /// <inheritdoc />
        public override async Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(ForEachWorkflowOperation));
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));

            // Use operation-specific concurrency setting (from constructor)
            var effectiveMaxConcurrency = _maxConcurrency;

            var workflowId = foundry.CurrentWorkflow?.Id ?? Guid.Empty;
            var workflowName = foundry.CurrentWorkflow?.Name ?? FoundryPropertyKeys.UnknownValue;

            foundry.Logger.LogInformation(
                "Starting restoration for ForEach operation {OperationName} in workflow {WorkflowName} ({WorkflowId})",
                Name, workflowName, workflowId);

            // Extract individual results for restoration
            var individualResults = ExtractIndividualResults(outputData);

            if (effectiveMaxConcurrency.HasValue)
            {
                // Restore with throttling
                using var semaphore = new SemaphoreSlim(effectiveMaxConcurrency.Value, effectiveMaxConcurrency.Value);
                var tasks = _operations.Select((op, index) =>
                    RestoreOperationWithThrottlingAsync(op, GetResultForIndex(individualResults, index), foundry, semaphore, cancellationToken)).ToArray();

                await AwaitChildRestoresAsync(tasks).ConfigureAwait(false);
            }
            else
            {
                // Restore without throttling
                var tasks = _operations.Select((op, index) =>
                    RestoreOperationAsync(op, GetResultForIndex(individualResults, index), foundry, cancellationToken)).ToArray();

                await AwaitChildRestoresAsync(tasks).ConfigureAwait(false);
            }

            foundry.Logger.LogInformation(
                "Completed restoration for ForEach operation {OperationName} in workflow {WorkflowName} ({WorkflowId})",
                Name, workflowName, workflowId);
        }

        /// <summary>
        /// Awaits every child restore and surfaces all failures together, instead of letting
        /// <see cref="Task.WhenAll(Task[])"/> rethrow only the first one.
        /// </summary>
        private async Task AwaitChildRestoresAsync(Task[] tasks)
        {
            try
            {
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not WorkflowPausedException)
            {
                var failures = new List<Exception>();
                foreach (var task in tasks)
                {
                    if (task.IsFaulted && task.Exception != null)
                    {
                        failures.AddRange(task.Exception.InnerExceptions);
                    }
                }

                if (failures.Count == 0)
                {
                    failures.Add(ex);
                }

                throw new AggregateException(
                    string.Format(
                        "ForEach operation '{0}' failed to restore {1} child operation(s).",
                        Name,
                        failures.Count),
                    failures);
            }
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (_disposed)
                return;

            if (disposing)
            {
                foreach (var operation in _operations)
                {
                    try
                    {
                        operation?.Dispose();
                    }
                    catch (Exception)
                    {
                        // Intentionally swallowed: disposal exceptions must not propagate
                        // to prevent cascading failures during cleanup.
                    }
                }

                _operations.Clear();
            }

            _disposed = true;
            base.Dispose(disposing);
        }

        /// <summary>
        /// Awaits all child operations. When children fail, every failure is observed and
        /// surfaced together, wrapped in a <see cref="WorkflowOperationException"/> carrying this
        /// operation's context — instead of only the first exception that
        /// <see cref="Task.WhenAll(System.Threading.Tasks.Task[])"/> rethrows. Cancellation and
        /// pause still propagate unwrapped as control flow.
        /// </summary>
        private async Task<object?[]> ExecuteChildrenAsync(Task<object?>[] tasks, IWorkflowFoundry foundry)
        {
            try
            {
                return await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not WorkflowPausedException)
            {
                var failures = new List<Exception>();
                foreach (var task in tasks)
                {
                    if (task.IsFaulted && task.Exception != null)
                    {
                        failures.AddRange(task.Exception.InnerExceptions);
                    }
                }

                if (failures.Count == 0)
                {
                    failures.Add(ex);
                }

                var message = string.Format(
                    "ForEach operation '{0}' failed: {1} child operation(s) failed.",
                    Name,
                    failures.Count);
                throw new WorkflowOperationException(
                    message,
                    failures.Count == 1 ? failures[0] : new AggregateException(failures),
                    foundry.ExecutionId,
                    foundry.CurrentWorkflow?.Id,
                    Name,
                    Id);
            }
        }

        private async Task<object?> ForgeOperationAsync(IWorkflowOperation operation, object? inputData, object? splitInputCache, int index, IWorkflowFoundry foundry, CancellationToken cancellationToken)
        {
            var operationInput = GetInputForOperation(inputData, splitInputCache, index);
            return await operation.ForgeAsync(operationInput, foundry, cancellationToken).ConfigureAwait(false);
        }

        private static async Task RestoreOperationAsync(IWorkflowOperation operation, object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken)
        {
            await operation.RestoreAsync(outputData, foundry, cancellationToken).ConfigureAwait(false);
        }

        private static async Task RestoreOperationWithThrottlingAsync(IWorkflowOperation operation, object? outputData, IWorkflowFoundry foundry, SemaphoreSlim semaphore, CancellationToken cancellationToken)
        {
            await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await RestoreOperationAsync(operation, outputData, foundry, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                semaphore.Release();
            }
        }

        private object? GetInputForOperation(object? inputData, object? splitInputCache, int index) => _dataStrategy switch
        {
            ForEachDataStrategy.SharedInput => inputData,
            ForEachDataStrategy.SplitInput => ExtractDataForIndex(inputData, splitInputCache, index),
            ForEachDataStrategy.NoInput => null,
            _ => throw new InvalidOperationException($"Unsupported ForEach data strategy: {_dataStrategy}")
        };

        private object? CreateSplitInputCache(object? inputData)
        {
            if (_dataStrategy != ForEachDataStrategy.SplitInput || inputData == null)
                return null;

            if (inputData is Array or IList or string)
                return null;

            if (inputData is IEnumerable enumerable)
                return enumerable.Cast<object>().ToList();

            return null;
        }

        private object? CombineResults(object?[] results)
        {
            return new ForEachResults
            {
                Results = results,
                TotalResults = results.Length,
                Timestamp = _timeProvider.UtcNow
            };
        }

        private static object?[] ExtractIndividualResults(object? outputData)
        {
            if (outputData is ForEachResults forEachResults)
                return forEachResults.Results;

            if (outputData is object[] array)
                return array;

            return new object?[] { outputData };
        }

        private static object? GetResultForIndex(object?[] results, int index)
        {
            return index < results.Length ? results[index] : null;
        }

        private static object? ExtractDataForIndex(object? inputData, object? splitInputCache, int index)
        {
            if (inputData == null)
                return null;

            if (splitInputCache is IList cachedList)
                return index < cachedList.Count ? cachedList[index] : null;

            // Handle array types
            if (inputData is Array array && index < array.Length)
                return array.GetValue(index);

            // Handle generic lists
            if (inputData is IList list && index < list.Count)
                return list[index];

            // If it's not a collection, return the input for all operations
            return inputData;
        }

        /// <summary>
        /// Creates a ForEach operation where all operations share the same input data.
        /// </summary>
        /// <param name="operations">The operations to execute.</param>
        /// <param name="timeout">Optional timeout for the entire operation.</param>
        /// <param name="maxConcurrency">Optional maximum number of concurrent operations.</param>
        /// <param name="name">Optional name for the operation.</param>
        /// <returns>A new ForEach operation instance.</returns>
        public static ForEachWorkflowOperation CreateSharedInput(
            IEnumerable<IWorkflowOperation> operations,
            TimeSpan? timeout = null,
            int? maxConcurrency = null,
            string? name = null)
        {
            return new ForEachWorkflowOperation(operations, timeout, ForEachDataStrategy.SharedInput, maxConcurrency, name);
        }

        /// <summary>
        /// Creates a ForEach operation where input data is split among operations.
        /// </summary>
        /// <param name="operations">The operations to execute.</param>
        /// <param name="timeout">Optional timeout for the entire operation.</param>
        /// <param name="maxConcurrency">Optional maximum number of concurrent operations.</param>
        /// <param name="name">Optional name for the operation.</param>
        /// <returns>A new ForEach operation instance.</returns>
        public static ForEachWorkflowOperation CreateSplitInput(
            IEnumerable<IWorkflowOperation> operations,
            TimeSpan? timeout = null,
            int? maxConcurrency = null,
            string? name = null)
        {
            return new ForEachWorkflowOperation(operations, timeout, ForEachDataStrategy.SplitInput, maxConcurrency, name);
        }

        /// <summary>
        /// Creates a ForEach operation where operations receive no input data.
        /// </summary>
        /// <param name="operations">The operations to execute.</param>
        /// <param name="timeout">Optional timeout for the entire operation.</param>
        /// <param name="maxConcurrency">Optional maximum number of concurrent operations.</param>
        /// <param name="name">Optional name for the operation.</param>
        /// <returns>A new ForEach operation instance.</returns>
        public static ForEachWorkflowOperation CreateNoInput(
            IEnumerable<IWorkflowOperation> operations,
            TimeSpan? timeout = null,
            int? maxConcurrency = null,
            string? name = null)
        {
            return new ForEachWorkflowOperation(operations, timeout, ForEachDataStrategy.NoInput, maxConcurrency, name);
        }

        /// <summary>
        /// Creates a ForEach operation from a params array of child operations.
        /// </summary>
        /// <param name="operations">The operations to execute.</param>
        /// <returns>A new ForEach operation instance.</returns>
        public static ForEachWorkflowOperation Create(params IWorkflowOperation[] operations)
        {
            return new ForEachWorkflowOperation(operations);
        }

        /// <summary>
        /// Creates a ForEach operation with concurrency throttling.
        /// </summary>
        /// <param name="operations">The operations to execute.</param>
        /// <param name="maxConcurrency">Maximum number of concurrent operations.</param>
        /// <param name="timeout">Optional timeout for the entire operation.</param>
        /// <returns>A new ForEach operation instance.</returns>
        public static ForEachWorkflowOperation CreateWithThrottling(
            IEnumerable<IWorkflowOperation> operations,
            int maxConcurrency,
            TimeSpan? timeout = null)
        {
            return new ForEachWorkflowOperation(operations, timeout, ForEachDataStrategy.SharedInput, maxConcurrency);
        }
    }
}
