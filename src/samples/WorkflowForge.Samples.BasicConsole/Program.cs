using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WorkflowForge.Extensions.Observability.Performance.Configurations;
using WorkflowForge.Extensions.Resilience.Polly.Options;
using WorkflowForge.Options;
using WorkflowForge.Samples.BasicConsole.Samples;

namespace WorkflowForge.Samples.BasicConsole;

/// <summary>
/// WorkflowForge Samples Console Application
///
/// Simple interactive menu to run WorkflowForge examples and demonstrations.
/// </summary>
public static class Program
{
    public static IConfiguration Configuration { get; private set; } = null!;
    public static IServiceProvider ServiceProvider { get; private set; } = null!;

    private static readonly Dictionary<string, ISample> Samples = new()
    {
        // Basic Samples (1-4)
        ["1"] = new HelloWorldSample(),
        ["2"] = new DataPassingSample(),
        ["3"] = new MultipleOutcomesSample(),
        ["4"] = new ClassBasedOperationsSample(),

        // Control Flow Samples (5-8)
        ["5"] = new ConditionalWorkflowSample(),
        ["6"] = new ForEachLoopSample(),
        ["7"] = new ErrorHandlingSample(),
        ["8"] = new BuiltInOperationsSample(),

        // Configuration & Middleware Samples (9-12)
        ["9"] = new OptionsPatternSample(),
        ["10"] = new ConfigurationProfilesSample(),
        ["11"] = new WorkflowEventsSample(),
        ["12"] = new MiddlewareSample(),

        // Extension & Instances Samples (13-18, 21-25, 38-40)
        ["13"] = new SerilogIntegrationSample(),
        ["14"] = new PollyResilienceSample(),
        ["15"] = new OpenTelemetryObservabilitySample(),
        ["16"] = new HealthChecksSample(),
        ["17"] = new PerformanceMonitoringSample(),
        ["18"] = new PersistenceSample(),
        ["21"] = new RecoveryOnlySample(),
        ["22"] = new ResilienceRecoverySample(),
        ["23"] = new ValidationSample(),
        ["24"] = new AuditSample(),
        ["25"] = new ConfigurationSample(),

        // Onboarding Samples (26-37)
        ["26"] = new DependencyInjectionSample(),
        ["27"] = new WorkflowMiddlewareSample(),
        ["28"] = new CancellationAndTimeoutSample(),
        ["29"] = new ContinueOnErrorSample(),
        ["30"] = new CompensationBehaviorSample(),
        ["31"] = new FoundryReuseSample(),
        ["32"] = new OutputChainingSample(),
        ["33"] = new ServiceProviderResolutionSample(),
        ["34"] = new WorkflowTimeoutSample(),
        ["35"] = new OpenTelemetryAutoInstrumentationSample(),
        ["36"] = new AuditDetailLevelsSample(),
        ["37"] = new PersistenceTriggersSample(),
        ["38"] = new InstanceSignalSample(),
        ["39"] = new InstanceRestartSample(),
        ["40"] = new InstanceSqliteConcurrentSample(),
        ["41"] = new InstanceEventKeyFanoutSample(),
        ["42"] = new InstanceSignalDeliverySample(),

        // Advanced Samples (19-20)
        ["19"] = new ComprehensiveIntegrationSample(),
        ["20"] = new OperationCreationPatternsSample(),
    };

