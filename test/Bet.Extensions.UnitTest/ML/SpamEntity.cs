using System;

using Azure;
using Azure.Data.Tables;

namespace Bet.Extensions.UnitTest.ML
{
    public class SpamEntity : ITableEntity
    {
        public SpamEntity()
        {
        }

        public SpamEntity(string partitionKey, string rowKey, string label, string message)
        {
            PartitionKey = partitionKey;
            RowKey = rowKey;
            Label = label;
            Message = message;
        }

        public string PartitionKey { get; set; } = string.Empty;

        public string RowKey { get; set; } = string.Empty;

        public DateTimeOffset? Timestamp { get; set; }

        public ETag ETag { get; set; }

        public string Label { get; set; } = string.Empty;

        public string Message { get; set; } = string.Empty;
    }
}
