using System;
using WorkflowForge.Options;

namespace WorkflowForge.Tests.ConfigurationTests.WorkflowForgeOptionsTests
{
    /// <summary>
    /// Tests for WorkflowForgeOptions.Clone() method and ICloneable implementation
    /// </summary>
    public class CloneShould
    {
        [Fact]
        public void ImplementICloneable_GivenWorkflowForgeOptions()
        {
            // Arrange
            var options = new WorkflowForgeOptions();

            // Assert
            Assert.IsAssignableFrom<ICloneable>(options);
        }

        [Fact]
        public void CreateIndependentCopy_GivenDefaultConfiguration()
        {
            // Arrange
            var original = new WorkflowForgeOptions();

            // Act - ICloneable.Clone() returns object
            var clone = (WorkflowForgeOptions)original.Clone();

            // Assert
            Assert.NotSame(original, clone);
            Assert.Equal(original.MaxConcurrentWorkflows, clone.MaxConcurrentWorkflows);
        }

        [Fact]
        public void CreateIndependentCopy_GivenCustomConfiguration()
        {
            // Arrange
            var original = new WorkflowForgeOptions
            {
                MaxConcurrentWorkflows = 50
            };

            // Act
            var clone = (WorkflowForgeOptions)original.Clone();

            // Assert
            Assert.NotSame(original, clone);
            Assert.Equal(50, clone.MaxConcurrentWorkflows);
        }

        [Fact]
        public void NotAffectOriginal_GivenCloneIsModified()
        {
            // Arrange
            var original = new WorkflowForgeOptions
            {
                MaxConcurrentWorkflows = 100
            };
            var clone = (WorkflowForgeOptions)original.Clone();

            // Act
            clone.MaxConcurrentWorkflows = 200;

            // Assert
            Assert.Equal(100, original.MaxConcurrentWorkflows);
            Assert.Equal(200, clone.MaxConcurrentWorkflows);
        }

        [Fact]
        public void ReturnStronglyTypedCopy_GivenCloneTyped()
        {
            // Arrange
            var original = new WorkflowForgeOptions
            {
                MaxConcurrentWorkflows = 10
            };

            // Act - CloneTyped() returns WorkflowForgeOptions directly
            var clone = original.CloneTyped();

            // Assert
            Assert.NotSame(original, clone);
            Assert.Equal(10, clone.MaxConcurrentWorkflows);
        }

        [Fact]
        public void CopyEveryProperty_GivenFullyPopulatedConfiguration()
        {
            // Arrange - all six properties Clone() copies
            var original = new WorkflowForgeOptions
            {
                Enabled = false,
                MaxConcurrentWorkflows = 7,
                ContinueOnError = true,
                FailFastCompensation = true,
                ThrowOnCompensationError = true,
                EnableOutputChaining = false
            };

            // Act
            var clone = (WorkflowForgeOptions)original.Clone();

            // Assert
            Assert.NotSame(original, clone);
            Assert.False(clone.Enabled);
            Assert.Equal(7, clone.MaxConcurrentWorkflows);
            Assert.True(clone.ContinueOnError);
            Assert.True(clone.FailFastCompensation);
            Assert.True(clone.ThrowOnCompensationError);
            Assert.False(clone.EnableOutputChaining);

            // Modifying the clone must not affect the original
            clone.Enabled = true;
            clone.MaxConcurrentWorkflows = 99;
            Assert.False(original.Enabled);
            Assert.Equal(7, original.MaxConcurrentWorkflows);
        }
    }
}