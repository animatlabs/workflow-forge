using WorkflowForge.Abstractions;
using WorkflowForge.Benchmarks.Comparative.Scenarios;
using WorkflowForge.Extensions;
using WorkflowForge.Operations;

namespace WorkflowForge.Benchmarks.Comparative.Implementations.WorkflowForge;

public class Scenario6_ErrorHandling_WorkflowForge : IWorkflowScenario
{
    private readonly ScenarioParameters _parameters;
    private IWorkflowFoundry _foundry = null!;
    private ErrorTestOperation _errorOp = null!;

    public string Name => "Error Handling";
    public string Description => "Handle exceptions with compensation";

    public Scenario6_ErrorHandling_WorkflowForge(ScenarioParameters parameters)
    {
        _parameters = parameters;
    }

    public Task SetupAsync()
    {
        // Definition registration belongs in setup; the timed region covers execution only.
        _foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("ErrorHandling");
        _errorOp = new ErrorTestOperation();
        _foundry.WithOperation(_errorOp);
        return Task.CompletedTask;
    }

    public async Task<ScenarioResult> ExecuteAsync()
    {
        _foundry.Properties["compensated"] = false;

        try
        {
            await _foundry.ForgeAsync();
        }
        catch (InvalidOperationException)
        {
            // Perform compensation
            await _errorOp.RestoreAsync("error_context", _foundry);
        }

        var compensated = _foundry.Properties.TryGetValue("compensated", out var compensatedValue) && compensatedValue is bool compensatedFlag && compensatedFlag;

        return new ScenarioResult
        {
            Success = compensated,
            OperationsExecuted = 1,
            OutputData = "Error handled with compensation",
            Metadata = { ["FrameworkName"] = "WorkflowForge" }
        };
    }

    public Task CleanupAsync()
    {
        _foundry?.Dispose();
        return Task.CompletedTask;
    }

    private class ErrorTestOperation : WorkflowOperationBase
    {
        public override string Name => "ErrorTest";

        protected override Task<object?> ForgeAsyncCore(object? inputData, IWorkflowFoundry foundry, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("Benchmark error");
        }

        public override Task RestoreAsync(object? outputData, IWorkflowFoundry foundry, CancellationToken cancellationToken = default)
        {
            foundry.Properties["compensated"] = true;
            return Task.CompletedTask;
        }
    }
}
