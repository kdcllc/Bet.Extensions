using System;
using System.Globalization;

// Compatibility shim: CsvHelper 34 removed CsvHelper.Configuration.CsvConfiguration.
// Keeps the public FileHelper/EmbeddedResourceHelper signatures source compatible.
namespace CsvHelper.Configuration
{
    public class CsvConfiguration
    {
        public CsvConfiguration(CultureInfo cultureInfo)
        {
            CultureInfo = cultureInfo ?? throw new ArgumentNullException(nameof(cultureInfo));
        }

        public CultureInfo CultureInfo { get; }

        public string Delimiter { get; set; } = ",";

        public bool HasHeaderRecord { get; set; } = true;

        public object? BadDataFound { get; set; }

        public object? HeaderValidated { get; set; }

        public object? MissingFieldFound { get; set; }
    }
}
