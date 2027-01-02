using System;
using System.Threading.Tasks;

using Bet.Extensions.Logging;

using Microsoft.Extensions.Logging;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.Logging
{
    public class ExecutionLoggerTests
    {
        [Fact]
        public void Ctor_Should_Throw_On_Null_Logger()
        {
            var ex = Assert.Throws<ArgumentNullException>(() => new ExecutionLogger(null!));
            Assert.Equal("logger", ex.ParamName);
        }

        [Fact]
        public async Task Should_Return_Result_Without_Logging_When_Debug_Disabled()
        {
            var logger = new Mock<ILogger>();
            logger.Setup(x => x.IsEnabled(LogLevel.Debug)).Returns(false);

            var result = await new ExecutionLogger(logger.Object).ExecuteAndLogAsync(() => Task.FromResult(42), "M");

            Assert.Equal(42, result);
            logger.Verify(x => x.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
        }

        [Fact]
        public async Task Should_Log_Debug_With_Method_Name_When_Enabled()
        {
            var logger = new Mock<ILogger>();
            logger.Setup(x => x.IsEnabled(LogLevel.Debug)).Returns(true);

            var result = await new ExecutionLogger(logger.Object).ExecuteAndLogAsync(() => Task.FromResult("ok"), "MyMethod");

            Assert.Equal("ok", result);
            logger.Verify(
                x => x.Log(
                    LogLevel.Debug,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString() !.Contains("[Executing][MyMethod]")),
                    null,
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task Should_Log_Error_And_Rethrow_When_Action_Fails()
        {
            var logger = new Mock<ILogger>();
            logger.Setup(x => x.IsEnabled(LogLevel.Debug)).Returns(true);
            var failure = new InvalidOperationException("bad");

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => new ExecutionLogger(logger.Object).ExecuteAndLogAsync<int>(() => throw failure, "Boom"));

            Assert.Same(failure, ex);
            logger.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString() !.Contains("[Executing][Boom]")),
                    failure,
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task Should_Propagate_Exception_Without_Logging_When_Debug_Disabled()
        {
            var logger = new Mock<ILogger>();
            logger.Setup(x => x.IsEnabled(LogLevel.Debug)).Returns(false);

            await Assert.ThrowsAsync<ArgumentException>(
                () => new ExecutionLogger(logger.Object).ExecuteAndLogAsync<int>(() => throw new ArgumentException("x"), "M"));

            logger.Verify(x => x.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
        }
    }
}
