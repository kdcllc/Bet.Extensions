using System;
using System.Collections.Generic;

using Microsoft.Extensions.Logging;

using Serilog.Core;
using Serilog.Events;

namespace Bet.Extensions.Logging.Azure
{
    /// <summary>
    /// Forwards Serilog events to an <see cref="ILoggerFactory"/> (for example one backed by an OpenTelemetry exporter).
    /// </summary>
    internal sealed class OpenTelemetryForwardingSink : ILogEventSink, IDisposable
    {
        private readonly ILoggerFactory _factory;
        private readonly bool _ownsFactory;

        public OpenTelemetryForwardingSink(ILoggerFactory factory, bool ownsFactory)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
            _ownsFactory = ownsFactory;
        }

        public void Emit(LogEvent logEvent)
        {
            if (logEvent == null)
            {
                throw new ArgumentNullException(nameof(logEvent));
            }

            var category = logEvent.Properties.TryGetValue("SourceContext", out var sc) && sc is ScalarValue { Value: string s }
                ? s
                : "Serilog";

            var state = new List<KeyValuePair<string, object?>>
            {
                new KeyValuePair<string, object?>("{OriginalFormat}", logEvent.MessageTemplate.Text),
            };

            foreach (var p in logEvent.Properties)
            {
                state.Add(new KeyValuePair<string, object?>(p.Key, p.Value is ScalarValue sv ? sv.Value : p.Value.ToString()));
            }

            var message = logEvent.RenderMessage();
            _factory.CreateLogger(category).Log(
                Map(logEvent.Level),
                default,
                (IReadOnlyList<KeyValuePair<string, object?>>)state,
                logEvent.Exception,
                (_, _) => message);
        }

        public void Dispose()
        {
            if (_ownsFactory)
            {
                _factory.Dispose();
            }
        }

        private static LogLevel Map(LogEventLevel level) => level switch
        {
            LogEventLevel.Verbose => LogLevel.Trace,
            LogEventLevel.Debug => LogLevel.Debug,
            LogEventLevel.Information => LogLevel.Information,
            LogEventLevel.Warning => LogLevel.Warning,
            LogEventLevel.Error => LogLevel.Error,
            _ => LogLevel.Critical,
        };
    }
}
