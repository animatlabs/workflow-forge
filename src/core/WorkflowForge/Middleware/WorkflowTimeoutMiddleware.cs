using System;
using System.Threading;
using System.Threading.Tasks;
using WorkflowForge.Abstractions;
using WorkflowForge.Constants;

namespace WorkflowForge.Middleware
{
    /// <summary>
    /// Middleware that enforces a timeout on entire workflow execution. On expiry the workflow is
    /// cancelled and a <see cref="System.TimeoutException"/> is thrown; operations that do not
    /// observe their cancellation token delay that by however long they take to return.
    /// Timeout can be configured globally (constructor) or per-workflow (foundry properties).
    /// </summary>
    /// <remarks>
    /// <para><strong>Timeout Configuration:</strong></para>
    /// <list type="bullet">
    /// <item><description><strong>Global Default</strong>: Set via constructor parameter, applies to all workflows</description></item>
    /// <item><description><strong>Per-Workflow Override</strong>: Set via foundry.Properties["Workflow.Timeout"], overrides global default</description></item>
    /// <item><description><strong>No Timeout</strong>: TimeSpan.Zero disables timeout enforcement</description></item>
    /// <item><description><strong>Negative override</strong>: A negative <c>Workflow.Timeout</c> in <c>foundry.Properties</c> throws <see cref="InvalidOperationException"/> when the workflow runs.</description></item>
    /// </list>
    ///
    /// <para><strong>Usage Example:</strong></para>
    /// <code>
    /// // Global 5-minute timeout for all workflows
    /// smith.AddWorkflowMiddleware(new WorkflowTimeoutMiddleware(
    ///     TimeSpan.FromMinutes(5), logger));
    ///
    /// // Override for specific workflow
    /// var foundry = smith.CreateFoundry();
    /// foundry.Properties["Workflow.Timeout"] = TimeSpan.FromMinutes(10);
    /// await smith.ForgeAsync(workflow, foundry);
    /// </code>
    /// </remarks>
    public sealed class WorkflowTimeoutMiddleware : IWorkflowMiddleware
    {
        private readonly TimeSpan _defaultTimeout;
        private readonly IWorkflowForgeLogger _logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="WorkflowTimeoutMiddleware"/> class.
        /// </summary>
        /// <param name="defaultTimeout">
        /// Default timeout for workflow execution. TimeSpan.Zero = no timeout (default).
        /// Can be overridden per-workflow via foundry.Properties["Workflow.Timeout"].
        /// </param>
        /// <param name="logger">Logger for timeout events.</param>
        /// <exception cref="ArgumentNullException">Thrown when logger is null.</exception>
        /// <exception cref="ArgumentException">Thrown when defaultTimeout is negative.</exception>
        public WorkflowTimeoutMiddleware(TimeSpan defaultTimeout, IWorkflowForgeLogger logger)
        {
            if (defaultTimeout < TimeSpan.Zero)
            {
                throw new ArgumentException("Timeout cannot be negative. Use TimeSpan.Zero for no timeout.", nameof(defaultTimeout));
            }

            _defaultTimeout = defaultTimeout;
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Initializes a new instance with no default timeout (must be set per-workflow).
        /// </summary>
        /// <param name="logger">Logger for timeout events.</param>
        public WorkflowTimeoutMiddleware(IWorkflowForgeLogger logger)
            : this(TimeSpan.Zero, logger)
        {
        }

        /// <inheritdoc />
        /// <exception cref="InvalidOperationException">Thrown when the resolved workflow timeout (global or per-workflow override) is negative.</exception>
        public async Task ExecuteAsync(
            IWorkflow workflow,
            IWorkflowFoundry foundry,
            Func<Task> next,
            CancellationToken cancellationToken = default)
        {
            if (workflow == null)
                throw new ArgumentNullException(nameof(workflow));
            if (foundry == null)
                throw new ArgumentNullException(nameof(foundry));
            if (next == null)
                throw new ArgumentNullException(nameof(next));

            // Check if workflow has custom timeout
            TimeSpan timeout = _defaultTimeout;
            if (foundry.Properties.TryGetValue(FoundryPropertyKeys.WorkflowTimeout, out var customTimeout)
                && customTimeout is TimeSpan ts)
            {
                timeout = ts;
            }

            if (timeout < TimeSpan.Zero)
            {
                throw new InvalidOperationException(
                    "Workflow or operation timeout cannot be negative. Use TimeSpan.Zero for no timeout.");
            }

            // TimeSpan.Zero = no timeout enforcement
            if (timeout == TimeSpan.Zero)
            {
                _logger.LogDebug("Workflow {WorkflowName} executing without timeout", workflow.Name);
                await next().ConfigureAwait(false);
                return;
            }

            _logger.LogDebug("Workflow {WorkflowName} executing with {TimeoutSeconds}s timeout", workflow.Name, timeout.TotalSeconds);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            try
            {
                foundry.Properties[FoundryPropertyKeys.WorkflowTimeoutCancellationToken] = timeoutCts.Token;
                var delayTask = Task.Delay(timeout, timeoutCts.Token);
                var executionTask = next();

                var completedTask = await Task.WhenAny(executionTask, delayTask).ConfigureAwait(false);
                if (completedTask == delayTask)
                {
                    timeoutCts.Cancel();
                    try
                    {
                        await executionTask.ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
                    {
                        _ = ex;
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException(cancellationToken);
                    }

                    var errorMessage = string.Format("Workflow '{0}' execution exceeded the configured timeout of {1} seconds.", workflow.Name, timeout.TotalSeconds);
                    _logger.LogError("Workflow '{WorkflowName}' execution exceeded the configured timeout of {TimeoutSeconds} seconds.", workflow.Name, timeout.TotalSeconds);

                    foundry.Properties[FoundryPropertyKeys.WorkflowTimedOut] = true;
                    foundry.Properties[FoundryPropertyKeys.WorkflowTimeoutDuration] = timeout;

                    throw new TimeoutException(errorMessage);
                }

                timeoutCts.Cancel();
                await executionTask.ConfigureAwait(false);
                _logger.LogDebug("Workflow {WorkflowName} completed within timeout ({TimeoutSeconds}s)", workflow.Name, timeout.TotalSeconds);
            }
            finally
            {
                foundry.Properties.TryRemove(FoundryPropertyKeys.WorkflowTimeoutCancellationToken, out _);
            }
        }
    }
}