    public static async Task Main(string[] args)
    {
        // Setup configuration
        var configurationBuilder = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .AddJsonFile($"appsettings.{Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Development"}.json", optional: true)
            .AddEnvironmentVariables();

        Configuration = configurationBuilder.Build();

        // Setup services
        var services = new ServiceCollection();
        services.AddSingleton(Configuration);
        services.Configure<WorkflowForgeOptions>(Configuration.GetSection(WorkflowForgeOptions.DefaultSectionName));
        services.Configure<PollyMiddlewareOptions>(Configuration.GetSection("WorkflowForge:Extensions:Polly"));
        services.Configure<PerformanceSettings>(Configuration.GetSection("WorkflowForge:Performance"));
        services.AddLogging(builder =>
        {
            builder.AddConfiguration(Configuration.GetSection("Logging"));
            builder.AddConsole();
        });

        var serviceProvider = services.BuildServiceProvider();
        ServiceProvider = serviceProvider;

        // The provider owns console logging for the whole run; dispose it on the way out.
        AppDomain.CurrentDomain.ProcessExit += (_, _) => serviceProvider.Dispose();

        if (args.Length > 0 && args[0].Equals("--validate", StringComparison.OrdinalIgnoreCase))
        {
            await RunValidationMode();
            return;
        }

        try
        { Console.Clear(); }
        catch (IOException) { /* Console handle not available (e.g. redirected output on .NET Framework) */ }
        PrintHeader();

        try
        {
            await RunInteractiveMenu();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"\nERROR: {ex.Message}");
            if (Environment.UserInteractive && !Console.IsInputRedirected)
            {
                Console.WriteLine("Press any key to exit...");
                Console.ReadKey();
            }
        }
    }

    private static async Task RunValidationMode()
    {
        var allPassed = true;
        var passed = 0;
        var failed = 0;

        Console.WriteLine("======================================================");
        Console.WriteLine("  WorkflowForge Samples - VALIDATION MODE");
        Console.WriteLine("======================================================");
        Console.WriteLine($"  Runtime:  {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        Console.WriteLine($"  OS:       {System.Runtime.InteropServices.RuntimeInformation.OSDescription}");
        Console.WriteLine($"  Samples:  {Samples.Count}");
        Console.WriteLine($"  Time:     {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
        Console.WriteLine("======================================================");
        Console.WriteLine();

        var sortedKeys = Samples.Keys
            .OrderBy(k => int.TryParse(k, out var n) ? n : int.MaxValue)
            .ToList();

        foreach (var key in sortedKeys)
        {
            var sample = Samples[key];
            var sampleName = sample.GetType().Name.Replace("Sample", "");

            try
            {
                await sample.RunAsync();
                passed++;
                Console.WriteLine($"  [PASS] [{key,2}] {sampleName}");
            }
            catch (Exception ex)
            {
                failed++;
                allPassed = false;
                Console.WriteLine($"  [FAIL] [{key,2}] {sampleName}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("======================================================");
        Console.WriteLine($"  Results: {passed} passed, {failed} failed, {Samples.Count} total");
        Console.WriteLine($"  Status:  {(allPassed ? "ALL SAMPLES PASSED" : "SOME SAMPLES FAILED")}");
        Console.WriteLine("======================================================");

        Environment.Exit(allPassed ? 0 : 1);
    }

    private static void PrintHeader()
    {
        Console.WriteLine("WorkflowForge - Sample Applications");
        Console.WriteLine("===================================");
        Console.WriteLine("Interactive examples demonstrating WorkflowForge capabilities");
        Console.WriteLine();
    }

    private static async Task RunInteractiveMenu()
    {
        bool running = true;

        while (running)
        {
            Console.WriteLine();
            Console.WriteLine("Available Samples:");
            Console.WriteLine("------------------");
            Console.WriteLine();
            Console.WriteLine("BASIC WORKFLOWS:");
            Console.WriteLine("  1.  Hello World              - Simple workflow demonstration");
            Console.WriteLine("  2.  Data Passing             - Pass data between operations");
            Console.WriteLine("  3.  Multiple Outcomes        - Workflows with different results");
            Console.WriteLine("  4.  Class-Based Operations  - Preferred class-based operations");
            Console.WriteLine();
            Console.WriteLine("CONTROL FLOW:");
            Console.WriteLine("  5.  Conditional Workflows    - If/else logic in workflows");
            Console.WriteLine("  6.  ForEach Loops            - Process collections");
            Console.WriteLine("  7.  Error Handling           - Handle exceptions gracefully");
            Console.WriteLine("  8.  Built-in Operations      - Use logging, delays, etc.");
            Console.WriteLine();
            Console.WriteLine("CONFIGURATION & MIDDLEWARE:");
            Console.WriteLine("  9.  Options Pattern          - Configuration management");
            Console.WriteLine("  10. Configuration Profiles   - Environment-specific settings");
            Console.WriteLine("  11. Workflow Events          - Listen to workflow lifecycle");
            Console.WriteLine("  12. Middleware Usage         - Add cross-cutting concerns");
            Console.WriteLine();
            Console.WriteLine("EXTENSIONS:");
            Console.WriteLine("  13. Serilog Logging         - Structured logging");
            Console.WriteLine("  14. Polly Resilience        - Retry policies and circuit breakers");
            Console.WriteLine("  15. OpenTelemetry           - Distributed tracing");
            Console.WriteLine("  16. Health Checks           - System monitoring");
            Console.WriteLine("  17. Performance Monitoring  - Metrics and statistics");
            Console.WriteLine("  18. Persistence (BYO Storage) - Resumable workflows");
            Console.WriteLine("  21. Recovery Only            - Resume + retry without re-running completed steps");
            Console.WriteLine("  22. Recovery + Resilience    - Unified resume plus retry via Resilience middleware");
            Console.WriteLine("  23. Validation              - DataAnnotations validation");
            Console.WriteLine("  24. Audit Logging           - Comprehensive audit trails");
            Console.WriteLine("  25. Configuration-Driven    - Enable/disable via config");
            Console.WriteLine();
            Console.WriteLine("ONBOARDING & BEST PRACTICES:");
            Console.WriteLine("  26. Dependency Injection    - Configure via DI and run with IWorkflowSmith");
            Console.WriteLine("  27. Workflow Middleware     - Workflow-level middleware behavior");
            Console.WriteLine("  28. Cancellation + Timeout  - Cancellation tokens and timeout middleware");
            Console.WriteLine("  29. Continue On Error       - Aggregate errors and continue execution");
            Console.WriteLine("  30. Compensation Behaviors  - Compensation success vs failures");
            Console.WriteLine("  31. Foundry Reuse            - Reuse foundry across workflows");
            Console.WriteLine("  32. Output Chaining          - Operation output to next input");
            Console.WriteLine("  33. Service Provider Access  - Resolve services inside operations");
            Console.WriteLine("  34. Workflow Timeout         - Workflow-level timeout middleware");
            Console.WriteLine("  35. OTel Auto-Instrumentation - OpenTelemetry auto instrumentation");
            Console.WriteLine("  36. Audit Detail Levels      - Audit verbosity options");
            Console.WriteLine("  37. Persistence Triggers     - Save checkpoints on triggers");
            Console.WriteLine("  38. Instance Signals         - Pause, approve, ship");
            Console.WriteLine("  39. Instance Restart         - Durable resume from a SQLite file");
            Console.WriteLine("  40. Instance SQLite Concurrency - Parallel approve signals");
            Console.WriteLine("  41. Instance Event-Key Fan-out - Publish keyed signals to all matching waiters");
            Console.WriteLine("  42. Instance Signal Delivery - Direct and Channel ingress with keyed publishes");
            Console.WriteLine();
            Console.WriteLine("ADVANCED:");
            Console.WriteLine("  19. Comprehensive Demo      - Full-featured example");
            Console.WriteLine("  20. Operation Creation Patterns - All operation creation methods");
            Console.WriteLine();
            Console.WriteLine("========================================");
            Console.WriteLine("Quick Options:");
            Console.WriteLine("  A   - Run ALL samples (may take a while!)");
            Console.WriteLine("  B   - Run Basic samples only (1-4)");
            Console.WriteLine("  Q   - Quit");
            Console.WriteLine("========================================");
            Console.WriteLine();
            Console.Write("Enter your choice: ");

            var rawInput = Console.ReadLine();
            if (rawInput == null)
            {
                running = false;
                break;
            }

            var input = rawInput.Trim().ToUpperInvariant();

            if (string.IsNullOrEmpty(input))
            {
                Console.WriteLine("Please enter a valid choice.");
                continue;
            }

            switch (input)
            {
                case "Q":
                case "QUIT":
                case "EXIT":
                    running = false;
                    Console.WriteLine("Goodbye!");
                    break;

                case "A":
                case "ALL":
                    await RunAllSamples();
                    break;

                case "B":
                case "BASIC":
                    await RunBasicSamples();
                    break;

                default:
                    if (Samples.ContainsKey(input))
                    {
                        await RunSample(input, Samples[input]);
                    }
                    else
                    {
                        Console.WriteLine($"Invalid choice: {input}");
                        Console.WriteLine("Please enter a sample number (1-42), A for all, B for basic, or Q to quit.");
                    }
                    break;
            }

            if (running && input != "A" && input != "B")
            {
                Console.WriteLine();
                if (Environment.UserInteractive && !Console.IsInputRedirected)
                {
                    Console.WriteLine("Press any key to return to menu...");
                    Console.ReadKey();
                }
                try
                { Console.Clear(); }
                catch (IOException) { /* Console handle not available (e.g. redirected output on .NET Framework) */ }
                PrintHeader();
            }
        }
    }

    private static async Task RunAllSamples()
    {
        Console.WriteLine();
        Console.WriteLine("Running ALL samples...");
        Console.WriteLine("======================");

        var failures = 0;
        foreach (var kvp in Samples)
        {
            if (!await RunSample(kvp.Key, kvp.Value))
            {
                failures++;
            }

            Console.WriteLine();
        }

        if (failures == 0)
        {
            Console.WriteLine("All samples completed successfully.");
        }
        else
        {
            Console.WriteLine($"{failures} sample(s) failed. See errors above.");
        }
        Console.WriteLine();
        if (Environment.UserInteractive && !Console.IsInputRedirected)
        {
            Console.WriteLine("Press any key to return to menu...");
            Console.ReadKey();
        }
        try
        { Console.Clear(); }
        catch (IOException) { /* Console handle not available (e.g. redirected output on .NET Framework) */ }
        PrintHeader();
    }

    private static async Task RunBasicSamples()
    {
        Console.WriteLine();
        Console.WriteLine("Running Basic samples (1-4)...");
        Console.WriteLine("===============================");

        for (int i = 1; i <= 4; i++)
        {
            if (Samples.ContainsKey(i.ToString()))
            {
                await RunSample(i.ToString(), Samples[i.ToString()]);
                Console.WriteLine();
            }
        }

        Console.WriteLine("Basic samples completed successfully.");
        Console.WriteLine();
        if (Environment.UserInteractive && !Console.IsInputRedirected)
        {
            Console.WriteLine("Press any key to return to menu...");
            Console.ReadKey();
        }
        try
        { Console.Clear(); }
        catch (IOException) { /* Console handle not available (e.g. redirected output on .NET Framework) */ }
        PrintHeader();
    }

    private static async Task<bool> RunSample(string number, ISample sample)
    {
        var sampleName = sample.GetType().Name.Replace("Sample", "");

        Console.WriteLine();
        Console.WriteLine($"[RUNNING] Sample {number}: {sampleName}");
        Console.WriteLine($"{"".PadLeft(50, '-')}");

        try
        {
            await sample.RunAsync();
            Console.WriteLine($"[SUCCESS] Sample {number} completed successfully.");
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ERROR] Sample {number} failed: {ex.Message}");
            if (ex.InnerException != null)
            {
                Console.WriteLine($"        Inner Exception: {ex.InnerException.Message}");
            }

            return false;
        }
    }
}
