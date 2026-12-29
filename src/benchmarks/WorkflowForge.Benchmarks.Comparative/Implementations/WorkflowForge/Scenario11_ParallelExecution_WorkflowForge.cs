using System.Collections.Concurrent;
using WorkflowForge.Abstractions;
using WorkflowForge.Benchmarks.Comparative.Scenarios;
using WorkflowForge.Operations;

namespace WorkflowForge.Benchmarks.Comparative.Implementations.WorkflowForge;

public class Scenario11_ParallelExecution_WorkflowForge : IWorkflowScenario
{
    private readonly ScenarioParameters _parameters;
    private IWorkflowFoundry _foundry = null!;
    private ConcurrentBag<int> _results = new();

    public string Name => "Parallel Execution";
    public string Description => $"Execute {_parameters.OperationCount} parallel branches";

    public Scenario11_ParallelExecution_WorkflowForge(ScenarioParameters parameters)
    {
        _parameters = parameters;
    }

    public Task SetupAsync()
    {
        // Definition registration belongs in setup; the timed region covers execution only.
        _foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("ParallelExecution");

        var operations = new List<IWorkflowOperation>();
        for (int i = 0; i < _parameters.OperationCount; i++)
        {
            var branchIndex = i;
            operations.Add(new ActionWorkflowOperation($"Branch_{branchIndex}", (input, foundry, token) =>
            {
                _results.Add(branchIndex);
                return Task.CompletedTask;
            }));
        }

        var parallelOperation = ForEachWorkflowOperation.CreateSharedInput(
            operations,
            maxConcurrency: _parameters.ConcurrencyLevel,
            name: "ParallelBranches");

        _foundry.AddOperation(parallelOperation);
        return Task.CompletedTask;
    }

    public async Task<ScenarioResult> ExecuteAsync()
    {
        // Fresh result bag per run; the registered branches read the field at execution time.
        _results = new ConcurrentBag<int>();

        await _foundry.ForgeAsync();

        return new ScenarioResult
        {
            Success = _results.Count == _parameters.OperationCount,
            OperationsExecuted = _results.Count,
            OutputData = $"Completed {_results.Count} parallel branches",
            Metadata = { ["FrameworkName"] = "WorkflowForge" }
        };
    }

    public Task CleanupAsync()
    {
        _foundry?.Dispose();
        return Task.CompletedTask;
    }
}
