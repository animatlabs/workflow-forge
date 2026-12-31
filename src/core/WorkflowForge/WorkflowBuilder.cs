using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Operations;

namespace WorkflowForge
{
    /// <summary>
    /// Fluent builder for constructing workflow definitions.
    /// Provides a clean API for configuring workflow properties and operations.
    /// </summary>
    public sealed class WorkflowBuilder
    {
        private readonly List<IWorkflowOperation> _operations = new();
        private ReadOnlyCollection<IWorkflowOperation>? _cachedOperations;
        private readonly IServiceProvider? _serviceProvider;
        private readonly HashSet<IWorkflowOperation> _diOwnedOperations = new();
        private bool _built;

        private string? _name;
        private string? _description;
        private string _version;

        // Internal properties for testing via InternalsVisibleTo
        internal IServiceProvider? ServiceProvider => _serviceProvider;

        internal string? Name => _name;
        internal string? Description => _description;
        internal string Version => _version;
        internal IReadOnlyList<IWorkflowOperation> Operations => _cachedOperations ??= new ReadOnlyCollection<IWorkflowOperation>(_operations);

        /// <summary>
        /// Initializes a new instance of the WorkflowBuilder class.
        /// </summary>
        /// <param name="serviceProvider">Optional service provider for dependency injection.</param>
        internal WorkflowBuilder(IServiceProvider? serviceProvider = null)
        {
            _serviceProvider = serviceProvider;
            _version = "1.0.0";
        }

        /// <summary>
        /// Initializes a new instance of the WorkflowBuilder class with a specified name.
        /// </summary>
        /// <param name="name">The name of the workflow.</param>
        /// <param name="serviceProvider">Optional service provider for dependency injection.</param>
        /// <exception cref="ArgumentException">Thrown when name is null, empty, or whitespace.</exception>
        internal WorkflowBuilder(string name, IServiceProvider? serviceProvider = null)
            : this(serviceProvider)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Workflow name cannot be null, empty, or whitespace.", nameof(name));

            _name = name;
        }

        /// <summary>
        /// Sets the name of the workflow.
        /// This is a human-readable identifier for the workflow instance.
        /// </summary>
        /// <param name="name">The workflow name. Cannot be null, empty, or whitespace.</param>
        /// <returns>The current WorkflowBuilder instance for method chaining.</returns>
        /// <exception cref="ArgumentException">Thrown when name is null, empty, or whitespace.</exception>
        public WorkflowBuilder WithName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Workflow name cannot be null, empty, or whitespace.", nameof(name));

