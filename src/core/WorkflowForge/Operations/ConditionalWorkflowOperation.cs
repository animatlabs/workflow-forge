using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Exceptions;

namespace WorkflowForge.Operations
{
    /// <summary>
    /// Executes different operations based on a condition evaluation with data flow support.
    /// The orchestrator controls data flow and this operation routes it based on conditions.
    /// </summary>
    public sealed class ConditionalWorkflowOperation : WorkflowOperationBase
    {
        private readonly Func<object?, IWorkflowFoundry, CancellationToken, Task<bool>> _condition;
        private readonly IWorkflowOperation _trueOperation;
        private readonly IWorkflowOperation? _falseOperation;
        // Keyed by the foundry instance (weakly): a shared instance forged on many foundries must
        // not accumulate per-run entries forever — each entry dies with its foundry.
        private ConditionalWeakTable<IWorkflowFoundry, object> _conditionResultsByFoundry = new();
        private volatile bool _disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="ConditionalWorkflowOperation"/> class.
        /// </summary>
        /// <param name="condition">The condition to evaluate. Receives input data for evaluation.</param>
        /// <param name="trueOperation">The operation to execute if the condition is true.</param>
        /// <param name="falseOperation">The optional operation to execute if the condition is false.</param>
        /// <param name="name">Optional name for the operation.</param>
        /// <param name="id">Optional operation ID.</param>
        public ConditionalWorkflowOperation(
            Func<object?, IWorkflowFoundry, CancellationToken, Task<bool>> condition,
            IWorkflowOperation trueOperation,
            IWorkflowOperation? falseOperation = null,
            string? name = null,
            Guid? id = null)
        {
            _condition = condition ?? throw new ArgumentNullException(nameof(condition));
            _trueOperation = trueOperation ?? throw new ArgumentNullException(nameof(trueOperation));
            _falseOperation = falseOperation;

            Id = id ?? Guid.NewGuid();
            Name = name ?? "ConditionalOperation";
        }

        /// <summary>
        /// Initializes with a simple condition that doesn't use input data.
        /// </summary>
        /// <param name="condition">The simple condition to evaluate.</param>
        /// <param name="trueOperation">The operation to execute if the condition is true.</param>
        /// <param name="falseOperation">The optional operation to execute if the condition is false.</param>
        /// <param name="name">Optional name for the operation.</param>
        /// <param name="id">Optional operation ID.</param>
        public ConditionalWorkflowOperation(
            Func<IWorkflowFoundry, CancellationToken, Task<bool>> condition,
            IWorkflowOperation trueOperation,
            IWorkflowOperation? falseOperation = null,
            string? name = null,
            Guid? id = null)
        {
            if (condition == null)
                throw new ArgumentNullException(nameof(condition));

            _condition = (inputData, foundry, cancellationToken) => condition(foundry, cancellationToken);
            _trueOperation = trueOperation ?? throw new ArgumentNullException(nameof(trueOperation));
            _falseOperation = falseOperation;

            Id = id ?? Guid.NewGuid();
            Name = name ?? "ConditionalOperation";
        }

        /// <summary>
        /// Initializes with a synchronous condition.
        /// </summary>
        /// <param name="condition">The synchronous condition to evaluate.</param>
        /// <param name="trueOperation">The operation to execute if the condition is true.</param>
        /// <param name="falseOperation">The optional operation to execute if the condition is false.</param>
        /// <param name="name">Optional name for the operation.</param>
        /// <param name="id">Optional operation ID.</param>
        public ConditionalWorkflowOperation(
            Func<object?, IWorkflowFoundry, bool> condition,
            IWorkflowOperation trueOperation,
            IWorkflowOperation? falseOperation = null,
            string? name = null,
            Guid? id = null)
        {
            if (condition == null)
                throw new ArgumentNullException(nameof(condition));

            _condition = (inputData, foundry, cancellationToken) => Task.FromResult(condition(inputData, foundry));
            _trueOperation = trueOperation ?? throw new ArgumentNullException(nameof(trueOperation));
            _falseOperation = falseOperation;

            Id = id ?? Guid.NewGuid();
            Name = name ?? "ConditionalOperation";
        }

        /// <inheritdoc />
        public override Guid Id { get; }

        /// <inheritdoc />
        public override string Name { get; }

