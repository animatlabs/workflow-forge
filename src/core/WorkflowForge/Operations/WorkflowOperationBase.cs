using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;

namespace WorkflowForge.Operations
{
    /// <summary>
    /// Base class for untyped workflow operations providing default behaviors (ID, restore guard, disposal).
    /// Includes lifecycle hooks for before/after execution without requiring middleware.
    /// </summary>
    public abstract class WorkflowOperationBase : IWorkflowOperation
    {
        /// <inheritdoc />
        public virtual Guid Id { get; } = Guid.NewGuid();

        /// <inheritdoc />
        public abstract string Name { get; }

        /// <summary>
        /// Called before the operation executes. Override to add setup/initialization logic.
        /// </summary>
        /// <param name="inputData">The input data for the operation.</param>
        /// <param name="foundry">The workflow foundry providing context and services.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        protected virtual Task OnBeforeExecuteAsync(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        /// <summary>
        /// Called after the operation executes successfully. Override to add cleanup/finalization logic.
        /// </summary>
        /// <param name="inputData">The input data that was passed to the operation.</param>
        /// <param name="outputData">The output data produced by the operation.</param>
        /// <param name="foundry">The workflow foundry providing context and services.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        protected virtual Task OnAfterExecuteAsync(object? inputData, object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        /// <summary>
        /// Core operation logic. Implement this method with your operation's business logic.
        /// This is called between OnBeforeExecuteAsync and OnAfterExecuteAsync.
        /// </summary>
        /// <param name="inputData">The input data for the operation.</param>
        /// <param name="foundry">The workflow foundry providing context and services.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The output data from the operation.</returns>
        protected abstract Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default);

