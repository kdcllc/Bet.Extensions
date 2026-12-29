using System;
using System.Linq;
using System.Text;

using Microsoft.Extensions.Logging;

using Serilog;

namespace Microsoft.Extensions.Configuration
{
    public static class ConfigurationLoggingDebugExtensions
    {
        /// <summary>
        /// Builds a listing of every configuration key. Values are never included; they are masked as <c>***</c>.
        /// </summary>
        /// <param name="config">The configuration.</param>
        /// <returns>One <c>key=***</c> line per configuration key.</returns>
        public static string GetMaskedDebugView(this IConfiguration config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var sb = new StringBuilder();
            foreach (var key in config.AsEnumerable().Select(x => x.Key).OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            {
                sb.Append(key).AppendLine("=***");
            }

            return sb.ToString();
        }

        /// <summary>
        /// Displays all of the application configuration keys (values are masked) based on the Configuration Provider.
        /// </summary>
        /// <param name="config"></param>
        public static void DebugConfigurations(this IConfigurationRoot config)
        {
            using (var logFactory = GetLoggerFactory())
            {
                var logger = logFactory.CreateLogger("Program");
                var allConfigurations = config.GetMaskedDebugView();
                logger.LogDebug("{Configuration}", allConfigurations);
            }
        }

        /// <summary>
        /// Displays all of the application configuration keys (values are masked) based on the Configuration Provider.
        /// </summary>
        /// <param name="config"></param>
        public static void DebugConfigurationsWithSerilog(this IConfigurationRoot config)
        {
            var logger = new LoggerConfiguration()
                                              .MinimumLevel.Debug()
                                              .WriteTo.Debug()
                                              .WriteTo.Console()
                                              .CreateLogger();

            var allConfigurations = config.GetMaskedDebugView();
            logger.Debug("{Configuration}", allConfigurations);
        }

        /// <summary>
        ///  Logging migration https://docs.microsoft.com/en-us/aspnet/core/migration/logging-nonaspnetcore?view=aspnetcore-2.2.
        /// </summary>
        /// <returns></returns>
        private static ILoggerFactory GetLoggerFactory()
        {
            return LoggerFactory.Create(builder =>
            {
                builder.AddDebug();
                builder.AddConsole();
                builder.AddFilter((_) => true);
            });
        }
    }
}
