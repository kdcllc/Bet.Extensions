using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

using Microsoft.Extensions.Logging;

using Serilog;

namespace Microsoft.Extensions.Configuration
{
    public static class ConfigurationLoggingDebugExtensions
    {
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Text.RegularExpressions.Regex> PatternCache
            = new System.Collections.Concurrent.ConcurrentDictionary<string, System.Text.RegularExpressions.Regex>(StringComparer.Ordinal);

        /// <summary>
        /// Builds a listing of every configuration key. Values are never included; they are masked as <c>***</c>.
        /// </summary>
        /// <param name="config">The configuration.</param>
        /// <returns>One <c>key=***</c> line per configuration key.</returns>
        public static string GetMaskedDebugView(this IConfiguration config)
            => config.GetMaskedDebugView(null);

        /// <summary>
        /// Builds a listing of every configuration key. Values are masked as <c>***</c> except for keys that match
        /// one of the <paramref name="allowedKeyPatterns"/>.
        /// </summary>
        /// <param name="config">The configuration.</param>
        /// <param name="allowedKeyPatterns">
        /// Case-insensitive key patterns (<c>*</c> matches any characters, e.g. <c>Logging:LogLevel:*</c>) whose values are shown.
        /// Use only for non-secret keys. <c>null</c> or empty masks every value.
        /// </param>
        /// <returns>One <c>key=value</c> or <c>key=***</c> line per configuration key.</returns>
        public static string GetMaskedDebugView(this IConfiguration config, IEnumerable<string>? allowedKeyPatterns)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            var patterns = allowedKeyPatterns?.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray() ?? Array.Empty<string>();

            var sb = new StringBuilder();
            foreach (var item in config.AsEnumerable().OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                var show = patterns.Length > 0 && patterns.Any(p => IsMatch(item.Key, p));
                sb.Append(item.Key).Append('=').AppendLine(show ? item.Value : "***");
            }

            return sb.ToString();
        }

        /// <summary>
        /// Displays all of the application configuration keys (values are masked) based on the Configuration Provider.
        /// </summary>
        /// <param name="config"></param>
        public static void DebugConfigurations(this IConfigurationRoot config)
            => config.DebugConfigurations(null);

        /// <summary>
        /// Displays all of the application configuration keys; values are masked except for keys matching <paramref name="allowedKeyPatterns"/>.
        /// </summary>
        /// <param name="config">The configuration.</param>
        /// <param name="allowedKeyPatterns">Non-secret key patterns whose values are shown (<c>*</c> wildcard, case-insensitive).</param>
        public static void DebugConfigurations(this IConfigurationRoot config, IEnumerable<string>? allowedKeyPatterns)
        {
            using (var logFactory = GetLoggerFactory())
            {
                var logger = logFactory.CreateLogger("Program");
                var allConfigurations = config.GetMaskedDebugView(allowedKeyPatterns);
                logger.LogDebug("{Configuration}", allConfigurations);
            }
        }

        /// <summary>
        /// Displays all of the application configuration keys (values are masked) based on the Configuration Provider.
        /// </summary>
        /// <param name="config"></param>
        public static void DebugConfigurationsWithSerilog(this IConfigurationRoot config)
            => config.DebugConfigurationsWithSerilog(null);

        /// <summary>
        /// Displays all of the application configuration keys with Serilog; values are masked except for keys matching <paramref name="allowedKeyPatterns"/>.
        /// </summary>
        /// <param name="config">The configuration.</param>
        /// <param name="allowedKeyPatterns">Non-secret key patterns whose values are shown (<c>*</c> wildcard, case-insensitive).</param>
        public static void DebugConfigurationsWithSerilog(this IConfigurationRoot config, IEnumerable<string>? allowedKeyPatterns)
        {
            var logger = new LoggerConfiguration()
                                              .MinimumLevel.Debug()
                                              .WriteTo.Debug()
                                              .WriteTo.Console()
                                              .CreateLogger();

            var allConfigurations = config.GetMaskedDebugView(allowedKeyPatterns);
            logger.Debug("{Configuration}", allConfigurations);
        }

        private static bool IsMatch(string key, string pattern)
        {
            var regex = PatternCache.GetOrAdd(
                pattern,
                p => new System.Text.RegularExpressions.Regex(
                    "^" + System.Text.RegularExpressions.Regex.Escape(p).Replace("\\*", ".*") + "$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase
                    | System.Text.RegularExpressions.RegexOptions.CultureInvariant
                    | System.Text.RegularExpressions.RegexOptions.Compiled,
                    TimeSpan.FromSeconds(1)));
            return regex.IsMatch(key);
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
