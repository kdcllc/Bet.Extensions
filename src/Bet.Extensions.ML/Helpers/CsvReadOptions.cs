using System;
using System.Globalization;

namespace Bet.Extensions.ML.Helpers
{
    /// <summary>
    /// Bet-owned CSV options used by <see cref="FileHelper"/> and <see cref="EmbeddedResourceHelper"/>.
    /// </summary>
    public class CsvReadOptions
    {
        private string _delimiter = ",";

        public CsvReadOptions(CultureInfo cultureInfo)
        {
            CultureInfo = cultureInfo ?? throw new ArgumentNullException(nameof(cultureInfo));
        }

        public CultureInfo CultureInfo { get; }

        /// <summary>
        /// Gets or sets the field delimiter. Any non-empty string is supported, including multi-character delimiters.
        /// </summary>
        public string Delimiter
        {
            get => _delimiter;
            set => _delimiter = string.IsNullOrEmpty(value) ? throw new ArgumentException("Delimiter must not be empty.", nameof(value)) : value;
        }

        public bool HasHeaderRecord { get; set; } = true;
    }
}
