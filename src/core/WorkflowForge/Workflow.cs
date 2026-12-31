using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using WorkflowForge.Abstractions;

namespace WorkflowForge
{
    /// <summary>
    /// Implementation of IWorkflow for built workflows.
    /// </summary>
    internal sealed class Workflow : IWorkflow
    {
        public Guid Id { get; }
        public string Name { get; }
        public string? Description { get; }
        public string Version { get; }
        public IReadOnlyList<IWorkflowOperation> Operations { get; }
        public IReadOnlyDictionary<string, object?> Properties { get; }
        public DateTimeOffset CreatedAt { get; }
        private readonly IReadOnlyCollection<IWorkflowOperation> _borrowedOperations;
        private bool _disposed;

        public Workflow(
            string name,
            string? description,
            string version,
            IList<IWorkflowOperation> operations,
            IDictionary<string, object?> properties,
            IReadOnlyCollection<IWorkflowOperation>? borrowedOperations = null,
            ISystemTimeProvider? timeProvider = null)
        {
            var time = timeProvider ?? SystemTimeProvider.Instance;
            Id = Guid.NewGuid();
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Description = description;
            Version = version ?? throw new ArgumentNullException(nameof(version));
            Operations = new ReadOnlyCollection<IWorkflowOperation>(
                new List<IWorkflowOperation>(operations ?? throw new ArgumentNullException(nameof(operations))));
            Properties = new Dictionary<string, object?>(properties ?? throw new ArgumentNullException(nameof(properties)));
            _borrowedOperations = borrowedOperations ?? Array.Empty<IWorkflowOperation>();
            CreatedAt = time.UtcNow;
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;

            // Best-effort teardown: a throwing operation must not abort the loop and leak the
            // operations after it. Every operation is disposed, then all failures surface
            // together as an AggregateException.
            List<Exception>? failures = null;
            var disposedOperations = new List<IWorkflowOperation>();
            foreach (var operation in Operations)
            {
                if (operation == null || _borrowedOperations.Any(borrowed => ReferenceEquals(borrowed, operation))
                    || disposedOperations.Any(disposed => ReferenceEquals(disposed, operation)))
                    continue;

                disposedOperations.Add(operation);

                try
                {
                    operation?.Dispose();
                }
                catch (Exception ex)
                {
                    failures ??= new List<Exception>();
                    failures.Add(ex);
                }
            }

            GC.SuppressFinalize(this);

            if (failures != null)
            {
                // Caller-owned operations failed to release resources; swallowing would hide the
                // leak, so the failures surface together after every operation got its chance.
#pragma warning disable S3877 // Dispose should not throw: teardown is complete and best-effort before this fires
                throw new AggregateException("One or more workflow operations failed to dispose.", failures);
#pragma warning restore S3877
            }
        }
    }
}
