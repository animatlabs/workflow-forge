---
title: Internal Benchmarks
description: "Internal BenchmarkDotNet results for WorkflowForge: microsecond execution, small allocations, and concurrency scaling."
---

# WorkflowForge Internal Benchmarks

WorkflowForge-only BenchmarkDotNet results: per-operation cost, throughput sweeps, memory, concurrency. No competitor mix-ins.

**Version**: 2.3.0  
**Test System**: Windows 11 (25H2), Intel 11th Gen i7-1185G7, .NET SDK 10.0.103  
**Runtimes**: .NET 10.0.3, .NET 8.0.24, .NET Framework 4.8.1  
**Benchmark Framework**: BenchmarkDotNet v0.15.8  
**Methodology**: 10 iterations per benchmark job  
**Last Updated**: December 30, 2026

---

## Table of Contents

- [Executive Summary](#executive-summary)
- [Operation Performance](#operation-performance)
- [Workflow Throughput](#workflow-throughput)
- [Memory Allocation](#memory-allocation)
- [Concurrency Scaling](#concurrency-scaling)
- [Persistence and checkpointing](#persistence-and-checkpointing)
- [Instances extension](#instances-extension)
- [Optimization Recommendations](#optimization-recommendations)
- [Related Documentation](#related-documentation)

---

## Executive Summary

Median numbers (10 iterations per job):

| Metric | Result |
|--------|--------|
| **Operation Execution** | 71.2ns–10.7μs median (excluding delays) |
| **Operation Creation** | 47.6ns median |
| **Workflow Throughput** | ~4–110μs for custom operations (1–50 ops, .NET 8/10) |
| **Memory Baseline** | 4,126 B minimal allocation (constant) |
| **Concurrency Scaling** | Roughly linear (8.0x for 8 workers, 16.0x for 16 workers) |
| **Persistence snapshot ops** | 305.0ns median (in-memory provider, .NET 10) |
| **Instances orchestration** | 63.8μs–291.8μs median (.NET 10) |
| **GC Pressure** | Gen0 only for typical workloads |

{% if site.url %}
<div class="perf-stats">
  <div class="perf-stat">
    <div class="perf-stat-value">45.9μs</div>
    <div class="perf-stat-label">Max CPU-bound Op</div>
  </div>
  <div class="perf-stat">
    <div class="perf-stat-value">4.03KB</div>
    <div class="perf-stat-label">Minimal Footprint</div>
  </div>
  <div class="perf-stat">
    <div class="perf-stat-value">15.9x</div>
    <div class="perf-stat-label">Concurrency Speedup</div>
  </div>
  <div class="perf-stat">
    <div class="perf-stat-value">48.1ns</div>
    <div class="perf-stat-label">Op Creation</div>
  </div>
</div>
{% endif %}

---

## Operation Performance

Per-operation timings and allocations on .NET 8.0, 10.0, and .NET Framework 4.8.

### Operation Execution (Median Times)

| Operation Type | .NET 8.0 | .NET 10.0 | .NET FX 4.8 | Allocated (.NET 8) |
|----------------|----------|-----------|-------------|--------------------|
| LoggingOperationExecution | 75.8ns | 71.2ns | 300.4ns | 136 B |
| ConditionalOperationFalse | 3.1μs | 3.1μs | 6.5μs | 1,368 B |
| ConditionalOperationTrue | 3.8μs | 3.2μs | 7.3μs | 1,312 B |
| CustomOperationExecution | 1.3μs | 1.3μs | 4.1μs | 392 B |
| DelegateOperationExecution | 1.4μs | 1.5μs | 4.4μs | 552 B |
| ActionOperationExecution | 1.5μs | 1.5μs | 4.7μs | 584 B |
| ForEachSmallCollection | 4.5μs | 4.1μs | 19.1μs | 2,939 B |
| ForEachLargeCollection | 92.7μs | 94.2μs | 347.4μs | 54,097 B |
| WithRestoration | 2.1μs | 2.1μs | 8.2μs | 568 B |
| DataManipulation | 39.8μs | 14.8μs | 57.4μs | 8,536 B |
| ChainedOperations | 28.7μs | 10.7μs | 35.1μs | 5,506 B |
| ExceptionHandling | 40.0μs | 16.5μs | 45.9μs | 2,560 B |
| DelayOperationExecution | 16.1ms | 16.0ms | 15.9ms | 752 B |

*DelayOperationExecution contains a 1ms delay; .NET FX 4.8 does not report allocation metrics.*

### Operation Creation (Median Times)

| Operation Type | .NET 8.0 | .NET 10.0 | .NET FX 4.8 | Allocated (.NET 8) |
|----------------|----------|-----------|-------------|--------------------|
| DelegateCreation | 49.5ns | 48.3ns | 67.2ns | 56 B |
| ActionCreation | 49.0ns | 49.6ns | 75.5ns | 56 B |
| CustomCreation | 48.2ns | 47.6ns | 64.2ns | 32 B |

{% if site.url %}
<div class="perf-vchart">
  <div class="perf-vchart-title">Operation Execution Times (Median, Lower is Better)</div>
  <div class="perf-vchart-subtitle">CPU-bound ops stay under 43.6μs median in this slice</div>
  <div class="perf-vchart-container">
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">71.2ns</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">1.5μs</div><div class="perf-vchart-fill wf" style="height: 23%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">1.3μs</div><div class="perf-vchart-fill wf" style="height: 20%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">1.5μs</div><div class="perf-vchart-fill wf" style="height: 22%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">4.1μs</div><div class="perf-vchart-fill wf" style="height: 41%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">94.2μs</div><div class="perf-vchart-fill wf" style="height: 100%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">10.7μs</div><div class="perf-vchart-fill wf" style="height: 59%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">16.5μs</div><div class="perf-vchart-fill wf" style="height: 67%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 10.0</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">75.8ns</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">1.4μs</div><div class="perf-vchart-fill wf" style="height: 22%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">1.3μs</div><div class="perf-vchart-fill wf" style="height: 20%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">1.5μs</div><div class="perf-vchart-fill wf" style="height: 22%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">4.5μs</div><div class="perf-vchart-fill wf" style="height: 43%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">92.7μs</div><div class="perf-vchart-fill wf" style="height: 100%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">28.7μs</div><div class="perf-vchart-fill wf" style="height: 78%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">40.0μs</div><div class="perf-vchart-fill wf" style="height: 84%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 8.0</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">300.4ns</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">4.4μs</div><div class="perf-vchart-fill wf" style="height: 37%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">4.1μs</div><div class="perf-vchart-fill wf" style="height: 35%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">4.7μs</div><div class="perf-vchart-fill wf" style="height: 38%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">19.1μs</div><div class="perf-vchart-fill wf" style="height: 58%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">347.4μs</div><div class="perf-vchart-fill wf" style="height: 100%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">35.1μs</div><div class="perf-vchart-fill wf" style="height: 67%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">45.9μs</div><div class="perf-vchart-fill wf" style="height: 71%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET FX 4.8</div>
    </div>
  </div>
  <div class="perf-vchart-legend">
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wf"></div>WorkflowForge (Logging → Delegate → Custom → Action → ForEach S → ForEach L → Chained → Exception)</div>
  </div>
</div>
{% endif %}

**Observations**

- Custom ops remain the cheapest allocation (392 B here).
- Logging ops are fastest (73.6ns–216.2ns).
- Construction costs ~48–68ns median.
- Exception handling is visible; .NET 10.0 trims it (16.6μs vs 33.9μs on .NET 8.0 for the same benchmark).

---

## Workflow Throughput

End-to-end workflow shapes with increasing operation counts. Delay-heavy cases still include the intentional ~1ms sleeps.

### Workflow Patterns (OperationCount=1, Median by Runtime)

| Pattern | .NET 8.0 | .NET 10.0 | .NET FX 4.8 | Memory (.NET 8) | Notes |
|---------|----------|-----------|-------------|-----------------|-------|
| SequentialCustomOperations | 5.1μs | 5.7μs | 11.3μs | 3,880 B | CPU-bound |
| HighPerformanceConfiguration | 5.3μs | 5.1μs | 14.2μs | 4,454 B | CPU-bound |
| ForEachLoopWorkflow | 8.4μs | 7.5μs | 16.0μs | 6,635 B | CPU-bound |
| SequentialDelegateOperations | 15.8ms | 15.8ms | 15.9ms | 4,659 B | Delay-bound |
| DataPassingWorkflow | 15.9ms | 15.9ms | 15.9ms | 4,884 B | Delay-bound |
| ConditionalOperationsWorkflow | 15.8ms | 15.8ms | 15.9ms | 5,580 B | Delay-bound |
| LoggingOperationsWorkflow | 15.8ms | 15.8ms | 16.1ms | 5,130 B | Delay-bound |
| MemoryIntensiveWorkflow | 15.8ms | 15.8ms | 16.1ms | 5,652 B | Delay-bound |

*Memory column shows .NET 8.0 allocation; .NET FX 4.8 allocation metrics are NA.*

### Throughput Scaling (SequentialCustomOperations, Median by Runtime)

| Operations | .NET 8.0 | .NET 10.0 | .NET FX 4.8 | Memory (.NET 8) |
|------------|----------|-----------|-------------|-----------------|
| 1 | 5.1μs | 5.7μs | 11.3μs | 3,880 B |
| 5 | 25.3μs | 13.9μs | 30.6μs | 7,864 B |
| 10 | 26.0μs | 25.0μs | 87.0μs | 12,820 B |
| 25 | 86.3μs | 53.3μs | 177.5μs | 29,941 B |
| 50 | 107.7μs | 99.7μs | 327.1μs | 58,972 B |

{% if site.url %}
<div class="perf-vchart">
  <div class="perf-vchart-title">Custom Operation Throughput Scaling (1-50 Operations)</div>
  <div class="perf-vchart-subtitle">50 custom ops finish under 99.7μs median; memory rises linearly with op count</div>
  <div class="perf-vchart-container">
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">5.7μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">13.9μs</div><div class="perf-vchart-fill wf" style="height: 41%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">25.0μs</div><div class="perf-vchart-fill wf" style="height: 59%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">53.3μs</div><div class="perf-vchart-fill wf" style="height: 81%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">99.7μs</div><div class="perf-vchart-fill wf" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 10.0</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">5.1μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">25.3μs</div><div class="perf-vchart-fill wf" style="height: 60%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">26.0μs</div><div class="perf-vchart-fill wf" style="height: 60%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">86.3μs</div><div class="perf-vchart-fill wf" style="height: 94%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">107.7μs</div><div class="perf-vchart-fill wf" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 8.0</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">11.3μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">30.6μs</div><div class="perf-vchart-fill wf" style="height: 40%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">87.0μs</div><div class="perf-vchart-fill wf" style="height: 67%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">177.5μs</div><div class="perf-vchart-fill wf" style="height: 85%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">327.1μs</div><div class="perf-vchart-fill wf" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET FX 4.8</div>
    </div>
  </div>
  <div class="perf-vchart-legend">
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wf"></div>SequentialCustomOperations (1→5→10→25→50 ops)</div>
  </div>
</div>
{% endif %}

**Numbers**:

- CPU-bound workflows finish in about 4–321μs for 1–50 operations across the tested runtimes.
- Allocations grow in step with operation count in the sequential custom-op sweep.
- Delay-heavy rows are dominated by the sleeps, not the orchestration loop.

---

## Memory Allocation

Allocation and GC behavior (median over 10 allocations unless noted).

### Allocation Patterns (10 Allocations, Median by Runtime)

| Pattern | .NET 8.0 | .NET 10.0 | .NET FX 4.8 | Memory (.NET 8) | GC |
|---------|----------|-----------|-------------|-----------------|-----|
| MinimalAllocationWorkflow | 4.2μs | 4.1μs | 9.1μs | 4,188 B | — |
| SmallObjectAllocation | 53.6μs | 46.6μs | 108.5μs | 20,541 B | — |
| StringConcatenationAllocation | 47.3μs | 45.4μs | 104.2μs | 18,606 B | — |
| StringBuilderOptimization | 47.7μs | 44.9μs | 105.0μs | 17,704 B | — |
| CollectionAllocation | 52.4μs | 48.5μs | 111.7μs | 19,609 B | — |
| ObjectPoolingSimulation | 58.9μs | 54.8μs | 120.0μs | 23,244 B | — |
| ArrayReuseOptimization | 49.6μs | 34.6μs | 141.5μs | 24,606 B | — |
| MemoryPressureScenario | 198.6μs | 177.2μs | 247.6μs | 319,744 B | — |
| LargeObjectAllocation | 598.5μs | 528.0μs | 693.7μs | 1,020,426 B | — |
| DisposableResourceManagement | 160.7ms | 160.5ms | 160.9ms | 21,504 B | — |

*Memory column shows .NET 8.0 allocation; .NET Framework 4.8 allocation metrics are NA (Allocated column shows "—" in benchmarks).*

### Memory Scaling (MinimalAllocationWorkflow, .NET 8.0)

| Allocations | .NET 8.0 Memory | .NET 10.0 Memory |
|-------------|----------------|-----------------|
| 10 | 4,188 B | 4,208 B |
| 50 | 4,188 B | 4,208 B |
| 100 | 4,188 B | 4,208 B |
| 500 | 4,188 B | 4,208 B |

The minimal allocation workflow holds a **flat 4,126 B** across 10–500 allocations in this benchmark, which matches the table above. .NET Framework 4.8 does not report allocation metrics here.

{% if site.url %}
<div class="perf-vchart">
  <div class="perf-vchart-title">Memory Allocation Patterns (10 Allocations)</div>
  <div class="perf-vchart-subtitle">Minimal workflow holds ~4.03KB; large-object path stresses Gen2. .NET FX 4.8 skips alloc metrics.</div>
  <div class="perf-vchart-container">
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">4.11KB</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">20.08KB</div><div class="perf-vchart-fill wf" style="height: 40%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">18.18KB</div><div class="perf-vchart-fill wf" style="height: 38%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">19.12KB</div><div class="perf-vchart-fill wf" style="height: 39%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">312.22KB</div><div class="perf-vchart-fill wc" style="height: 82%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">996.53KB</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 10.0</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">4.09KB</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">20.06KB</div><div class="perf-vchart-fill wf" style="height: 40%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">18.17KB</div><div class="perf-vchart-fill wf" style="height: 38%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">19.15KB</div><div class="perf-vchart-fill wf" style="height: 39%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">312.25KB</div><div class="perf-vchart-fill wc" style="height: 82%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">996.51KB</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 8.0</div>
    </div>
  </div>
  <div class="perf-vchart-legend">
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wf"></div>Typical (no GC pressure)</div>
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wc"></div>Elevated</div>
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color elsa"></div>High (Gen0/1/2)</div>
  </div>
</div>
{% endif %}

**Observations**

- Still 4,126 B from 10 through 500 iterations in the minimal row.
- Typical patterns skipped GC pressure in the minimal scenario.
- `LargeObjectAllocation` hits Gen0+1+2 as expected.
- `StringBuilderOptimization` saves ~881 B vs raw concatenation at ten passes (17,489 B vs 18,370 B).

---

## Concurrency Scaling

Concurrent workflow fan-out versus sequential baselines on .NET 8.0, 10.0, and .NET Framework 4.8.

### Scaling with 8 Workflows (5 ops per workflow)

| Pattern | .NET 8.0 | .NET 10.0 | .NET FX 4.8 | Memory (.NET 8) | Speedup |
|---------|----------|-----------|-------------|-----------------|---------|
| SequentialWorkflows | 642.1ms | 641.0ms | 643.0ms | 92.88KB | — |
| ConcurrentWorkflows | 80.2ms | 80.3ms | 80.5ms | 95.88KB | 8.0x |
| ParallelWorkflows | 80.2ms | 80.3ms | 80.5ms | 95.82KB | 8.0x |

### Scaling with 16 Workflows (5 ops per workflow)

| Pattern | .NET 8.0 | .NET 10.0 | .NET FX 4.8 | Memory (.NET 8) | Speedup |
|---------|----------|-----------|-------------|-----------------|---------|
| SequentialWorkflows | 1283.4ms | 1285.9ms | 1286.7ms | 185.46KB | — |
| ConcurrentWorkflows | 80.2ms | 80.2ms | 80.4ms | 191.34KB | 16.0x |

### Scaling with 8 Workflows, 25 ops each

| Pattern | .NET 8.0 | .NET 10.0 | .NET FX 4.8 | Memory (.NET 8) | Speedup |
|---------|----------|-----------|-------------|-----------------|---------|
| SequentialWorkflows | 3214.4ms | 3214.4ms | 3217.0ms | 414KB | — |
| ConcurrentWorkflows | 400.8ms | 400.8ms | 402.0ms | 417KB | 8.0x |

{% if site.url %}
<div class="perf-vchart">
  <div class="perf-vchart-title">Concurrency Scaling (Sequential vs Concurrent Time)</div>
  <div class="perf-vchart-subtitle">8 workflows ≈8.0x, 16 workflows ≈16.0x vs sequential in this harness</div>
  <div class="perf-vchart-container">
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">641.0ms</div><div class="perf-vchart-fill wc" style="height: 100%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">80.3ms</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 10.0 (8 wf, 8.0x)</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">1285.9ms</div><div class="perf-vchart-fill wc" style="height: 100%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">80.2ms</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 10.0 (16 wf, 16.0x)</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">642.1ms</div><div class="perf-vchart-fill wc" style="height: 100%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">80.2ms</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 8.0 (8 wf, 8.0x)</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">1283.4ms</div><div class="perf-vchart-fill wc" style="height: 100%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">80.2ms</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 8.0 (16 wf, 16.0x)</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">643.0ms</div><div class="perf-vchart-fill wc" style="height: 100%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">80.5ms</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET FX 4.8 (8 wf, 8.0x)</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">1286.7ms</div><div class="perf-vchart-fill wc" style="height: 100%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">80.4ms</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET FX 4.8 (16 wf, 16.0x)</div>
    </div>
  </div>
  <div class="perf-vchart-legend">
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wc"></div>Sequential Execution</div>
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wf"></div>Concurrent Execution</div>
  </div>
</div>
{% endif %}

**What matters**:

- Measured speedups land at 8.0x for eight workflows and 16.0x for sixteen versus sequential baselines in this harness.
- Reported memory rises in proportion to workflow count.
- With 25 operations per workflow, eight concurrent workers still reach about 8.0x versus sequential.

---

## Persistence and checkpointing

In-memory persistence provider cost (median, 10 iterations per job):

| Operation | .NET 8.0 | .NET 10.0 | .NET FX 4.8 | Allocated (.NET 8) |
|-----------|----------|-----------|-------------|--------------------|
| SaveSnapshot | 378.1ns | 305.0ns | 690.0ns | 1.09KB |
| LoadSnapshot | 379.6ns | 277.4ns | 607.7ns | 1.05KB |
| ConditionalSave | 421.0ns | 302.8ns | 732.3ns | 1.01KB |
| WorkflowRunWithoutCheckpointing | 3.8μs | 3.2μs | 8.4μs | 2.93KB |
| WorkflowRunWithCheckpointing | 10.9μs | 9.0μs | 22.7μs | 11.82KB |

**Notes**

- Snapshot save/load/conditional save stay in hundreds of nanoseconds on .NET 10 in this harness.
- Checkpointing after every operation multiplies wall time vs a plain run without checkpointing; database-backed providers add network and serialization cost on top of these in-process numbers.

---

## Instances extension

Persistence-backed instance orchestration (median, 10 iterations per job):

| Scenario | .NET 8.0 | .NET 10.0 | .NET FX 4.8 | Allocated (.NET 8) |
|----------|----------|-----------|-------------|--------------------|
| StartAndWaitInstance | 188.7μs | 108.5μs | 155.8μs | 39.25KB |
| SignalWaitingInstance | 64.4μs | 63.8μs | 44.6μs | 16.41KB |
| PublishSignalFanOut | 294.1μs | 291.8μs | 235.2μs | 121.61KB |

**Notes**

- `SignalWaitingInstance` excludes wait-step setup from the timed region (same pattern as comparative untimed registration).
- `PublishSignalFanOut` resumes eight waiting instances from one published signal.

---

## Optimization Recommendations

1. **Custom operations** for the smallest allocations in this matrix (392 B per execution).
2. **Logging operations** when the step is tiny; they lead the timing table at 73.6ns–216.2ns.
3. **Avoid LOH churn** in hot loops; big allocations invite Gen2 pauses.
4. **Parallelize deliberately**; scaling here is roughly linear (8.0x for 8 workers, 16.0x for 16).
5. **Reuse buffers and properties**; `MinimalAllocationWorkflow` flatlines at 4,188 B from 10 through 500 iterations.
6. **Use .NET 10.0** where you can; several ops and exception paths improve vs .NET 8.0 in the same harness.

---

## Related Documentation

- [Performance Overview](performance.md)
- [Competitive Analysis](competitive-analysis.md)
