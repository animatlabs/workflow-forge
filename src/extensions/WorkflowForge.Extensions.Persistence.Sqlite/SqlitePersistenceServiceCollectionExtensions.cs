using System;
using Microsoft.Extensions.DependencyInjection;
using WorkflowForge.Extensions.Persistence.Abstractions;
using WorkflowForge.Extensions.Persistence.Relational;

namespace WorkflowForge.Extensions.Persistence.Sqlite
{
    /// <summary>
    /// Extension methods for registering the SQLite persistence provider in a dependency injection container.
    /// </summary>
    public static class SqlitePersistenceServiceCollectionExtensions
    {
        /// <summary>
        /// Registers <see cref="SqliteWorkflowPersistenceProvider"/> as the singleton
        /// <see cref="IWorkflowPersistenceProvider"/> (and <see cref="IWorkflowPersistenceConditionalSave"/>) so
        /// hosts, the Instances runner, and persistence middleware resolve the same durable provider.
        /// The schema is created lazily on the first persistence operation.
        /// </summary>
        /// <param name="services">The service collection to register the provider in.</param>
        /// <param name="connectionString">SQLite connection string (see <see cref="SqliteWorkflowPersistenceProvider"/>).</param>
        /// <param name="options">Relational options (table names, status promotion); <c>null</c> uses defaults.</param>
        /// <param name="lifetime">Service lifetime for the provider; defaults to singleton.</param>
        /// <returns>The service collection for chaining.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="services"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="connectionString"/> is null or whitespace.</exception>
        public static IServiceCollection AddSqliteWorkflowPersistence(
            this IServiceCollection services,
            string connectionString,
            RelationalPersistenceOptions? options = null,
            ServiceLifetime lifetime = ServiceLifetime.Singleton)
        {
            if (services == null)
            {
                throw new ArgumentNullException(nameof(services));
            }

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentException("Connection string is required.", nameof(connectionString));
            }

            services.Add(new ServiceDescriptor(
                typeof(SqliteWorkflowPersistenceProvider),
                _ => new SqliteWorkflowPersistenceProvider(connectionString, options),
                lifetime));
            services.Add(new ServiceDescriptor(
                typeof(IWorkflowPersistenceProvider),
                provider => provider.GetRequiredService<SqliteWorkflowPersistenceProvider>(),
                lifetime));
            services.Add(new ServiceDescriptor(
                typeof(IWorkflowPersistenceConditionalSave),
                provider => provider.GetRequiredService<SqliteWorkflowPersistenceProvider>(),
                lifetime));
            return services;
        }
    }
}
