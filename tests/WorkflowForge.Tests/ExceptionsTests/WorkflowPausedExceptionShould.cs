using System;
using WorkflowForge.Exceptions;

namespace WorkflowForge.Tests.ExceptionsTests
{
    /// <summary>
    /// Tests for <see cref="WorkflowPausedException"/>.
    /// </summary>
    public class WorkflowPausedExceptionShould
    {
        [Fact]
        public void SetSignalName_GivenSignalNameOnly()
        {
            var exception = new WorkflowPausedException("approve");

            Assert.Equal("approve", exception.SignalName);
            Assert.Null(exception.EventKey);
        }

        [Fact]
        public void KeepMessageSemantics_GivenTwoStringArguments()
        {
            var exception = new WorkflowPausedException("approve", "custom pause message");

            Assert.Equal("approve", exception.SignalName);
            Assert.Null(exception.EventKey);
            Assert.Equal("custom pause message", exception.Message);
        }

        [Fact]
        public void SetEventKey_GivenSignalNameAndEventKey()
        {
            var exception = new WorkflowPausedException("approve", "order-42", null);

            Assert.Equal("approve", exception.SignalName);
            Assert.Equal("order-42", exception.EventKey);
        }

        [Fact]
        public void UseDefaultMessage_GivenEventKeyWithoutMessage()
        {
            var exception = new WorkflowPausedException("approve", "order-42", null);

            Assert.Contains("approve", exception.Message);
            Assert.Contains("order-42", exception.Message);
        }

        [Fact]
        public void UseCustomMessage_GivenEventKeyAndMessage()
        {
            var exception = new WorkflowPausedException("approve", "order-42", "waiting for the warehouse");

            Assert.Equal("waiting for the warehouse", exception.Message);
            Assert.Equal("order-42", exception.EventKey);
        }

        [Fact]
        public void ThrowArgumentNullException_GivenNullSignalName()
        {
            Assert.Throws<ArgumentNullException>(() => new WorkflowPausedException(null!, "order-42", null));
        }

        [Fact]
        public void ThrowArgumentException_GivenWhitespaceSignalName()
        {
            Assert.Throws<ArgumentException>(() => new WorkflowPausedException("  ", "order-42", null));
        }

        [Fact]
        public void BeAssignableToWorkflowForgeException_GivenConstruction()
        {
            var exception = new WorkflowPausedException("approve", "order-42", null);

            Assert.IsAssignableFrom<WorkflowForgeException>(exception);
        }
    }
}