        /// <inheritdoc />
        /// <remarks>
        /// This method orchestrates the lifecycle hooks and core execution:
        /// 1. Calls OnBeforeExecuteAsync
        /// 2. Calls ForgeAsyncCore (your operation logic)
        /// 3. Calls OnAfterExecuteAsync
        /// </remarks>
        public async Task<object?> ForgeAsync(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));
            await OnBeforeExecuteAsync(inputData, foundry, cancellationToken).ConfigureAwait(false);
            var result = await ForgeAsyncCore(inputData, foundry, cancellationToken).ConfigureAwait(false);
            await OnAfterExecuteAsync(inputData, result, foundry, cancellationToken).ConfigureAwait(false);
            return result;
        }

        /// <inheritdoc />
        /// <remarks>
        /// The base implementation is a no-op. Override this method in your operation
        /// to provide compensation/rollback logic. Operations that don't override this
        /// are safely skipped during compensation.
        /// </remarks>
        public virtual Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        /// <summary>
        /// Releases managed resources. Override in derived classes to dispose of owned resources.
        /// </summary>
        /// <param name="disposing">True if called from <see cref="Dispose()"/>, false if from a finalizer.</param>
        protected virtual void Dispose(bool disposing)
        {
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Dispose(disposing: true);
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>
    /// Base class for typed workflow operations providing automatic type conversion for the untyped interface.
    /// Includes lifecycle hooks for before/after execution without requiring middleware.
    /// </summary>
    /// <typeparam name="TInput">The type of input data this operation expects.</typeparam>
    /// <typeparam name="TOutput">The type of output data this operation produces.</typeparam>
    public abstract class WorkflowOperationBase<TInput, TOutput> : WorkflowOperationBase, IWorkflowOperation<TInput, TOutput>
    {
        /// <summary>
        /// Strongly-typed core operation logic.
        /// This is the main method you should override in your custom operations.
        /// </summary>
        /// <param name="inputData">The typed input data.</param>
        /// <param name="foundry">The workflow foundry providing context and services.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The typed output data.</returns>
        protected abstract Task<TOutput> ForgeAsyncCore(TInput inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default);

        /// <summary>
        /// Executes the typed operation with lifecycle hooks.
        /// </summary>
        /// <param name="inputData">The typed input data.</param>
        /// <param name="foundry">The workflow foundry providing context and services.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The typed output data.</returns>
        public async Task<TOutput> ForgeAsync(TInput inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));
            await OnBeforeExecuteAsync(inputData, foundry, cancellationToken).ConfigureAwait(false);
            var result = await ForgeAsyncCore(inputData, foundry, cancellationToken).ConfigureAwait(false);
            await OnAfterExecuteAsync(inputData, result, foundry, cancellationToken).ConfigureAwait(false);
            return result;
        }

        /// <summary>
        /// Implements the untyped interface by casting to/from the typed interface.
        /// DO NOT OVERRIDE THIS METHOD - it handles type conversion automatically.
        /// </summary>
        protected override sealed async Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            // Handle type conversion and validation
            TInput typedInput;

            if (typeof(TInput) == typeof(object) || inputData is TInput)
            {
                typedInput = (TInput)inputData!;
            }
            else if (inputData == null && (!typeof(TInput).IsValueType || Nullable.GetUnderlyingType(typeof(TInput)) != null))
            {
                // Null is a representable value for nullable value types (e.g. int?), so a null
                // input is accepted as the null value instead of failing type validation.
                typedInput = default(TInput)!;
            }
            else
            {
                throw new InvalidOperationException(
                    $"Operation '{Name}' expects input of type {typeof(TInput).Name} but received {inputData?.GetType().Name ?? FoundryPropertyKeys.NullDisplayValue}.");
            }

            // Call the typed ForgeAsync which includes typed hooks
            var result = await ForgeAsync(typedInput, foundry, cancellationToken).ConfigureAwait(false);
            return result;
        }

        /// <summary>
        /// Called before the operation executes with typed input. Override to add setup/initialization logic.
        /// </summary>
        /// <param name="inputData">The typed input data for the operation.</param>
        /// <param name="foundry">The workflow foundry providing context and services.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        protected virtual Task OnBeforeExecuteAsync(TInput inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        /// <summary>
        /// Overrides base hooks to prevent double-calling when typed hooks are used.
        /// </summary>
        protected override Task OnBeforeExecuteAsync(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.CompletedTask; // Typed hooks are called in typed ForgeAsync

        /// <summary>
        /// Called after the operation executes successfully with typed data. Override to add cleanup/finalization logic.
        /// </summary>
        /// <param name="inputData">The typed input data that was passed to the operation.</param>
        /// <param name="outputData">The typed output data produced by the operation.</param>
        /// <param name="foundry">The workflow foundry providing context and services.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task representing the asynchronous operation.</returns>
        protected virtual Task OnAfterExecuteAsync(TInput inputData, TOutput outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        /// <summary>
        /// Overrides base hooks to prevent double-calling when typed hooks are used.
        /// </summary>
        protected override Task OnAfterExecuteAsync(object? inputData, object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.CompletedTask; // Typed hooks are called in typed ForgeAsync

        /// <summary>
        /// Strongly-typed restoration logic.
        /// Override this method if your operation supports restoration/rollback.
        /// </summary>
        /// <param name="outputData">The typed output data to restore.</param>
        /// <param name="foundry">The workflow foundry providing context and services.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task representing the restoration operation.</returns>
        public virtual Task RestoreAsync(TOutput outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        /// <summary>
        /// Implements the untyped restoration interface.
        /// DO NOT OVERRIDE THIS METHOD - it handles type conversion automatically.
        /// </summary>
        public override sealed async Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            // Handle type conversion for output data
            TOutput typedOutput;

            if (typeof(TOutput) == typeof(object) || outputData is TOutput)
            {
                typedOutput = (TOutput)outputData!;
            }
            else if (outputData == null && (!typeof(TOutput).IsValueType || Nullable.GetUnderlyingType(typeof(TOutput)) != null))
            {
                // Null is a representable value for nullable value types (e.g. int?), so a null
                // output is accepted as the null value instead of failing type validation.
                typedOutput = default(TOutput)!;
            }
            else
            {
                throw new InvalidOperationException(
                    $"Operation '{Name}' expects output of type {typeof(TOutput).Name} for restoration but received {outputData?.GetType().Name ?? FoundryPropertyKeys.NullDisplayValue}.");
            }

            await RestoreAsync(typedOutput, foundry, cancellationToken).ConfigureAwait(false);
        }
    }
}
