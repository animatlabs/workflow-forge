using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Sqlite.Tests.TestSupport;
using Xunit;

namespace WorkflowForge.Extensions.Persistence.Sqlite.Tests;

public class SqliteServiceCollectionShould
{
    [Fact]
    public void RegisterProviderAsAllPersistenceInterfaces()
    {
        var databasePath = TempDatabase.NewPath();
        try
        {
            var services = new ServiceCollection();
            services.AddSqliteWorkflowPersistence($"Data Source={databasePath}");
            using var provider = services.BuildServiceProvider();

            var concrete = provider.GetRequiredService<SqliteWorkflowPersistenceProvider>();
            Assert.Same(concrete, provider.GetRequiredService<IWorkflowPersistenceProvider>());
            Assert.Same(concrete, provider.GetRequiredService<IWorkflowPersistenceConditionalSave>());
        }
        finally
        {
            TempDatabase.TryDelete(databasePath);
        }
    }

    [Fact]
    public void RespectConfiguredLifetime()
    {
        var services = new ServiceCollection();
        services.AddSqliteWorkflowPersistence("Data Source=unused.db", lifetime: ServiceLifetime.Transient);
        using var provider = services.BuildServiceProvider();

        Assert.NotSame(
            provider.GetRequiredService<SqliteWorkflowPersistenceProvider>(),
            provider.GetRequiredService<SqliteWorkflowPersistenceProvider>());
    }

    [Fact]
    public void Throw_GivenInvalidArguments()
    {
        Assert.Throws<ArgumentNullException>(() => SqlitePersistenceServiceCollectionExtensions.AddSqliteWorkflowPersistence(null!, "Data Source=x.db"));
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddSqliteWorkflowPersistence(" "));
    }
}
