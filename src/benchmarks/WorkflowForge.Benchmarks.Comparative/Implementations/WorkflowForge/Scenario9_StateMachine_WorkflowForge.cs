using WorkflowForge.Abstractions;
using WorkflowForge.Benchmarks.Comparative.Scenarios;
using WorkflowForge.Extensions;

namespace WorkflowForge.Benchmarks.Comparative.Implementations.WorkflowForge;

public class Scenario9_StateMachine_WorkflowForge : IWorkflowScenario
{
    private readonly ScenarioParameters _parameters;
    private IWorkflowFoundry _foundry = null!;

    public string Name => "State Transitions";
    public string Description => $"Execute {_parameters.OperationCount} state transitions in a counted loop";

    public Scenario9_StateMachine_WorkflowForge(ScenarioParameters parameters)
    {
        _parameters = parameters;
    }

    public Task SetupAsync()
    {
        // Definition registration belongs in setup; the timed region covers execution only.
        _foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("StateMachine");

        for (int i = 0; i < _parameters.OperationCount; i++)
        {
            var transitionIndex = i;
            _foundry.WithOperation($"Transition_{transitionIndex}", foundry =>
            {
                var currentState = foundry.Properties.TryGetValue("state", out var stateValue) && stateValue is int state
                    ? state
                    : 0;
                foundry.Properties["state"] = currentState + 1;
                foundry.Properties["last_transition"] = transitionIndex;
                return Task.CompletedTask;
            });
        }

        return Task.CompletedTask;
    }

    public async Task<ScenarioResult> ExecuteAsync()
    {
        // Per-run state, matching the fresh data object the competitors create per run.
        _foundry.Properties["state"] = 0;
        _foundry.Properties["last_transition"] = -1;

        await _foundry.ForgeAsync();

        var finalState = _foundry.Properties.TryGetValue("state", out var finalStateValue) && finalStateValue is int finalStateCount
            ? finalStateCount
            : 0;
        return new ScenarioResult
        {
            Success = finalState == _parameters.OperationCount,
            OperationsExecuted = finalState,
            OutputData = $"Final state: {finalState}",
            Metadata = { ["FrameworkName"] = "WorkflowForge" }
        };
    }

    public Task CleanupAsync()
    {
        _foundry?.Dispose();
        return Task.CompletedTask;
    }
}
