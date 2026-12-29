using BenchmarkDotNet.Attributes;
using WorkflowForge;
using WorkflowForge.Abstractions;
using WorkflowForge.Extensions;
using WorkflowForge.Extensions.Persistence;
using WorkflowForge.Extensions.Persistence.Abstractions;

namespace WorkflowForge.Benchmarks;

/// <summary>
/// Benchmarks the Persistence extension:
/// - Provider save / load / conditional-save (compare-and-swap) on the in-memory provider
/// - Foundry runs with per-operation checkpointing enabled vs disabled
/// </summary>
public class PersistenceBenchmark
{
    private InMemoryWorkflowPersistenceProvider _provider = null!;
    private WorkflowExecutionSnapshot _snapshot = null!;
    private IWorkflow _workflow = null!;
    private IWorkflowFoundry _plainFoundry = null!;
    private IWorkflowFoundry _persistedFoundry = null!;

    [Params(5)]
    public int OperationCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _provider = new InMemoryWorkflowPersistenceProvider();

        var properties = new Dictionary<string, object?>();
        for (int i = 0; i < 20; i++)
        {
            properties[$"state_{i}"] = $"value_{i}";
        }

        _snapshot = new WorkflowExecutionSnapshot
        {
            FoundryExecutionId = Guid.NewGuid(),
            WorkflowId = Guid.NewGuid(),
            WorkflowName = "PersistenceBenchmark",
            NextOperationIndex = 3,
            Properties = properties
        };

        // Seed one stored snapshot so load and conditional-save hit the stored path.
        _provider.SaveAsync(_snapshot).GetAwaiter().GetResult();

        _plainFoundry = global::WorkflowForge.WorkflowForge.CreateFoundry("PersistenceOff");
        _persistedFoundry = global::WorkflowForge.WorkflowForge.CreateFoundry("PersistenceOn");
        _persistedFoundry.UsePersistence(new InMemoryWorkflowPersistenceProvider());

        var workflow = global::WorkflowForge.WorkflowForge.CreateWorkflow("PersistenceBenchmark");
        for (int i = 0; i < OperationCount; i++)
        {
            var operationIndex = i;
            workflow.AddOperation($"Op_{operationIndex}", f =>
            {
                f.Properties["benchmark_value"] = operationIndex;
            });
        }

        _workflow = workflow.Build();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _plainFoundry?.Dispose();
        _persistedFoundry?.Dispose();
    }

    [Benchmark(Baseline = true)]
    public async Task SaveSnapshot()
    {
        await _provider.SaveAsync(_snapshot);
    }

    [Benchmark]
    public async Task<WorkflowExecutionSnapshot?> LoadSnapshot()
    {
        return await _provider.TryLoadAsync(_snapshot.FoundryExecutionId, _snapshot.WorkflowId);
    }

    [Benchmark]
    public async Task<bool> ConditionalSave()
    {
        // Compare-and-swap: read the stored version, then save only if it still matches.
        var version = await _provider.GetStoredVersionAsync(_snapshot.FoundryExecutionId, _snapshot.WorkflowId);
        return await _provider.TrySaveIfVersionAsync(_snapshot, version);
    }

    [Benchmark]
    public async Task WorkflowRunWithoutCheckpointing()
    {
        _plainFoundry.Properties["benchmark_value"] = 0;
        await RunThroughSmithAsync(_plainFoundry);
    }

    [Benchmark]
    public async Task WorkflowRunWithCheckpointing()
    {
        _persistedFoundry.Properties["benchmark_value"] = 0;
        await RunThroughSmithAsync(_persistedFoundry);
    }

    private async Task RunThroughSmithAsync(IWorkflowFoundry foundry)
    {
        using var smith = global::WorkflowForge.WorkflowForge.CreateSmith();
        await smith.ForgeAsync(_workflow, foundry);
    }
}
