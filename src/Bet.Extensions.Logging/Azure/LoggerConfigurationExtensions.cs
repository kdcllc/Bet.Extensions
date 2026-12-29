using System;

using Azure.Monitor.OpenTelemetry.Exporter;

using Bet.Extensions.Logging.Azure;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

using OpenTelemetry.Logs;

namespace Serilog
{
    public static class LoggerConfigurationExtensions
    {
        /// <summary>
        /// Adds the OpenTelemetry Serilog sinks driven by the <see cref="OpenTelemetryOptions"/> configuration section.
        /// Azure Monitor export is enabled by <see cref="OpenTelemetryOptions.ConnectionString"/> and OTLP export by
        /// <see cref="OpenTelemetryOptions.OtlpEndpoint"/>. When neither is configured nothing is registered.
        /// </summary>
        /// <param name="loggerConfiguration">The instance of LoggerConfiguration.</param>
        /// <param name="configuration">The configuration instance.</param>
        /// <param name="sectionName">The options configuration section name.</param>
        /// <param name="enableValidation">The option to enable or disable options validations on the startup.</param>
        /// <returns>The same <paramref name="loggerConfiguration"/>.</returns>
        public static LoggerConfiguration AddOpenTelemetry(
            this LoggerConfiguration loggerConfiguration,
            IConfiguration configuration,
            string sectionName = "OpenTelemetry",
            bool enableValidation = true)
            => loggerConfiguration.AddOpenTelemetry(configuration, sectionName, enableValidation, null, null);

        /// <summary>
        /// Forwards Serilog events to the provided <see cref="ILoggerFactory"/>, which is expected to be OpenTelemetry-enabled.
        /// </summary>
        /// <param name="loggerConfiguration">The instance of LoggerConfiguration.</param>
        /// <param name="factory">The logger factory that receives the events.</param>
        /// <param name="ownsFactory">When true the factory is disposed together with the Serilog logger.</param>
        /// <returns>The same <paramref name="loggerConfiguration"/>.</returns>
        public static LoggerConfiguration AddOpenTelemetry(
            this LoggerConfiguration loggerConfiguration,
            ILoggerFactory factory,
            bool ownsFactory = false)
        {
            if (loggerConfiguration == null)
            {
                throw new ArgumentNullException(nameof(loggerConfiguration));
            }

            if (factory == null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            return loggerConfiguration.WriteTo.Sink(new OpenTelemetryForwardingSink(factory, ownsFactory));
        }

        internal static LoggerConfiguration AddOpenTelemetry(
            this LoggerConfiguration loggerConfiguration,
            IConfiguration configuration,
            string sectionName,
            bool enableValidation,
            Func<string, ILoggerFactory>? azureMonitorFactory,
            Action<LoggerConfiguration, string>? otlpRegistrar)
        {
            if (loggerConfiguration == null)
            {
                throw new ArgumentNullException(nameof(loggerConfiguration));
            }

            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            var options = configuration.Bind<OpenTelemetryOptions>(sectionName, enableValidation);

            if (!string.IsNullOrWhiteSpace(options.OtlpEndpoint))
            {
                if (otlpRegistrar != null)
                {
                    otlpRegistrar(loggerConfiguration, options.OtlpEndpoint);
                }
                else
                {
                    loggerConfiguration.WriteTo.OpenTelemetry(o => o.Endpoint = options.OtlpEndpoint);
                }
            }

            if (!string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                var connectionString = options.ConnectionString;
                var factory = azureMonitorFactory != null
                    ? azureMonitorFactory(connectionString)
                    : LoggerFactory.Create(b => b.AddOpenTelemetry(o =>
                        o.AddAzureMonitorLogExporter(e => e.ConnectionString = connectionString)));

                loggerConfiguration.AddOpenTelemetry(factory, ownsFactory: true);
            }

            return loggerConfiguration;
        }
    }
}
