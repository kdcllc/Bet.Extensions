using System;

using Bet.Extensions.Testing.Logging;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Xunit;

namespace Bet.Extensions.UnitTest.Testing
{
    public class TestingLoggingTests
    {
        [Fact]
        public void XunitTestOutputHelper_Should_Capture_Lines()
        {
            var helper = new XunitTestOutputHelper();
            helper.WriteLine("one");
            helper.WriteLine("two {0}", 2);

            Assert.Equal("one" + Environment.NewLine + "two 2" + Environment.NewLine, helper.Output);
        }

        [Fact]
        public void XunitTestOutputHelper_Write_Should_Append_Without_Newline_And_Honor_Throw()
        {
            var helper = new XunitTestOutputHelper();
            helper.Write("a");
            helper.Write("{0}-{1}", "b", 2);

            Assert.Equal("ab-2", helper.Output);

            helper.Throw = true;
            Assert.Equal("Bam!", Assert.Throws<Exception>(() => helper.Write("x")).Message);
            Assert.Equal("Bam!", Assert.Throws<Exception>(() => helper.Write("x {0}", 1)).Message);
            Assert.Equal("ab-2", helper.Output);
        }

        [Fact]
        public void XunitTestOutputHelper_Should_Throw_When_Configured()
        {
            var helper = new XunitTestOutputHelper { Throw = true };

            Assert.Equal("Bam!", Assert.Throws<Exception>(() => helper.WriteLine("x")).Message);
            Assert.Equal("Bam!", Assert.Throws<Exception>(() => helper.WriteLine("x {0}", 1)).Message);
            Assert.Equal(string.Empty, helper.Output);
        }

        [Fact]
        public void XunitLogger_Should_Write_Prefixed_Multiline_Message_With_Exception()
        {
            var helper = new XunitTestOutputHelper();
            var logger = new XunitLogger(helper, "Cat", LogLevel.Information, null);

            logger.Log(LogLevel.Error, 0, "line1" + Environment.NewLine + "line2", new InvalidOperationException("boom"), (s, e) => s);

            Assert.Contains("Cat Error: line1", helper.Output);
            Assert.Contains("line2", helper.Output);
            Assert.Contains("InvalidOperationException: boom", helper.Output);
        }

        [Fact]
        public void XunitLogger_Should_Use_Elapsed_Seconds_When_LogStart_Set()
        {
            var helper = new XunitTestOutputHelper();
            var logger = new XunitLogger(helper, "Cat", LogLevel.Trace, DateTimeOffset.UtcNow.AddSeconds(-5));

            logger.Log(LogLevel.Information, 0, "msg", null!, (s, e) => s);

            Assert.Matches(@"^\| \[\d+[.,]\d{3}s\] Cat Information: msg", helper.Output);
        }

        [Fact]
        public void XunitLogger_Should_Filter_Below_MinLevel()
        {
            var helper = new XunitTestOutputHelper();
            var logger = new XunitLogger(helper, "Cat", LogLevel.Warning, null);

            logger.Log(LogLevel.Information, 0, "hidden", null!, (s, e) => s);

            Assert.False(logger.IsEnabled(LogLevel.Information));
            Assert.True(logger.IsEnabled(LogLevel.Error));
            Assert.Equal(string.Empty, helper.Output);
        }

        [Fact]
        public void XunitLogger_Should_Swallow_Output_Failures_And_Provide_Disposable_Scope()
        {
            var helper = new XunitTestOutputHelper { Throw = true };
            var logger = new XunitLogger(helper, "Cat", LogLevel.Trace, null);

            logger.Log(LogLevel.Information, 0, "msg", null!, (s, e) => s);

            using var scope = logger.BeginScope("state");
            Assert.NotNull(scope);
        }

        [Fact]
        public void XunitLoggerProvider_Should_Create_Logger_Honoring_MinLevel()
        {
            var helper = new XunitTestOutputHelper();
            using var provider = new XunitLoggerProvider(helper, LogLevel.Error);

            var logger = provider.CreateLogger("C");

            Assert.IsType<XunitLogger>(logger);
            Assert.False(logger.IsEnabled(LogLevel.Warning));
            Assert.True(logger.IsEnabled(LogLevel.Critical));
        }

        [Fact]
        public void XunitLoggerProvider_Default_Ctor_Enables_Trace()
        {
            using var provider = new XunitLoggerProvider(new XunitTestOutputHelper());

            Assert.True(provider.CreateLogger("C").IsEnabled(LogLevel.Trace));
        }

        [Fact]
        public void TestLoggerBuilder_With_Builder_Extensions_Should_Write_To_Output()
        {
            var helper = new XunitTestOutputHelper();
            using var factory = TestLoggerBuilder.Create(b => b.SetMinimumLevel(LogLevel.Trace).AddXunit(helper));

            factory.CreateLogger("A").LogInformation("hello");

            Assert.Contains("A Information: hello", helper.Output);
        }

        [Fact]
        public void BuilderExtension_With_MinLevel_Should_Filter()
        {
            var helper = new XunitTestOutputHelper();
            using var factory = TestLoggerBuilder.Create(b => b.SetMinimumLevel(LogLevel.Trace).AddXunit(helper, LogLevel.Warning));

            var logger = factory.CreateLogger("A");
            logger.LogInformation("no");
            logger.LogWarning("yes");

            Assert.DoesNotContain("no", helper.Output);
            Assert.Contains("A Warning: yes", helper.Output);
        }

        [Fact]
        public void BuilderExtension_With_LogStart_Should_Write_Elapsed()
        {
            var helper = new XunitTestOutputHelper();
            using var factory = TestLoggerBuilder.Create(b => b.SetMinimumLevel(LogLevel.Trace).AddXunit(helper, LogLevel.Trace, DateTimeOffset.UtcNow));

            factory.CreateLogger("A").LogInformation("t");

            Assert.Matches(@"\[\d+[.,]\d{3}s\] A Information: t", helper.Output);
        }

        [Fact]
        public void FactoryExtensions_Should_Add_Providers_And_Return_Same_Factory()
        {
            var helper = new XunitTestOutputHelper();
            using var factory = new LoggerFactory();

            var r1 = factory.AddXunit(helper);
            var r2 = factory.AddXunit(helper, LogLevel.Error);
            var r3 = factory.AddXunit(helper, LogLevel.Trace, DateTimeOffset.UtcNow);

            Assert.Same(factory, r1);
            Assert.Same(factory, r2);
            Assert.Same(factory, r3);

            factory.CreateLogger("F").LogTrace("zzz");

            // the Trace-level providers (1st and 3rd) both write; the Error-level one does not.
            Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(helper.Output, "F Trace: zzz").Count);
        }

        [Fact]
        public void TestLoggerBuilder_Should_Resolve_Factory_From_Services()
        {
            using var factory = TestLoggerBuilder.Create(b => { });

            Assert.NotNull(factory);
            Assert.NotNull(factory.CreateLogger("x"));
        }

        [RunnableInDebugOnly]
        public void RunnableInDebugOnly_Attribute_Body()
        {
            Assert.True(System.Diagnostics.Debugger.IsAttached);
        }

        [Fact]
        public void RunnableInDebugOnlyAttribute_Should_Skip_Unless_Debugger_Attached()
        {
            var attr = new RunnableInDebugOnlyAttribute();

            if (System.Diagnostics.Debugger.IsAttached)
            {
                Assert.Null(attr.Skip);
            }
            else
            {
                Assert.Equal("Only running in interactive mode.", attr.Skip);
            }
        }
    }
}