        /// <inheritdoc />
        protected override async Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(ConditionalWorkflowOperation));
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));

            try
            {
                // Evaluate condition with input data. The branch decision is captured per foundry,
                // so a shared instance forged on several foundries restores the branch each run took.
                var conditionResult = await _condition(inputData, foundry, cancellationToken).ConfigureAwait(false);
                _conditionResultsByFoundry.Remove(foundry);
                _conditionResultsByFoundry.Add(foundry, conditionResult);
                foundry.Properties[GetBranchPropertyKey()] = conditionResult;

                if (conditionResult)
                {
                    return await _trueOperation.ForgeAsync(inputData, foundry, cancellationToken).ConfigureAwait(false);
                }
                else if (_falseOperation != null)
                {
                    return await _falseOperation.ForgeAsync(inputData, foundry, cancellationToken).ConfigureAwait(false);
                }

                return null; // No false operation, return null
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not WorkflowPausedException)
            {
                throw new WorkflowOperationException(
                    $"Conditional operation '{Name}' failed during execution.",
                    ex,
                    foundry.ExecutionId,
                    foundry.CurrentWorkflow?.Id,
                    Name,
                    Id);
            }
        }

        /// <inheritdoc />
        public override async Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(ConditionalWorkflowOperation));
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));

            // Restore the branch this execution actually forged. When the foundry never forged
            // this operation (e.g. restore without a prior forge), no decision is recorded and
            // the false branch is the safe default.
            var hasStoredResult = _conditionResultsByFoundry.TryGetValue(foundry, out var storedResult)
                && storedResult is bool;
            if (!hasStoredResult && foundry.Properties.TryGetValue(GetBranchPropertyKey(), out var persistedResult)
                && persistedResult is bool persistedBranch)
            {
                storedResult = persistedBranch;
                hasStoredResult = true;
            }

            if (hasStoredResult && storedResult is bool conditionResult && conditionResult)
            {
                await _trueOperation.RestoreAsync(outputData, foundry, cancellationToken).ConfigureAwait(false);
            }
            else if (_falseOperation != null)
            {
                await _falseOperation.RestoreAsync(outputData, foundry, cancellationToken).ConfigureAwait(false);
            }
        }

        private string GetBranchPropertyKey() => $"WorkflowForge.Conditional.{Id:N}.Branch";

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (_disposed)
                return;

            if (disposing)
            {
                try
                {
                    _trueOperation?.Dispose();
                }
                catch (Exception)
                {
                    // Intentionally swallowed: disposal exceptions must not propagate
                    // to prevent cascading failures during cleanup.
                }

                try
                {
                    _falseOperation?.Dispose();
                }
                catch (Exception)
                {
                    // Intentionally swallowed: disposal exceptions must not propagate
                    // to prevent cascading failures during cleanup.
                }

                _conditionResultsByFoundry = new ConditionalWeakTable<IWorkflowFoundry, object>();
            }

            _disposed = true;
            base.Dispose(disposing);
        }

        /// <summary>
        /// Creates a conditional operation with data-aware condition.
        /// </summary>
        /// <param name="condition">The condition that receives input data for evaluation.</param>
        /// <param name="trueOperation">The operation to execute when condition is true.</param>
        /// <param name="falseOperation">The optional operation to execute when condition is false.</param>
        /// <param name="name">Optional name for the operation.</param>
        /// <returns>A new conditional operation instance.</returns>
        public static ConditionalWorkflowOperation CreateDataAware(
            Func<object?, IWorkflowFoundry, CancellationToken, Task<bool>> condition,
            IWorkflowOperation trueOperation,
            IWorkflowOperation? falseOperation = null,
            string? name = null)
        {
            return new ConditionalWorkflowOperation(condition, trueOperation, falseOperation, name);
        }

        /// <summary>
        /// Creates a conditional operation with typed input data.
        /// </summary>
        /// <typeparam name="T">The type of input data.</typeparam>
        /// <param name="condition">The typed condition function.</param>
        /// <param name="trueOperation">The operation to execute when condition is true.</param>
        /// <param name="falseOperation">The optional operation to execute when condition is false.</param>
        /// <param name="name">Optional name for the operation.</param>
        /// <returns>A new conditional operation instance.</returns>
        public static ConditionalWorkflowOperation CreateTyped<T>(
            Func<T, IWorkflowFoundry, CancellationToken, Task<bool>> condition,
            IWorkflowOperation trueOperation,
            IWorkflowOperation? falseOperation = null,
            string? name = null)
        {
            return new ConditionalWorkflowOperation(
                async (inputData, foundry, cancellationToken) =>
                {
                    if (inputData is not T typedInput)
                    {
                        throw new WorkflowOperationException(
                            $"Conditional operation '{name ?? "ConditionalOperation"}' expects input of type {typeof(T).Name} but received {inputData?.GetType().Name ?? "null"}.");
                    }

                    return await condition(typedInput, foundry, cancellationToken).ConfigureAwait(false);
                },
                trueOperation,
                falseOperation,
                name);
        }

        /// <summary>
        /// Creates a conditional operation using a synchronous foundry-only predicate.
        /// </summary>
        /// <param name="condition">The simple condition to evaluate.</param>
        /// <param name="trueOperation">The operation to execute when condition is true.</param>
        /// <param name="falseOperation">The optional operation to execute when condition is false.</param>
        /// <param name="name">Optional name for the operation.</param>
        /// <returns>A new conditional operation instance.</returns>
        public static ConditionalWorkflowOperation Create(
            Func<IWorkflowFoundry, bool> condition,
            IWorkflowOperation trueOperation,
            IWorkflowOperation? falseOperation = null,
            string? name = null)
        {
            return new ConditionalWorkflowOperation(
                (inputData, foundry, cancellationToken) => Task.FromResult(condition(foundry)),
                trueOperation,
                falseOperation,
                name);
        }
    }
}
