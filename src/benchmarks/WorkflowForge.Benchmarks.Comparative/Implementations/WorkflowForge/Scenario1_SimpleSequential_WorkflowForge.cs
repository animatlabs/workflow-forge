using WorkflowForge.Abstractions;
using WorkflowForge.Benchmarks.Comparative.Scenarios;
using WorkflowForge.Extensions;

namespace WorkflowForge.Benchmarks.Comparative.Implementations.WorkflowForge;

/// <summary>
/// Scenario 1: Simple Sequential Workflow - WorkflowForge Implementation
/// Tests: Basic workflow execution with N sequential operations
/// </summary>
public class Scenario1_SimpleSequential_WorkflowForge : IWorkflowScenario
{
    private readonly ScenarioParameters _parameters;
    private IWorkflowFoundry _foundry = null!;

    public string Name => "Simple Sequential Workflow";
    public string Description => $"Execute {_parameters.OperationCount} simple sequential operations";

    public Scenario1_SimpleSequential_WorkflowForge(ScenarioParameters parameters)
    {
        _parameters = parameters;
    }

    public Task SetupAsync()
    {
        // Foundry creation and operation registration are setup, not execution. The competitors
        // register their workflow definitions in SetupAsync too, so the timed region here covers
        // the same work: running the prepared workflow.
        _foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("SimpleSequential");

        for (int i = 0; i < _parameters.OperationCount; i++)
        {
            var operationIndex = i;
            _foundry.WithOperation($"Operation_{operationIndex}", async (foundry) =>
            {
                // Minimal async work to match other frameworks
                await Task.Yield();
                foundry.Properties[$"result_{operationIndex}"] = $"Result_{operationIndex}";
            });
        }

        return Task.CompletedTask;
    }

    public async Task<ScenarioResult> ExecuteAsync()
    {
        // Execute workflow
        await _foundry.ForgeAsync();

        // Validate results
        var success = _foundry.Properties.Count >= _parameters.OperationCount;

        return new ScenarioResult
        {
            Success = success,
            OperationsExecuted = _parameters.OperationCount,
            OutputData = $"Completed {_parameters.OperationCount} operations",
            Metadata = { ["FrameworkName"] = "WorkflowForge" }
        };
    }

    public Task CleanupAsync()
    {
        _foundry?.Dispose();
        return Task.CompletedTask;
    }
}
