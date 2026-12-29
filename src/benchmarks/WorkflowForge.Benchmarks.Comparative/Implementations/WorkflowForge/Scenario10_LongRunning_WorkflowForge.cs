using WorkflowForge.Abstractions;
using WorkflowForge.Benchmarks.Comparative.Scenarios;
using WorkflowForge.Extensions;

namespace WorkflowForge.Benchmarks.Comparative.Implementations.WorkflowForge;

public class Scenario10_LongRunning_WorkflowForge : IWorkflowScenario
{
    private readonly ScenarioParameters _parameters;
    private IWorkflowFoundry _foundry = null!;

    public string Name => "Long Running";
    public string Description => $"Execute {_parameters.OperationCount} delayed operations";

    public Scenario10_LongRunning_WorkflowForge(ScenarioParameters parameters)
    {
        _parameters = parameters;
    }

    public Task SetupAsync()
    {
        // Definition registration belongs in setup; the timed region covers execution only.
        _foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("LongRunning");

        for (int i = 0; i < _parameters.OperationCount; i++)
        {
            var delayMilliseconds = _parameters.DelayMilliseconds;
            _foundry.WithOperation($"Delay_{i}", foundry =>
            {
                Thread.Sleep(delayMilliseconds);
                var completed = foundry.Properties.TryGetValue("completed", out var currentValue) && currentValue is int currentCount
                    ? currentCount
                    : 0;
                foundry.Properties["completed"] = completed + 1;
                return Task.CompletedTask;
            });
        }

        return Task.CompletedTask;
    }

    public async Task<ScenarioResult> ExecuteAsync()
    {
        // Per-run counter, matching the fresh data object the competitors create per run.
        _foundry.Properties["completed"] = 0;

        await _foundry.ForgeAsync();

        var executed = _foundry.Properties.TryGetValue("completed", out var completedValue) && completedValue is int executedCount
            ? executedCount
            : 0;
        return new ScenarioResult
        {
            Success = executed == _parameters.OperationCount,
            OperationsExecuted = executed,
            OutputData = $"Completed {executed} delayed operations",
            Metadata = { ["FrameworkName"] = "WorkflowForge" }
        };
    }

    public Task CleanupAsync()
    {
        _foundry?.Dispose();
        return Task.CompletedTask;
    }
}
