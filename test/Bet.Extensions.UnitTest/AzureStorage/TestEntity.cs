using System;

using Azure;
using Azure.Data.Tables;

namespace Bet.Extensions.UnitTest.AzureStorage
{
    /// <summary>
    /// Test entity used by the table tests.
    /// </summary>
    public class TestEntity : ITableEntity
    {
        public string PartitionKey { get; set; } = string.Empty;

        public string RowKey { get; set; } = string.Empty;

        public DateTimeOffset? Timestamp { get; set; }

        public ETag ETag { get; set; }

        public string Value { get; set; } = string.Empty;
    }
}
