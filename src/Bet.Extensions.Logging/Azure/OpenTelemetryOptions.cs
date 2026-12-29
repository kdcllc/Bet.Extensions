namespace Bet.Extensions.Logging.Azure
{
    /// <summary>
    /// The options for the OpenTelemetry Serilog sink registration.
    /// </summary>
    public class OpenTelemetryOptions
    {
        /// <summary>
        /// Azure Monitor (Application Insights) connection string. When empty the Azure Monitor export is a no-op.
        /// </summary>
        public string ConnectionString { get; set; } = string.Empty;

        /// <summary>
        /// Optional OTLP endpoint (for example http://localhost:4317). When empty the OTLP export is a no-op.
        /// </summary>
        public string OtlpEndpoint { get; set; } = string.Empty;
    }
}
