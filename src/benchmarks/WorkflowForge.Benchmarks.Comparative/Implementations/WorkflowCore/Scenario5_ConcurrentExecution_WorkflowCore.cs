using Microsoft.Extensions.DependencyInjection;
using WorkflowCore.Interface;
using WorkflowCore.Models;
using WorkflowCore.Models.LifeCycleEvents;
using WorkflowForge.Benchmarks.Comparative.Scenarios;

namespace WorkflowForge.Benchmarks.Comparative.Implementations.WorkflowCore;

public class Scenario5_ConcurrentExecution_WorkflowCore : IWorkflowScenario
{
    private readonly ScenarioParameters _parameters;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, TaskCompletionSource<bool>> _completions = new();
    private IServiceProvider _serviceProvider = null!;
    private IWorkflowHost _workflowHost = null!;
    private ILifeCycleEventHub _eventHub = null!;

    public string Name => "Concurrent Execution";
    public string Description => $"Execute {_parameters.ConcurrencyLevel} concurrent workflows";

    public Scenario5_ConcurrentExecution_WorkflowCore(ScenarioParameters parameters)
    { _parameters = parameters; }

    public Task SetupAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddWorkflow();
        _serviceProvider = services.BuildServiceProvider();
        _workflowHost = _serviceProvider.GetRequiredService<IWorkflowHost>();
        _workflowHost.RegisterWorkflow<ConcurrentWorkflow, ConcurrentData>();
        _workflowHost.Start();
        _eventHub = _serviceProvider.GetRequiredService<ILifeCycleEventHub>();
        _eventHub.Subscribe(OnLifecycleEvent);
        return Task.CompletedTask;
    }

    // A faulted workflow never reaches CompleteStep, so its TaskCompletionSource would never
    // complete; the lifecycle hub is how the fault is observed and the wait released.
    private void OnLifecycleEvent(LifeCycleEvent evt)
    {
        if (evt is WorkflowError error && _completions.TryGetValue(error.WorkflowInstanceId, out var faultedSource))
        {
            faultedSource.TrySetException(new InvalidOperationException(error.Message));
        }
    }

    public async Task<ScenarioResult> ExecuteAsync()
    {
        _completions.Clear();
        var dataList = new List<ConcurrentData>();
        var completionTasks = new List<Task>();

        for (int i = 0; i < _parameters.ConcurrencyLevel; i++)
        {
            var completionSource = new TaskCompletionSource<bool>();
            var data = new ConcurrentData { CompletionSource = completionSource };
            dataList.Add(data);
            completionTasks.Add(completionSource.Task);
            var workflowId = await _workflowHost.StartWorkflow("Concurrent", data);
            _completions[workflowId] = completionSource;
        }

        // Wait for all workflows to complete, fault, or hit the timeout. The delay is bound to the
        // cancellation source so its timer is released as soon as the outcome is known, and a
        // faulted workflow is reported instead of silently burning the full timeout window.
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var allTask = Task.WhenAll(completionTasks);
        var timeoutTask = Task.Delay(Timeout.InfiniteTimeSpan, timeoutCts.Token);
        var completedTask = await Task.WhenAny(allTask, timeoutTask);
        var timedOut = completedTask != allTask;
        if (!timedOut)
        {
            timeoutCts.Cancel();
        }

        var completed = dataList.Count(d => d.IsComplete);
        var faulted = completionTasks.Count(t => t.IsFaulted);
        return new ScenarioResult
        {
            Success = !timedOut && faulted == 0 && completed == _parameters.ConcurrencyLevel,
            OperationsExecuted = completed * 10,
            OutputData = timedOut
                ? $"Timed out: {completed}/{_parameters.ConcurrencyLevel} workflows completed"
                : faulted > 0
                    ? $"{faulted} workflows faulted, {completed} workflows completed"
                    : $"{completed} workflows completed",
            Metadata = { ["FrameworkName"] = "WorkflowCore" }
        };
    }

    public async Task CleanupAsync()
    {
        _workflowHost?.Stop();
        if (_serviceProvider is IDisposable disposable)
            disposable.Dispose();
        await Task.CompletedTask;
    }

    public class ConcurrentWorkflow : IWorkflow<ConcurrentData>
    {
        public string Id => "Concurrent";
        public int Version => 1;

        public void Build(IWorkflowBuilder<ConcurrentData> builder)
        {
            builder.StartWith<ConcurrentStep>()
                .While(data => data.ExecutedCount < 10)
                    .Do(x => x.StartWith<ConcurrentStep>())
                .Then<CompleteStep>();
        }
    }

    public class ConcurrentData
    {
        public int ExecutedCount { get; set; }
        public bool IsComplete { get; set; }
        public TaskCompletionSource<bool>? CompletionSource { get; set; }
    }

    public class ConcurrentStep : StepBody
    {
        public override ExecutionResult Run(IStepExecutionContext context)
        {
            ((ConcurrentData)context.Workflow.Data).ExecutedCount++;
            return ExecutionResult.Next();
        }
    }

    public class CompleteStep : StepBody
    {
        public override ExecutionResult Run(IStepExecutionContext context)
        {
            var data = (ConcurrentData)context.Workflow.Data;
            data.IsComplete = true;
            data.CompletionSource?.TrySetResult(true);
            return ExecutionResult.Next();
        }
    }
}
