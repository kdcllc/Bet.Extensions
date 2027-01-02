using System;
using System.Collections.Generic;
using System.Linq;
using Bet.Extensions.Logging.Azure;
using Bet.Extensions.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Serilog;
using Xunit;
using ILogger = Microsoft.Extensions.Logging.ILogger;

namespace Bet.Extensions.UnitTest.Logging
{
    public class LoggingExtensionsTests
    {
        private const string ValidGuid = "8a6a3d2e-1f0b-4c1a-9a55-0c1d2e3f4a5b";

        [Fact]
        public void DebugConfigurations_Should_Not_Mutate_Configuration()
        {
            var config = Build(new () { ["A:B"] = "1" });

            config.DebugConfigurations();
            config.DebugConfigurationsWithSerilog();

            Assert.Equal("1", config["A:B"]);
        }

        [Fact]
        public void GetMaskedDebugView_Contains_Key_And_Masks_Value()
        {
            var config = Build(new () { ["Secrets:Password"] = "s3cr3t-value-123" });

            var view = config.GetMaskedDebugView();

            Assert.Contains("Secrets:Password=***", view);
            Assert.DoesNotContain("s3cr3t-value-123", view);
        }

        [Fact]
        public void GetMaskedDebugView_AllowList_Shows_Listed_Key_And_Masks_Others()
        {
            var config = Build(new ()
            {
                ["Logging:LogLevel:Default"] = "Warning",
                ["Secrets:Password"] = "s3cr3t-value-123",
            });

            var view = config.GetMaskedDebugView(new[] { "Logging:LogLevel:*" });

            Assert.Contains("Logging:LogLevel:Default=Warning", view);
            Assert.Contains("Secrets:Password=***", view);
            Assert.DoesNotContain("s3cr3t-value-123", view);
        }

        [Fact]
        public void GetMaskedDebugView_Empty_AllowList_Masks_Everything()
        {
            var config = Build(new () { ["A:B"] = "visible" });

            Assert.Contains("A:B=***", config.GetMaskedDebugView(Array.Empty<string>()));
            Assert.DoesNotContain("visible", config.GetMaskedDebugView(null));
        }

        [Fact]
        public void DebugConfigurations_Does_Not_Write_Values_To_Console()
        {
            var config = Build(new () { ["Secrets:Password"] = "s3cr3t-value-123" });
            var original = Console.Out;
            using var sw = new System.IO.StringWriter();
            try
            {
                Console.SetOut(sw);
                config.DebugConfigurations();
                config.DebugConfigurationsWithSerilog();
            }
            finally
            {
                Console.SetOut(original);
            }

            Assert.DoesNotContain("s3cr3t-value-123", sw.ToString());
        }

        [Fact]
        public void OpenTelemetry_Is_NoOp_When_Not_Configured()
        {
            var lc = new LoggerConfiguration();

            Assert.Same(lc, lc.AddOpenTelemetry(Build(new ())));
        }

        [Fact]
        public void OpenTelemetry_Throws_On_Null_Args()
        {
            Assert.Throws<ArgumentNullException>(() => new LoggerConfiguration().AddOpenTelemetry((IConfiguration)null!));
            Assert.Throws<ArgumentNullException>(() => new LoggerConfiguration().AddOpenTelemetry((ILoggerFactory)null!));
        }

        [Fact]
        public void OpenTelemetry_ConnectionString_Registers_Sink_Without_Network()
        {
            var provider = new CapturingProvider();
            string? seen = null;
            var config = Build(new () { ["OpenTelemetry:ConnectionString"] = "InstrumentationKey=" + ValidGuid });

            using var logger = new LoggerConfiguration()
                .AddOpenTelemetry(
                    config,
                    "OpenTelemetry",
                    true,
                    cs =>
                    {
                        seen = cs;
                        return LoggerFactory.Create(b => b.AddProvider(provider));
                    },
                    null)
                .CreateLogger();
            logger.Information("hello");

            Assert.Equal("InstrumentationKey=" + ValidGuid, seen);
            Assert.Single(provider.Entries);
        }

        [Fact]
        public void OpenTelemetry_OtlpEndpoint_Registers_Otlp_Only()
        {
            string? endpoint = null;
            var factoryCalled = false;
            var config = Build(new () { ["OpenTelemetry:OtlpEndpoint"] = "http://127.0.0.1:4317" });

            new LoggerConfiguration().AddOpenTelemetry(
                config,
                "OpenTelemetry",
                true,
                _ =>
                {
                    factoryCalled = true;
                    return LoggerFactory.Create(_ => { });
                },
                (_, e) => endpoint = e);

            Assert.Equal("http://127.0.0.1:4317", endpoint);
            Assert.False(factoryCalled);
        }

        [Fact]
        public void OpenTelemetry_Nothing_Registered_When_Not_Configured()
        {
            var called = false;

            new LoggerConfiguration().AddOpenTelemetry(
                Build(new ()),
                "OpenTelemetry",
                true,
                _ =>
                {
                    called = true;
                    return LoggerFactory.Create(_ => { });
                },
                (_, _) => called = true);

            Assert.False(called);
        }

        [Fact]
        public void OpenTelemetry_Forwards_Events_To_LoggerFactory()
        {
            var provider = new CapturingProvider();
            using var factory = LoggerFactory.Create(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(provider));
            using var logger = new LoggerConfiguration().MinimumLevel.Verbose().AddOpenTelemetry(factory).CreateLogger();

            logger.ForContext("SourceContext", "My.Category").Warning(new InvalidOperationException("boom"), "user {Id} failed", 42);

            var entry = Assert.Single(provider.Entries);
            Assert.Equal("My.Category", entry.Category);
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.Equal("user 42 failed", entry.Message);
            Assert.IsType<InvalidOperationException>(entry.Exception);
            Assert.Contains(entry.State, kv => kv.Key == "Id" && Equals(kv.Value, 42));
        }

        [Fact]
        public void OpenTelemetry_Options_Default_To_Empty()
        {
            var o = new OpenTelemetryOptions();

            Assert.Equal(string.Empty, o.ConnectionString);
            Assert.Equal(string.Empty, o.OtlpEndpoint);
        }

        private static IConfigurationRoot Build(Dictionary<string, string?> values)
            => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

        // A class, not a record: StyleCop SA1201 crashes (AD0001) on record declarations.
        private sealed class Entry
        {
            public Entry(string category, LogLevel level, string message, Exception? exception, List<KeyValuePair<string, object?>> state)
            {
                Category = category;
                Level = level;
                Message = message;
                Exception = exception;
                State = state;
            }

            public string Category { get; }

            public LogLevel Level { get; }

            public string Message { get; }

            public Exception? Exception { get; }

            public List<KeyValuePair<string, object?>> State { get; }
        }

        private sealed class CapturingProvider : ILoggerProvider
        {
            public List<Entry> Entries { get; } = new ();

            public ILogger CreateLogger(string categoryName) => new Capture(this, categoryName);

            public void Dispose()
            {
            }

            private sealed class Capture : ILogger
            {
                private readonly CapturingProvider _p;
                private readonly string _c;

                public Capture(CapturingProvider p, string c)
                {
                    _p = p;
                    _c = c;
                }

                public IDisposable? BeginScope<TState>(TState state)
                    where TState : notnull => null;

                public bool IsEnabled(LogLevel logLevel) => true;

                public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                {
                    var kv = (state as IEnumerable<KeyValuePair<string, object?>>)?.ToList() ?? new ();
                    _p.Entries.Add(new Entry(_c, logLevel, formatter(state, exception), exception, kv));
                }
            }
        }
    }
}
