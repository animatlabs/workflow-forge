using System;
using System.Security.Cryptography;
using System.Text;
using WorkflowForge.Extensions.Persistence;

namespace WorkflowForge.Extensions.Instances
{
    internal static class InstancePersistence
    {
        internal static readonly Guid WorkflowSnapshotId = DeterministicGuid(InstanceSnapshotKeys.WorkflowKeyName);

        internal static PersistenceOptions CreateOptions() => new()
        {
            DeleteSnapshotOnWorkflowComplete = false,
            PersistOnFailure = true,
        };

        private static Guid DeterministicGuid(string input)
        {
#pragma warning disable S4790
            using var sha1 = SHA1.Create();
#pragma warning restore S4790
            var bytes = Encoding.UTF8.GetBytes(input);
            var hash = sha1.ComputeHash(bytes);
            var guidBytes = new byte[16];
            Array.Copy(hash, guidBytes, 16);
            return new Guid(guidBytes);
        }
    }
}