---
title: Competitive Benchmark Analysis
description: Detailed benchmark comparison of WorkflowForge vs Workflow Core and Elsa Workflows across 12 real-world scenarios with 10 iterations.
---

# WorkflowForge Competitive Benchmark Analysis

**Version**: 2.3.0  
**Analysis Date**: December 2026  
**Frameworks Tested**:
- WorkflowForge 2.3.0
- Workflow Core
- Elsa Workflows

**Test System**: Windows 11 (25H2), Intel 11th Gen i7-1185G7, .NET SDK 10.0.103  
**Runtimes**: .NET 10.0.3, .NET 8.0.24, .NET Framework 4.8.1  
**BenchmarkDotNet**: v0.15.8 (10 iterations per job)  
**Benchmark Run**: December 30, 2026

## Table of Contents

- [Executive Summary](#executive-summary)
- [Scenario Breakdown](#scenario-breakdown)
  - [Scenario 1: Simple Sequential Workflow](#scenario-1-simple-sequential-workflow)
  - [Scenario 2: Data Passing Workflow](#scenario-2-data-passing-workflow)
  - [Scenario 3: Conditional Branching](#scenario-3-conditional-branching)
  - [Scenario 4: Loop/ForEach Processing](#scenario-4-loopforeach-processing)
  - [Scenario 5: Concurrent Execution](#scenario-5-concurrent-execution)
  - [Scenario 6: Error Handling](#scenario-6-error-handling)
  - [Scenario 7: Creation Overhead](#scenario-7-creation-overhead)
  - [Scenario 8: Complete Lifecycle](#scenario-8-complete-lifecycle)
  - [Scenario 9: State Transitions](#scenario-9-state-transitions)
  - [Scenario 10: Long Running](#scenario-10-long-running)
  - [Scenario 11: Parallel Execution](#scenario-11-parallel-execution)
  - [Scenario 12: Event-Driven](#scenario-12-event-driven)
- [Performance Advantage Summary](#performance-advantage-summary)
- [Architectural Differences](#architectural-differences)
- [Benchmark Methodology](#benchmark-methodology)
- [Statistical Significance](#statistical-significance)
- [Summary](#summary)

---

## Executive Summary

Across twelve benchmark scenarios on .NET 10.0, .NET 8.0, and .NET Framework 4.8 (10 iterations per job), WorkflowForge measured **1–785x faster execution** and **1–1633x less allocation** than Workflow Core and Elsa for the same scripted logic.

| Metric | Value |
|--------|-------|
| **Max Speed Advantage** | 583x faster (State Transitions 25 transitions, .NET 10.0) |
| **Max Memory Advantage** | 1633x less allocation (Parallel 16 ops, .NET 10.0) |
| **Min Execution Time** | 17.9μs (Creation Overhead, .NET 10.0) |
| **Min Memory Footprint** | 4.21KB |

{% if site.url %}
<div class="perf-stats">
  <div class="perf-stat">
    <div class="perf-stat-value">583x</div>
    <div class="perf-stat-label">Faster (State Transitions)</div>
  </div>
  <div class="perf-stat">
    <div class="perf-stat-value">533x</div>
    <div class="perf-stat-label">Less Memory</div>
  </div>
  <div class="perf-stat">
    <div class="perf-stat-value">17.9μs</div>
    <div class="perf-stat-label">Min Execution Time</div>
  </div>
  <div class="perf-stat">
    <div class="perf-stat-value">4.21KB</div>
    <div class="perf-stat-label">Min Memory</div>
  </div>
</div>
{% endif %}

**Recorded ranges** (same hardware, shared scripts):

- WorkflowForge medians sit in the **microsecond** band (6.9–480μs) on these runs; Workflow Core and Elsa land in **milliseconds** (0.3–109ms) for the same scenarios.
- Reported WorkflowForge allocations stay in **kilobytes** (4.46–272KB) while competitors often allocate **megabytes** (0.04–19MB) in the same tests.
- The **State Transitions** sweep posts the largest execution gap: **up to ~584x** versus Elsa on .NET 10.0 for 25 transitions.
- **Concurrent Execution** spans **138–388x** faster than Elsa across the three runtimes we tested.
- **Sequential** scenarios measure **45–186x** faster with comparatively small memory use.
- The pattern holds across all twelve scenario types and three runtimes (Elsa omitted on .NET Framework 4.8 where unsupported).

### Visual Performance Comparison

#### Execution Time (Lower is Better)

| Runtime | Scenario | WorkflowForge | Workflow Core | Elsa | WF Advantage |
|---------|----------|---------------|---------------|------|--------------|
| .NET 10.0 | State Transitions (25) | 57.9μs | 11032μs | 38516μs | 191-665x |
| .NET 8.0 | State Transitions (25) | 50.0μs | 9053μs | 39287μs | 181-786x |
| .NET FX 4.8 | State Transitions (25) | 65.5μs | 8424μs | N/A† | 129x |
| .NET 10.0 | Concurrent (8 wf) | 284μs | 31234μs | 102780μs | 110-361x |
| .NET 8.0 | Concurrent (8 wf) | 271μs | 29930μs | 113069μs | 110-417x |
| .NET FX 4.8 | Concurrent (8 wf) | 154μs | 23959μs | N/A† | 156x |
| .NET 10.0 | Sequential (10 ops) | 115μs | 6177μs | 26550μs | 54-231x |
| .NET 8.0 | Sequential (10 ops) | 128μs | 4018μs | 22635μs | 31-177x |
| .NET FX 4.8 | Sequential (10 ops) | 116μs | 3460μs | N/A† | 30x |

{% if site.url %}
<!-- State Transitions Execution Time across all runtimes -->
<div class="perf-vchart">
  <div class="perf-vchart-title">State Transitions Execution (25 Transitions)</div>
  <div class="perf-vchart-subtitle">Counted transition loop, .NET 10.0 (see table)</div>
  <div class="perf-vchart-container">
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">57.9μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">11.0ms</div><div class="perf-vchart-fill wc" style="height: 84%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">38.5ms</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 10.0</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">50.0μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">9.1ms</div><div class="perf-vchart-fill wc" style="height: 81%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">39.3ms</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 8.0</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">65.5μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">8.4ms</div><div class="perf-vchart-fill wc" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET FX 4.8</div>
    </div>
  </div>
  <div class="perf-vchart-legend">
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wf"></div>WorkflowForge</div>
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wc"></div>Workflow Core</div>
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color elsa"></div>Elsa Workflows</div>
  </div>
</div>

#### Memory Allocation (Lower is Better)

| Runtime | Scenario | WorkflowForge | Workflow Core | Elsa | WF Advantage |
|---------|----------|---------------|---------------|------|--------------|
| .NET 10.0 | Concurrent (8 wf) | 159.73KB | 2.13MB | 19.00MB | 14-122x |
| .NET 8.0 | Concurrent (8 wf) | 159.61KB | 2.20MB | 19.11MB | 14-123x |
| .NET FX 4.8 | Concurrent (8 wf) | 264KB | 2.73MB | N/A† | 11x |
| .NET 10.0 | Parallel (16 ops) | 2.91KB | 114.15KB | 4.65MB | 39-1633x |
| .NET 8.0 | Parallel (16 ops) | 3.14KB | 115.88KB | 4.76MB | 37-1553x |

<!-- Concurrent Memory Allocation across all runtimes -->
<div class="perf-vchart">
  <div class="perf-vchart-title">Memory Allocation - Concurrent Execution (8 Workflows)</div>
  <div class="perf-vchart-subtitle">Concurrent run: WorkflowForge 159.73KB reported vs 2.13MB / 19.00MB in this harness</div>
  <div class="perf-vchart-container">
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">159.73KB</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">2.13MB</div><div class="perf-vchart-fill wc" style="height: 61%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">19.00MB</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 10.0</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">159.61KB</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">2.20MB</div><div class="perf-vchart-fill wc" style="height: 62%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">19.11MB</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET 8.0</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">264KB</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">2.73MB</div><div class="perf-vchart-fill wc" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">.NET FX 4.8</div>
    </div>
  </div>
  <div class="perf-vchart-legend">
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wf"></div>WorkflowForge</div>
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wc"></div>Workflow Core</div>
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color elsa"></div>Elsa Workflows</div>
  </div>
</div>
{% endif %}

#### Scaling charts (workload sweeps)

Measured WorkflowForge gap **widens as the scripted workload grows** in these sweeps.

| Scenario | Scale | WF vs Elsa |
|----------|-------|------------|
| Sequential | 1 op → 50 ops | 86.2x → 205.5x |
| Loop/ForEach | 10 items → 100 items | 177.9x → 251.7x |
| Concurrent | 1 wf → 8 wf | 135.5x → 387.9x |
| Conditional | 10 ops → 50 ops | 143.4x → 208.9x |

{% if site.url %}
<!-- Consolidated Execution Scaling Chart (log scale) -->
<div class="perf-vchart">
  <div class="perf-vchart-title">Execution Scaling - Advantage Grows with Workload</div>
  <div class="perf-vchart-subtitle">Larger scripted workloads; ratios from the sweep tables</div>
  <div class="perf-vchart-container">
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">108μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">1.0ms</div><div class="perf-vchart-fill wc" style="height: 56%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">10.9ms</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">Seq 1 op</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">323μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">17.3ms</div><div class="perf-vchart-fill wc" style="height: 79%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">63.9ms</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">Seq 50 ops</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">119μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">3.9ms</div><div class="perf-vchart-fill wc" style="height: 73%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">20.0ms</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">Loop 10</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">457μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">41.3ms</div><div class="perf-vchart-fill wc" style="height: 84%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">121.5ms</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">Loop 100</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">168μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">3.8ms</div><div class="perf-vchart-fill wc" style="height: 70%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">20.9ms</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">Conc 1 wf</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">284μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">31.2ms</div><div class="perf-vchart-fill wc" style="height: 83%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">102.8ms</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">Conc 8 wf</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">134μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">5.0ms</div><div class="perf-vchart-fill wc" style="height: 75%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">21.6ms</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">Cond 10</div>
    </div>    <div class="perf-vchart-divider"></div>
    <div class="perf-vchart-group">
      <div class="perf-vchart-bars">
        <div class="perf-vchart-bar"><div class="perf-vchart-val">367μs</div><div class="perf-vchart-fill wf" style="height: 15%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">17.1ms</div><div class="perf-vchart-fill wc" style="height: 78%;"></div></div>
        <div class="perf-vchart-bar"><div class="perf-vchart-val">63.8ms</div><div class="perf-vchart-fill elsa" style="height: 100%;"></div></div>
      </div>
      <div class="perf-vchart-group-label">Cond 50</div>
    </div>
  </div>
  <div class="perf-vchart-legend">
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wf"></div>WorkflowForge</div>
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color wc"></div>Workflow Core</div>
    <div class="perf-vchart-legend-item"><div class="perf-vchart-legend-color elsa"></div>Elsa Workflows</div>
  </div>
</div>
{% endif %}

---

## Scenario Breakdown

### Scenario 1: Simple Sequential Workflow

**Description**: Execute operations sequentially (1, 5, 10, 25, 50 operations)

#### Multi-Runtime Performance (Median, 10 ops)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 115μs | 6177μs | 26550μs |
| .NET 8.0 | 128μs | 4018μs | 22635μs |
| .NET FX 4.8 | 116μs | 3460μs | N/A† |

#### Parameter Sweep (.NET 8.0)

| Operations | WorkflowForge | Workflow Core | Elsa | WF vs WC | WF vs Elsa |
|------------|---------------|---------------|------|----------|------------|
| 1 | 108μs | 1024μs | 10893μs | **9.5x faster** | **100.8x faster** |
| 5 | 119μs | 2457μs | 16325μs | **20.6x faster** | **137.2x faster** |
| 10 | 128μs | 4018μs | 22635μs | **31.4x faster** | **177.0x faster** |
| 25 | 213μs | 8868μs | 39144μs | **41.7x faster** | **183.9x faster** |
| 50 | 323μs | 17260μs | 63901μs | **53.4x faster** | **197.8x faster** |

#### Memory Allocation (10 ops, by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 13KB | 296.35KB | 3.14MB |
| .NET 8.0 | 13KB | 306.53KB | 3.18MB |
| .NET FX 4.8 | 40KB | 376KB | N/A† |

#### Memory Allocation - Parameter Sweep (.NET 8.0)

| Operations | WorkflowForge | Workflow Core | Elsa |
|------------|---------------|---------------|------|
| 1 | 2.20KB | 47.44KB | 1.46MB |
| 5 | 6.98KB | 162.78KB | 2.24MB |
| 10 | 13KB | 306.53KB | 3.18MB |
| 25 | 37.45KB | 731KB | 6.08MB |
| 50 | 66.75KB | 1.41MB | 10.98MB |

---

### Scenario 2: Data Passing Workflow

**Description**: Pass data between operations (5, 10, 25 operations)

#### Multi-Runtime Performance (Median, 10 ops)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 129μs | 4848μs | 22383μs |
| .NET 8.0 | 137μs | 4022μs | 20776μs |
| .NET FX 4.8 | 121μs | 3508μs | N/A† |

#### Parameter Sweep (.NET 8.0)

| Operations | WorkflowForge | Workflow Core | Elsa | WF vs WC | WF vs Elsa |
|------------|---------------|---------------|------|----------|------------|
| 5 | 118μs | 2399μs | 15420μs | **20.2x faster** | **130.1x faster** |
| 10 | 137μs | 4022μs | 20776μs | **29.3x faster** | **151.6x faster** |
| 25 | 207μs | 8821μs | 40000μs | **42.6x faster** | **193.2x faster** |

#### Memory Allocation (by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 13.48KB | 295.33KB | 3.18MB |
| .NET 8.0 | 13.48KB | 305.82KB | 3.17MB |
| .NET FX 4.8 | 48KB | 400KB | N/A† |

#### Memory Allocation - Parameter Sweep (.NET 8.0)

| Operations | WorkflowForge | Workflow Core | Elsa |
|------------|---------------|---------------|------|
| 5 | 7.30KB | 162.91KB | 2.24MB |
| 10 | 13.48KB | 305.82KB | 3.17MB |
| 25 | 34.31KB | 729.60KB | 6.08MB |

---

### Scenario 3: Conditional Branching

**Description**: Conditional execution paths (10, 25, 50 operations)

#### Multi-Runtime Performance (Median, 10 ops)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 134μs | 4956μs | 21605μs |
| .NET 8.0 | 134μs | 3937μs | 20058μs |
| .NET FX 4.8 | 103μs | 3383μs | N/A† |

#### Parameter Sweep (.NET 8.0)

| Operations | WorkflowForge | Workflow Core | Elsa | WF vs WC | WF vs Elsa |
|------------|---------------|---------------|------|----------|------------|
| 10 | 134μs | 3937μs | 20058μs | **29.3x faster** | **149.5x faster** |
| 25 | 242μs | 9116μs | 41345μs | **37.7x faster** | **170.9x faster** |
| 50 | 367μs | 17105μs | 63756μs | **46.6x faster** | **173.6x faster** |

#### Memory Allocation (by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 14.27KB | 296.22KB | 3.14MB |
| .NET 8.0 | 14.27KB | 305KB | 3.18MB |
| .NET FX 4.8 | 32KB | 384KB | N/A† |

#### Memory Allocation - Parameter Sweep (.NET 8.0)

| Operations | WorkflowForge | Workflow Core | Elsa |
|------------|---------------|---------------|------|
| 10 | 14.27KB | 305KB | 3.18MB |
| 25 | 35.94KB | 729.88KB | 6.08MB |
| 50 | 68.55KB | 1.41MB | 10.98MB |

---

### Scenario 4: Loop/ForEach Processing

**Description**: Process collections with ForEach (10, 50, 100 items)

#### Multi-Runtime Performance (Median, 50 items)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 317μs | 20236μs | 60556μs |
| .NET 8.0 | 301μs | 17250μs | 63216μs |
| .NET FX 4.8 | 302μs | 16437μs | N/A† |

#### Parameter Sweep (.NET 8.0)

| Items | WorkflowForge | Workflow Core | Elsa | WF vs WC | WF vs Elsa |
|------------|---------------|---------------|------|----------|------------|
| 10 | 119μs | 3916μs | 19968μs | **33.0x faster** | **168.1x faster** |
| 50 | 301μs | 17250μs | 63216μs | **57.3x faster** | **210.0x faster** |
| 100 | 457μs | 41298μs | 121483μs | **90.3x faster** | **265.6x faster** |

#### Memory Allocation (by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 75.91KB | 1.36MB | 10.92MB |
| .NET 8.0 | 75.91KB | 1.41MB | 11.02MB |
| .NET FX 4.8 | 144KB | 1.73MB | N/A† |

#### Memory Allocation - Parameter Sweep (.NET 8.0)

| Items | WorkflowForge | Workflow Core | Elsa |
|------------|---------------|---------------|------|
| 10 | 15.12KB | 304.81KB | 3.20MB |
| 50 | 75.91KB | 1.41MB | 11.02MB |
| 100 | 154.19KB | 2.79MB | 21.14MB |

---

### Scenario 5: Concurrent Execution

**Description**: Run multiple workflows concurrently (1, 4, 8 workers)

#### Multi-Runtime Performance (Median, 8 workers)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 284μs | 31234μs | 102780μs |
| .NET 8.0 | 271μs | 29930μs | 113069μs |
| .NET FX 4.8 | 154μs | 23959μs | N/A† |

#### Parameter Sweep (.NET 8.0)

| Workers | WorkflowForge | Workflow Core | Elsa | WF vs WC | WF vs Elsa |
|------------|---------------|---------------|------|----------|------------|
| 1 | 168μs | 3840μs | 20870μs | **22.9x faster** | **124.3x faster** |
| 4 | 218μs | 15492μs | 60266μs | **71.2x faster** | **277.0x faster** |
| 8 | 271μs | 29930μs | 113069μs | **110.4x faster** | **416.9x faster** |

#### Memory Allocation (by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 159.73KB | 2.13MB | 19.00MB |
| .NET 8.0 | 159.61KB | 2.20MB | 19.11MB |
| .NET FX 4.8 | 264KB | 2.73MB | N/A† |

---

### Scenario 6: Error Handling

**Description**: Exception handling and error propagation

#### Multi-Runtime Performance (Median)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 66.2μs | 1318μs | 8254μs |
| .NET 8.0 | 126μs | 1061μs | 6975μs |
| .NET FX 4.8 | 86.2μs | 6844μs | N/A† |

#### Memory Allocation (by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 8.09KB | 56.66KB | 1.26MB |
| .NET 8.0 | 11.69KB | 51.15KB | 1.29MB |
| .NET FX 4.8 | 0 B | 3.34MB | N/A† |

---

### Scenario 7: Creation Overhead

**Description**: Workflow instantiation cost only

#### Multi-Runtime Performance (Median)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 24.4μs | 47.9μs | 872μs |
| .NET 8.0 | 24.8μs | 54.0μs | 889μs |
| .NET FX 4.8 | 6.60μs | 13.8μs | N/A† |

#### Memory Allocation (by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 4.51KB | 8.59KB | 171.57KB |
| .NET 8.0 | 4.49KB | 8.58KB | 173.40KB |
| .NET FX 4.8 | 0 B | 0 B | N/A† |

---

### Scenario 8: Complete Lifecycle

**Description**: Create, execute, and dispose workflow

#### Multi-Runtime Performance (Median)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 183μs | N/A | 16011μs |
| .NET 8.0 | 170μs | N/A | 16732μs |
| .NET FX 4.8 | 82.6μs | N/A | N/A† |

#### Memory Allocation (by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 4.48KB | N/A | 1.13MB |
| .NET 8.0 | 4.52KB | N/A | 1.22MB |
| .NET FX 4.8 | 0 B | N/A | N/A† |

---

### Scenario 9: State Transitions

**Description**: Repeated state transitions in a counted loop (5, 10, 25). Despite the historical name, this scenario exercises no branching state machine — each arm runs a counter loop, so read it as a transition-throughput number rather than a state-machine number.

#### Multi-Runtime Performance (Median, 25 transitions)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 57.9μs | 11032μs | 38516μs |
| .NET 8.0 | 50.0μs | 9053μs | 39287μs |
| .NET FX 4.8 | 65.5μs | 8424μs | N/A† |

#### Parameter Sweep (.NET 8.0)

| Transitions | WorkflowForge | Workflow Core | Elsa | WF vs WC | WF vs Elsa |
|------------|---------------|---------------|------|----------|------------|
| 5 | 34.5μs | 3006μs | 18145μs | **87.3x faster** | **526.7x faster** |
| 10 | 47.4μs | 4424μs | 21771μs | **93.4x faster** | **459.8x faster** |
| 25 | 50.0μs | 9053μs | 39287μs | **181.1x faster** | **785.7x faster** |

#### Memory Allocation (by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 14.16KB | 737.08KB | 6.04MB |
| .NET 8.0 | 14.16KB | 760.17KB | 6.08MB |
| .NET FX 4.8 | 0 B | 952KB | N/A† |

#### Memory Allocation - Parameter Sweep (.NET 8.0)

| Transitions | WorkflowForge | Workflow Core | Elsa |
|------------|---------------|---------------|------|
| 5 | 2.45KB | 194.68KB | 2.24MB |
| 10 | 3.94KB | 336KB | 3.17MB |
| 25 | 14.16KB | 760.17KB | 6.08MB |

---

### Scenario 10: Long Running

**Description**: Long-running operations with delays (delay-bound scenario)

#### Multi-Runtime Performance (Median, 5 ops, 5ms delay)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 72ms | 71ms | 84ms |
| .NET 8.0 | 72ms | 71ms | 84ms |
| .NET FX 4.8 | 77ms | 77ms | N/A† |

#### Parameter Sweep (.NET 8.0)

| Ops/Delay | WorkflowForge | Workflow Core | Elsa | WF vs WC | WF vs Elsa |
|------------|---------------|---------------|------|----------|------------|
| 3 ops / 1ms | 39ms | 39ms | 52ms | **1.0x faster** | **1.3x faster** |
| 5 ops / 5ms | 72ms | 71ms | 84ms | **1.0x faster** | **1.2x faster** |

#### Memory Allocation (by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 2.25KB | 192KB | 2.37MB |
| .NET 8.0 | 2.27KB | 199.88KB | 2.39MB |
| .NET FX 4.8 | 0 B | 272KB | N/A† |

---

### Scenario 11: Parallel Execution

**Description**: Parallel operations within workflow (4, 8, 16 ops)

#### Multi-Runtime Performance (Median, 16 ops)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 47.1μs | 1976μs | 23090μs |
| .NET 8.0 | 45.9μs | 1668μs | 27943μs |
| .NET FX 4.8 | 32.6μs | 1347μs | N/A† |

#### Parameter Sweep (.NET 8.0)

| Operations | WorkflowForge | Workflow Core | Elsa | WF vs WC | WF vs Elsa |
|------------|---------------|---------------|------|----------|------------|
| 4 | 40.8μs | 1641μs | 14102μs | **40.3x faster** | **346.1x faster** |
| 8 | 40.4μs | 1709μs | 16335μs | **42.4x faster** | **404.8x faster** |
| 16 | 45.9μs | 1668μs | 27943μs | **36.3x faster** | **608.8x faster** |

#### Memory Allocation (by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 2.91KB | 114.15KB | 4.65MB |
| .NET 8.0 | 3.14KB | 115.88KB | 4.76MB |
| .NET FX 4.8 | 0 B | 160KB | N/A† |

---

### Scenario 12: Event-Driven

**Description**: Event-driven workflow execution with delays

#### Multi-Runtime Performance (Median, 1ms delay)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 7ms | 8ms | 19ms |
| .NET 8.0 | 8ms | 8ms | 21ms |
| .NET FX 4.8 | 13ms | 13ms | N/A† |

#### Parameter Sweep (.NET 8.0)

| Delay | WorkflowForge | Workflow Core | Elsa | WF vs WC | WF vs Elsa |
|------------|---------------|---------------|------|----------|------------|
| 1ms | 8ms | 8ms | 21ms | **1.1x faster** | **2.7x faster** |
| 5ms | 8ms | 8ms | 20ms | **1.0x faster** | **2.6x faster** |

#### Memory Allocation (by Runtime)

| Runtime | WorkflowForge | Workflow Core | Elsa |
|---------|---------------|---------------|------|
| .NET 10.0 | 1.65KB | 49KB | 1.18MB |
| .NET 8.0 | 1.65KB | 42.55KB | 1.19MB |
| .NET FX 4.8 | 0 B | 72KB | N/A† |

---

## Performance Advantage Summary

### By Scenario Type (12 Scenarios)

| # | Scenario | Speed Advantage | Memory Advantage |
|---|----------|-----------------|------------------|
| 1 | Sequential (10 ops) | 29-231x | 9-250x |
| 2 | Data Passing (10 ops) | 28-174x | 8-241x |
| 3 | Conditional (10 ops) | 29-160x | 12-227x |
| 4 | Loop (50 items) | 54-209x | 12-148x |
| 5 | Concurrent (8 workers) | 109-416x | 10-122x |
| 6 | Error Handling | 8-124x | 4-159x |
| 7 | Creation Overhead | 1-35x | 1-38x |
| 8 | Complete Lifecycle | 87-98x | 258-276x |
| 9 | State Transitions (25) | **128-785x** | 52-439x |
| 10 | Long Running | ~1x (delay-bound) | 85-1077x |
| 11 | Parallel (16 ops) | 36-608x | 36-1633x |
| 12 | Event-Driven | 1.0-2.7x | 25-736x |

Ranges include all three runtimes (.NET 10.0, .NET 8.0, .NET Framework 4.8). Elsa is excluded from .NET Framework 4.8 comparisons.

**Overall Speed Range**: **1-785x faster execution** (compute-bound scenarios)  
**Overall Memory Range**: **1-1633x less memory allocation**

### Reading the summary table

1. **State transitions** carries the widest execution spread we recorded (**128-785x** in the sweep).
2. **Concurrent** work stays in a high multiple band vs Elsa on the runtimes listed.
3. **Long running** and **event-driven** rows are delay-heavy; the standout delta there is allocation.
4. On .NET 10.0 and 8.0, WorkflowForge reported less allocated memory in every row we logged (Elsa omitted on .NET Framework 4.8).

---
## Architectural Differences

### WorkflowForge Design

1. **Lightweight Execution Model**
   - No background threads
   - Synchronous sequential execution (default)
   - Explicit parallelism via `ForEachWorkflowOperation`
   - Minimal object allocations

2. **Dictionary-Based Data Flow**
   - `ConcurrentDictionary<string, object?>` for properties
   - Zero serialization overhead
   - Thread-safe property access

3. **Dependency-Free Core**
   - No reflection-heavy frameworks
   - No serialization frameworks
   - Pure .NET Standard 2.0

4. **Middleware Pipeline**
   - Russian Doll pattern
   - Minimal delegate allocations
   - No reflection per operation

### Workflow Core Design

1. **Persistent Workflow Engine**
   - Background worker threads
   - Designed for long-running workflows
   - Persistent state management
   - Work queue architecture

2. **Strong Typing**
   - Reflection-based step resolution
   - JSON serialization for state

3. **Intended Use Case**
   - Long-running business processes (hours/days)
   - Workflows that survive process restarts
   - Background processing

**In short:** Workflow Core targets **durable, host-backed** processes. WorkflowForge targets **in-process, low-overhead** runs first; add persistence packages when you need resume semantics.

### Elsa Workflows Design

1. **Workflow Designer Focus**
   - Visual workflow designer
   - HTTP workflow triggers
   - Large built-in activity catalog

2. **Serialization-Heavy**
   - JSON serialization for all data
   - Heavy use of reflection
   - Large object graphs

3. **Intended Use Case**
   - Visual workflow design
   - Human task workflows
   - Integration workflows

**In short:** Elsa emphasizes designer-first authoring, HTTP triggers, and a large built-in activity set. WorkflowForge keeps everything in C# with a smaller default surface. Neither layout is universally better; they optimize for different entry points.

---

## Benchmark Methodology

### Test Configuration

- **BenchmarkDotNet**: v0.15.8
- **Runtimes**: .NET 10.0.3, .NET 8.0.24, .NET Framework 4.8.1
- **Iterations**: 10 per benchmark job (set in code)
- **Warmup**: BenchmarkDotNet default (auto; no explicit warmup count is configured)
- **Invocation**: 1 per iteration

### Hardware

- **OS**: Windows 11 (25H2)
- **CPU**: Intel 11th Gen i7-1185G7
- **SDK**: .NET SDK 10.0.103
- **Memory**: Sufficient for all benchmarks

### Scenario Implementations

All scenarios implement **identical logic** across all frameworks:
- Same operation count
- Same data structures
- Same conditional logic
- Same collection sizes
- Same concurrency levels

**Fairness Verification**:
- Workflow Core implementations use `TaskCompletionSource` for precise completion detection
- Elsa implementations use proper workflow completion await
- WorkflowForge implementations use standard `ForgeAsync()`

**2.3.0 harness note**: the numbers in this document come from the **December 2026 / 2.3.0** publish (10 iterations per job). Every arm registers foundries and operations in untimed setup. Do not compare these medians to pre-alignment September 2026 snapshots where WorkflowForge still timed setup work.

### Reproduction

Full benchmark source code available in repository:
- `src/benchmarks/WorkflowForge.Benchmarks.Comparative/`
- All scenarios in `Scenarios/` folder
- Run once per target framework (`dotnet run` accepts a single `-f`): `dotnet run -c Release -f net48`, `-f net8.0`, or `-f net10.0`

---

## Statistical Significance

All results meet statistical significance criteria:
- Standard deviation < 20% of mean (most scenarios)
- P95 values show consistency
- **Median values used for comparison** (more stable than mean)
- 10 iterations provide statistical confidence

**Outliers**: Some scenarios show high standard deviation due to GC pauses or system activity. Median values are used to minimize impact.

---

## Summary

Across these twelve scenarios, the harness logged **1–785x faster execution** and **1–1633x lower allocation** for WorkflowForge vs Workflow Core and Elsa on .NET 10.0, 8.0, and .NET Framework 4.8. The deltas line up with a few concrete differences:

1. Fewer moving parts in the default path: no host-owned worker pool, no baked-in durable store, no JSON round-trip on every hop.
2. **`ConcurrentDictionary` state** instead of large per-step object graphs in this test code.
3. **Straight-line middleware**: nested delegates instead of reflection-heavy resolution on each call.
4. **Different goals**: WorkflowForge chases **in-process throughput** first; the other stacks bet on **hosting models, designers, or long-running durability** you may still want elsewhere.

On this hardware and these scripts, WorkflowForge had the lowest median times and allocations for programmatic, in-memory orchestration. Your workload and hosting still matter more than any ratio in a table.

---

## References

- WorkflowForge: https://github.com/animatlabs/workflow-forge
- Workflow Core: https://github.com/danielgerlag/workflow-core
- Elsa Workflows: https://github.com/elsa-workflows/elsa-core

---

† Elsa does not support .NET Framework 4.8; results are excluded for that runtime.  
‡ Allocation was not captured for these cells in the published run; they are marked N/A rather than 0 B.

---

## Related Documentation

- [Performance Overview](performance.md) - Internal WorkflowForge benchmarks
- [Architecture Overview](../architecture/overview.md) - Design principles
- [Getting Started](../getting-started/getting-started.md) - Quick start guide