            _name = name;
            return this;
        }

        /// <summary>
        /// Sets an optional description for the workflow.
        /// This provides additional context about the workflow's purpose.
        /// </summary>
        /// <param name="description">The workflow description. Can be null.</param>
        /// <returns>The current WorkflowBuilder instance for method chaining.</returns>
        public WorkflowBuilder WithDescription(string? description)
        {
            _description = description;
            return this;
        }

        /// <summary>
        /// Sets the version of the workflow.
        /// This helps with workflow versioning and change management.
        /// </summary>
        /// <param name="version">The workflow version. Cannot be null, empty, or whitespace.</param>
        /// <returns>The current WorkflowBuilder instance for method chaining.</returns>
        /// <exception cref="ArgumentException">Thrown when version is null, empty, or whitespace.</exception>
        public WorkflowBuilder WithVersion(string version)
        {
            if (string.IsNullOrWhiteSpace(version))
                throw new ArgumentException("Version cannot be null, empty, or whitespace.", nameof(version));

            _version = version;
            return this;
        }

        /// <summary>
        /// Adds a workflow operation to the execution sequence.
        /// Operations are executed in the order they are added.
        /// </summary>
        /// <param name="operation">The operation to add. Cannot be null.</param>
        /// <returns>The current WorkflowBuilder instance for method chaining.</returns>
        /// <exception cref="ArgumentNullException">Thrown when operation is null.</exception>
        public WorkflowBuilder AddOperation(IWorkflowOperation operation)
        {
            if (operation == null)
                throw new ArgumentNullException(nameof(operation));

            _operations.Add(operation);
            _cachedOperations = null;
            return this;
        }

        /// <summary>
        /// Adds an inline synchronous operation to the workflow.
        /// This provides a quick way to add simple operations without creating separate classes.
        /// Note: Synchronous operations will be wrapped to run asynchronously.
        /// </summary>
        /// <param name="name">The name of the operation for identification purposes.</param>
        /// <param name="action">The synchronous action to execute. Receives the workflow foundry.</param>
        /// <param name="restoreAction">Optional synchronous restoration action for compensation.</param>
        /// <returns>The current WorkflowBuilder instance for method chaining.</returns>
        /// <exception cref="ArgumentException">Thrown when name is null, empty, or whitespace.</exception>
        /// <exception cref="ArgumentNullException">Thrown when action is null.</exception>
        public WorkflowBuilder AddOperation(string name, Action<IWorkflowFoundry> action, Action<IWorkflowFoundry>? restoreAction = null)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Operation name cannot be null, empty, or whitespace.", nameof(name));

            if (action == null)
                throw new ArgumentNullException(nameof(action));

            // Adapt to ActionWorkflowOperation signature (object?, IWorkflowFoundry, CancellationToken, Task)
            var asyncAction = new Func<object?, IWorkflowFoundry, CancellationToken, Task>((input, foundry, _) =>
            {
                action(foundry);
                return Task.CompletedTask;
            });

            Func<object?, IWorkflowFoundry, CancellationToken, Task>? adaptedRestore = restoreAction != null
                ? (output, foundry, _) =>
                {
                    restoreAction(foundry);
                    return Task.CompletedTask;
                }
            : null;

            var operation = new ActionWorkflowOperation(name, asyncAction, adaptedRestore);
            return AddOperation(operation);
        }

        /// <summary>
        /// Adds an inline asynchronous operation to the workflow.
        /// This provides a quick way to add simple operations without creating separate classes.
        /// </summary>
        /// <param name="name">The name of the operation for identification purposes.</param>
        /// <param name="action">The asynchronous action to execute. Receives the workflow foundry and cancellation token.</param>
        /// <param name="restoreAction">Optional asynchronous restoration action for compensation.</param>
        /// <returns>The current WorkflowBuilder instance for method chaining.</returns>
        /// <exception cref="ArgumentException">Thrown when name is null, empty, or whitespace.</exception>
        /// <exception cref="ArgumentNullException">Thrown when action is null.</exception>
        public WorkflowBuilder AddOperation(string name, Func<IWorkflowFoundry, CancellationToken, Task> action, Func<IWorkflowFoundry, CancellationToken, Task>? restoreAction = null)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Operation name cannot be null, empty, or whitespace.", nameof(name));

            if (action == null)
                throw new ArgumentNullException(nameof(action));

            // Adapt to ActionWorkflowOperation signature (object?, IWorkflowFoundry, CancellationToken, Task)
            var adaptedAction = new Func<object?, IWorkflowFoundry, CancellationToken, Task>((input, foundry, token) =>
                action(foundry, token));

            Func<object?, IWorkflowFoundry, CancellationToken, Task>? adaptedRestore = restoreAction != null
                ? (output, foundry, token) => restoreAction(foundry, token)
                : null;

            var operation = new ActionWorkflowOperation(name, adaptedAction, adaptedRestore);
            return AddOperation(operation);
        }

        /// <summary>
        /// Adds a workflow operation by type using dependency injection.
        /// The operation is resolved from the service provider eagerly, when it is added to the
        /// builder: the resolved instance (and its fixed <see cref="IWorkflowOperation.Id"/>) is
        /// frozen into the built workflow and shared by every execution of it. Register the
        /// operation as transient and call this method per run if a fresh instance per execution
        /// is required.
        /// </summary>
        /// <typeparam name="T">The type of operation to add. Must implement IWorkflowOperation.</typeparam>
        /// <returns>The current WorkflowBuilder instance for method chaining.</returns>
        /// <exception cref="InvalidOperationException">Thrown when no service provider is available.</exception>
        public WorkflowBuilder AddOperation<T>() where T : class, IWorkflowOperation
        {
            if (_serviceProvider == null)
                throw new InvalidOperationException("Service provider is required for dependency injection operations.");

            var operation = (IWorkflowOperation)_serviceProvider.GetService(typeof(T))
                ?? throw new InvalidOperationException($"Unable to resolve operation of type {typeof(T).Name} from service provider.");

            _diOwnedOperations.Add(operation);
            return AddOperation(operation);
        }

        /// <summary>
        /// Adds multiple workflow operations to the execution sequence.
        /// Operations are executed in the order they are provided.
        /// </summary>
        /// <param name="operations">The operations to add. Cannot be null.</param>
        /// <returns>The current WorkflowBuilder instance for method chaining.</returns>
        /// <exception cref="ArgumentNullException">Thrown when operations is null.</exception>
        public WorkflowBuilder AddOperations(params IWorkflowOperation[] operations)
        {
            if (operations == null)
                throw new ArgumentNullException(nameof(operations));

            foreach (var op in operations)
                AddOperation(op);

            return this;
        }

        /// <summary>
        /// Adds multiple workflow operations to the execution sequence.
        /// Operations are executed in the order they are provided.
        /// </summary>
        /// <param name="operations">The operations to add. Cannot be null.</param>
        /// <returns>The current WorkflowBuilder instance for method chaining.</returns>
        /// <exception cref="ArgumentNullException">Thrown when operations is null.</exception>
        public WorkflowBuilder AddOperations(IEnumerable<IWorkflowOperation> operations)
        {
            if (operations == null)
                throw new ArgumentNullException(nameof(operations));

            foreach (var op in operations)
                AddOperation(op);

            return this;
        }

        /// <summary>
        /// Adds multiple operations to be executed in parallel.
        /// All operations receive the same input data (shared input strategy).
        /// </summary>
        /// <param name="operations">The operations to execute in parallel. Cannot be null or empty.</param>
        /// <returns>The current WorkflowBuilder instance for method chaining.</returns>
        /// <exception cref="ArgumentNullException">Thrown when operations is null.</exception>
        /// <exception cref="ArgumentException">Thrown when operations is empty.</exception>
        public WorkflowBuilder AddParallelOperations(params IWorkflowOperation[] operations)
        {
            if (operations == null)
                throw new ArgumentNullException(nameof(operations));

            if (operations.Length == 0)
                throw new ArgumentException("At least one operation must be provided.", nameof(operations));

            return AddOperation(ForEachWorkflowOperation.CreateSharedInput(operations));
        }

        /// <summary>
        /// Adds multiple operations to be executed in parallel with configurable concurrency.
        /// All operations receive the same input data (shared input strategy).
        /// </summary>
        /// <param name="operations">The operations to execute in parallel. Cannot be null or empty.</param>
        /// <param name="maxConcurrency">Optional maximum number of concurrent operations.</param>
        /// <param name="timeout">Optional timeout for the entire parallel execution.</param>
        /// <param name="name">Optional name for the parallel operation group.</param>
        /// <returns>The current WorkflowBuilder instance for method chaining.</returns>
        /// <exception cref="ArgumentNullException">Thrown when operations is null.</exception>
        /// <exception cref="ArgumentException">Thrown when operations is empty.</exception>
        public WorkflowBuilder AddParallelOperations(
            IEnumerable<IWorkflowOperation> operations,
            int? maxConcurrency = null,
            TimeSpan? timeout = null,
            string? name = null)
        {
            if (operations == null)
                throw new ArgumentNullException(nameof(operations));

            var operationsList = operations.ToList();
            if (operationsList.Count == 0)
                throw new ArgumentException("At least one operation must be provided.", nameof(operations));

            return AddOperation(ForEachWorkflowOperation.CreateSharedInput(operationsList, timeout, maxConcurrency, name));
        }

        /// <summary>
        /// Builds the configured workflow.
        /// </summary>
        /// <returns>A workflow instance ready for execution.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the workflow configuration is invalid.</exception>
        public IWorkflow Build()
        {
            if (_built)
                throw new InvalidOperationException("A workflow builder can only build once. Create a new builder for another workflow.");

            if (string.IsNullOrWhiteSpace(_name))
                throw new InvalidOperationException("Workflow name is required. Call WithName() before building.");

            if (_operations.Count == 0)
                throw new InvalidOperationException("At least one operation is required. Add operations using AddOperation() before building.");

            var workflow = new Workflow(
                name: _name!,
                description: _description,
                version: _version,
                operations: new List<IWorkflowOperation>(_operations),
                properties: new Dictionary<string, object?>(),
                borrowedOperations: _diOwnedOperations);
            _built = true;
            return workflow;
        }

        /// <summary>
        /// Creates a sequential workflow from the specified operations.
        /// </summary>
        /// <param name="operations">The operations to execute sequentially.</param>
        /// <returns>A workflow that executes operations in sequence.</returns>
        /// <exception cref="ArgumentNullException">Thrown when operations is null.</exception>
        /// <exception cref="ArgumentException">Thrown when operations is empty.</exception>
        public static IWorkflow Sequential(params IWorkflowOperation[] operations)
        {
            if (operations == null)
                throw new ArgumentNullException(nameof(operations));
            if (operations.Length == 0)
                throw new ArgumentException("At least one operation is required.", nameof(operations));

            var builder = new WorkflowBuilder()
                .WithName($"Sequential-{Guid.NewGuid():N}");

            foreach (var operation in operations)
            {
                builder.AddOperation(operation);
            }

            return builder.Build();
        }

        /// <summary>
        /// Creates a parallel workflow from the specified operations.
        /// </summary>
        /// <param name="operations">The operations to execute in parallel.</param>
        /// <returns>A workflow that executes operations in parallel.</returns>
        /// <exception cref="ArgumentNullException">Thrown when operations is null.</exception>
        /// <exception cref="ArgumentException">Thrown when operations is empty.</exception>
        public static IWorkflow Parallel(params IWorkflowOperation[] operations)
        {
            if (operations == null)
                throw new ArgumentNullException(nameof(operations));
            if (operations.Length == 0)
                throw new ArgumentException("At least one operation is required.", nameof(operations));

            var builder = new WorkflowBuilder()
                .WithName($"Parallel-{Guid.NewGuid():N}")
                .AddOperation(ForEachWorkflowOperation.CreateSharedInput(operations));

            return builder.Build();
        }
    }
}
