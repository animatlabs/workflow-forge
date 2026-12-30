using WorkflowForge.Abstractions;
using WorkflowForge.Benchmarks.Comparative.Scenarios;
using WorkflowForge.Extensions;

namespace WorkflowForge.Benchmarks.Comparative.Implementations.WorkflowForge;

public class Scenario12_EventDriven_WorkflowForge : IWorkflowScenario
{
    private readonly ScenarioParameters _parameters;
    private IWorkflowFoundry _foundry = null!;
    private ManualResetEventSlim _gate = new(false);

    public string Name => "Event-Driven";
    public string Description => "Wait for external event then continue";

    public Scenario12_EventDriven_WorkflowForge(ScenarioParameters parameters)
    {
        _parameters = parameters;
    }

    public Task SetupAsync()
    {
        // Definition registration belongs in setup; the timed region covers execution only.
        // The gate is per-run (the competitors post their event per run too), so the wait
        // operation reads the field at execution time.
        _foundry = global::WorkflowForge.WorkflowForge.CreateFoundry("EventDriven");

        _foundry.WithOperation("WaitForEvent", foundry =>
        {
            var signaled = _gate.Wait(TimeSpan.FromSeconds(1));
            foundry.Properties["event_received"] = signaled;
            return Task.CompletedTask;
        });

        _foundry.WithOperation("HandleEvent", foundry =>
        {
            var received = foundry.Properties.TryGetValue("event_received", out var receivedValue) && receivedValue is bool receivedFlag && receivedFlag;
            if (received)
            {
                foundry.Properties["handled"] = true;
            }
            return Task.CompletedTask;
        });

        return Task.CompletedTask;
    }

    public async Task<ScenarioResult> ExecuteAsync()
    {
        _gate.Dispose();
        _gate = new ManualResetEventSlim(false);

        _foundry.Properties["event_received"] = false;
        _foundry.Properties["handled"] = false;

        _ = Task.Run(() =>
        {
            Thread.Sleep(_parameters.DelayMilliseconds);
            _gate.Set();
        });

        await _foundry.ForgeAsync();

        var handled = _foundry.Properties.TryGetValue("handled", out var handledValue) && handledValue is bool handledFlag && handledFlag;
        return new ScenarioResult
        {
            Success = handled,
            OperationsExecuted = handled ? 2 : 1,
            OutputData = handled ? "Event handled" : "Event timed out",
            Metadata = { ["FrameworkName"] = "WorkflowForge" }
        };
    }

    public Task CleanupAsync()
    {
        _foundry?.Dispose();
        _gate.Dispose();
        return Task.CompletedTask;
    }
}
