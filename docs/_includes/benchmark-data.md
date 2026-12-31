## Competitive Benchmark Summary (Median, 10 iterations)

### Execution Time (.NET 8.0)

| # | Scenario | WorkflowForge | Workflow Core | Elsa | Speed Advantage |
|---|----------|---------------|---------------|------|-----------------|
| 1 | Sequential (10 ops) | 128μs | 4018μs | 22635μs | 31-177x |
| 2 | Data Passing (10 ops) | 137μs | 4022μs | 20776μs | 29-152x |
| 3 | Conditional (10 ops) | 134μs | 3937μs | 20058μs | 29-150x |
| 4 | Loop (50 items) | 301μs | 17250μs | 63216μs | 57-210x |
| 5 | Concurrent (8 workers) | 271μs | 29930μs | 113069μs | 110-417x |
| 6 | Error Handling | 126μs | 1061μs | 6975μs | 8-55x |
| 7 | Creation Overhead | 24.8μs | 54.0μs | 889μs | 2-36x |
| 8 | Complete Lifecycle | 170μs | N/A | 16732μs | 99x |
| 9 | State Transitions (25) | 50.0μs | 9053μs | 39287μs | 181-786x |
| 10 | Long Running* | 72ms | 71ms | 84ms | 1x |
| 11 | Parallel (16 ops) | 45.9μs | 1668μs | 27943μs | 36-609x |
| 12 | Event-Driven* | 8ms | 8ms | 21ms | 1-3x |

*Long Running and Event-Driven are delay-bound; advantage is in memory.

### Execution Time (.NET 10.0)

| # | Scenario | WorkflowForge | Workflow Core | Elsa | Speed Advantage |
|---|----------|---------------|---------------|------|-----------------|
| 1 | Sequential (10 ops) | 115μs | 6177μs | 26550μs | 54-231x |
| 2 | Data Passing (10 ops) | 129μs | 4848μs | 22383μs | 38-174x |
| 3 | Conditional (10 ops) | 134μs | 4956μs | 21605μs | 37-161x |
| 4 | Loop (50 items) | 317μs | 20236μs | 60556μs | 64-191x |
| 5 | Concurrent (8 workers) | 284μs | 31234μs | 102780μs | 110-361x |
| 6 | Error Handling | 66.2μs | 1318μs | 8254μs | 20-125x |
| 7 | Creation Overhead | 24.4μs | 47.9μs | 872μs | 2-36x |
| 8 | Complete Lifecycle | 183μs | N/A | 16011μs | 88x |
| 9 | State Transitions (25) | 57.9μs | 11032μs | 38516μs | 191-665x |
| 10 | Long Running* | 72ms | 71ms | 84ms | 1x |
| 11 | Parallel (16 ops) | 47.1μs | 1976μs | 23090μs | 42-490x |
| 12 | Event-Driven* | 7ms | 8ms | 19ms | 1-3x |

### Execution Time (.NET Framework 4.8)

| # | Scenario | WorkflowForge | Workflow Core | Speed Advantage |
|---|----------|---------------|---------------|-----------------|
| 1 | Sequential (10 ops) | 116μs | 3460μs | 30x |
| 2 | Data Passing (10 ops) | 121μs | 3508μs | 29x |
| 3 | Conditional (10 ops) | 103μs | 3383μs | 33x |
| 4 | Loop (50 items) | 302μs | 16437μs | 54x |
| 5 | Concurrent (8 workers) | 154μs | 23959μs | 156x |
| 6 | Error Handling | 86.2μs | 6844μs | 79x |
| 7 | Creation Overhead | 6.60μs | 13.8μs | 2x |
| 8 | Complete Lifecycle | 82.6μs | N/A | N/A |
| 9 | State Transitions (25) | 65.5μs | 8424μs | 129x |
| 11 | Parallel (16 ops) | 32.6μs | 1347μs | 41x |

Elsa does not support .NET Framework 4.8 and is excluded from this comparison.

## Competitive Memory Summary (.NET 8.0)

| # | Scenario | WorkflowForge | Workflow Core | Elsa | Memory Advantage |
|---|----------|---------------|---------------|------|------------------|
| 1 | Sequential (10 ops) | 13KB | 306.53KB | 3.18MB | 24-251x |
| 2 | Data Passing (10 ops) | 13.48KB | 305.82KB | 3.17MB | 23-241x |
| 3 | Conditional (10 ops) | 14.27KB | 305KB | 3.18MB | 21-228x |
| 4 | Loop (50 items) | 75.91KB | 1.41MB | 11.02MB | 19-149x |
| 5 | Concurrent (8 workers) | 159.61KB | 2.20MB | 19.11MB | 14-123x |
| 6 | Error Handling | 11.69KB | 51.15KB | 1.29MB | 4-113x |
| 7 | Creation Overhead | 4.49KB | 8.58KB | 173.40KB | 2-39x |
| 8 | Complete Lifecycle | 4.52KB | N/A | 1.22MB | 277x |
| 9 | State Transitions (25) | 14.16KB | 760.17KB | 6.08MB | 54-440x |
| 10 | Long Running* | 2.27KB | 199.88KB | 2.39MB | 88-1077x |
| 11 | Parallel (16 ops) | 3.14KB | 115.88KB | 4.76MB | 37-1553x |
| 12 | Event-Driven* | 1.65KB | 42.55KB | 1.19MB | 26-737x |

## Competitive Memory Summary (.NET 10.0)

| # | Scenario | WorkflowForge | Workflow Core | Elsa | Memory Advantage |
|---|----------|---------------|---------------|------|------------------|
| 1 | Sequential (10 ops) | 13KB | 296.35KB | 3.14MB | 23-248x |
| 2 | Data Passing (10 ops) | 13.48KB | 295.33KB | 3.18MB | 22-241x |
| 3 | Conditional (10 ops) | 14.27KB | 296.22KB | 3.14MB | 21-225x |
| 4 | Loop (50 items) | 75.91KB | 1.36MB | 10.92MB | 18-147x |
| 5 | Concurrent (8 workers) | 159.73KB | 2.13MB | 19.00MB | 14-122x |
| 6 | Error Handling | 8.09KB | 56.66KB | 1.26MB | 7-160x |
| 7 | Creation Overhead | 4.51KB | 8.59KB | 171.57KB | 2-38x |
| 8 | Complete Lifecycle | 4.48KB | N/A | 1.13MB | 258x |
| 9 | State Transitions (25) | 14.16KB | 737.08KB | 6.04MB | 52-437x |
| 10 | Long Running* | 2.25KB | 192KB | 2.37MB | 85-1077x |
| 11 | Parallel (16 ops) | 2.91KB | 114.15KB | 4.65MB | 39-1633x |
| 12 | Event-Driven* | 1.65KB | 49KB | 1.18MB | 30-732x |

---

**Summary bands (all measured scenarios; delay-heavy 10/12 excluded from speed band math, December 2026 run):** **1–785x** faster execution; **1–1633x** lower allocation vs Workflow Core/Elsa.

- Results captured on Windows 11 (25H2), Intel i7-1185G7, BenchmarkDotNet v0.15.8, **10 iterations** per job.
- Median values used; Elsa omitted on .NET Framework 4.8.
