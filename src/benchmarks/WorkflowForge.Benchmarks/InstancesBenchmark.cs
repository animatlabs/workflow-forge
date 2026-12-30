using BenchmarkDotNet.Attributes;
using WorkflowForge.Extensions;
using WorkflowForge.Extensions.Instances;
using WorkflowForge.Extensions.Instances.Operations;

namespace WorkflowForge.Benchmarks;

/// <summary>
/// Benchmarks the Instances extension (persistence-backed instance orchestration):
/// - Start a workflow that pauses on a wait step
/// - Deliver an external signal and resume
/// - Fan a published signal out to waiting instances
/// </summary>
public class InstancesBenchmark
{
    private const string WorkflowName = "BenchmarkSignal";
    private const string SignalName = "go";
    private const int FanOutCount = 8;

    private WorkflowRegistry _registry = null!;
    private WorkflowInstanceRunner _runner = null!;
    private readonly List<Guid> _trackedInstances = new();
    private Guid _signaledInstance;

    [GlobalSetup]
    public void Setup()
    {
        _registry = new WorkflowRegistry();
        _registry.Register(WorkflowName, 1, () => global::WorkflowForge.WorkflowForge.CreateWorkflow(WorkflowName)
            .AddOperation(new WaitForSignalWorkflowOperation(SignalName))
            .AddOperation("Acknowledge", (foundry, _) =>
            {
                foundry.SetProperty("acknowledged", true);
                return Task.CompletedTask;
            })
            .Build());

        _runner = new WorkflowInstanceRunner(_registry);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        DeleteTrackedInstances();
    }

    [Benchmark]
    public async Task<Guid> StartAndWaitInstance()
    {
        var instanceId = await _runner.StartAsync(WorkflowName, 1);
        _trackedInstances.Add(instanceId);
        return instanceId;
    }

    [Benchmark]
    public async Task SignalWaitingInstance()
    {
        await _runner.SignalAsync(_signaledInstance, SignalName, payload: "ok");
    }

    [Benchmark]
    public async Task<IReadOnlyList<Guid>> PublishSignalFanOut()
    {
        return await _runner.PublishSignalAsync(SignalName);
    }

    /// <summary>
    /// Starts a fresh waiting instance for the signal benchmark. Iteration setup is untimed, so
    /// the benchmark method measures only the signal/resume work.
    /// </summary>
    [IterationSetup(Target = nameof(SignalWaitingInstance))]
    public void SetupSignalWaitingInstance()
    {
        _signaledInstance = StartTrackedInstance();
    }

    [IterationCleanup(Target = nameof(SignalWaitingInstance))]
    public void CleanupSignalWaitingInstance()
    {
        DeleteTrackedInstances();
    }

    [IterationSetup(Target = nameof(PublishSignalFanOut))]
    public void SetupPublishSignalFanOut()
    {
        for (int i = 0; i < FanOutCount; i++)
        {
            StartTrackedInstance();
        }
    }

    [IterationCleanup(Target = nameof(PublishSignalFanOut))]
    public void CleanupPublishSignalFanOut()
    {
        DeleteTrackedInstances();
    }

    [IterationCleanup(Target = nameof(StartAndWaitInstance))]
    public void CleanupStartAndWaitInstance()
    {
        DeleteTrackedInstances();
    }

    private Guid StartTrackedInstance()
    {
        var instanceId = _runner.StartAsync(WorkflowName, 1).GetAwaiter().GetResult();
        _trackedInstances.Add(instanceId);
        return instanceId;
    }

    private void DeleteTrackedInstances()
    {
        foreach (var instanceId in _trackedInstances)
        {
            _runner.DeleteAsync(instanceId).GetAwaiter().GetResult();
        }

        _trackedInstances.Clear();
    }
}
