using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

using Bet.Extensions.ML.Helpers;

using Xunit;

namespace Bet.Extensions.UnitTest.ML
{
    public class CsvRecordMapperTests
    {
        [Fact]
        public void CsvReadOptions_Rejects_Empty_Delimiter_And_Null_Culture()
        {
            Assert.Throws<ArgumentNullException>(() => new CsvReadOptions(null!));
            var options = new CsvReadOptions(CultureInfo.InvariantCulture);
            Assert.Throws<ArgumentException>(() => options.Delimiter = string.Empty);
            Assert.Equal(",", options.Delimiter);
            Assert.True(options.HasHeaderRecord);
        }

        [Fact]
        public void Read_With_Header_Maps_By_Name_Case_Insensitive_And_Ignores_Unknown_Columns()
        {
            var csv = "count,NAME,extra,score\n3,alpha,x,1.5\n4,\"be,ta\",y,\n";
            var rows = FileHelper_Read(csv, new CsvReadOptions(CultureInfo.InvariantCulture));

            Assert.Equal(2, rows.Count);
            Assert.Equal("alpha", rows[0].Name);
            Assert.Equal(3, rows[0].Count);
            Assert.Equal(1.5, rows[0].Score);
            Assert.Equal("be,ta", rows[1].Name);
            Assert.Null(rows[1].Score);
        }

        [Fact]
        public void Read_Without_Header_Maps_By_Position()
        {
            var options = new CsvReadOptions(CultureInfo.InvariantCulture) { HasHeaderRecord = false };
            var rows = FileHelper_Read("alpha;7\nbeta;8\n", options, ";");

            Assert.Equal(2, rows.Count);
            Assert.Equal("alpha", rows[0].Name);
            Assert.Equal(7, rows[0].Count);
            Assert.Equal(8, rows[1].Count);
        }

        [Fact]
        public void Read_Without_Header_Maps_Base_Type_Properties_Before_Derived_In_Declaration_Order()
        {
            var options = new CsvReadOptions(CultureInfo.InvariantCulture) { HasHeaderRecord = false };
            var rows = CsvRecordMapper.Read<DerivedRow>(new StringReader("a,1,c,4\n"), options);

            var row = Assert.Single(rows);
            Assert.Equal("a", row.First);
            Assert.Equal(1, row.Second);
            Assert.Equal("c", row.Third);
            Assert.Equal(4, row.Fourth);
        }

        [Fact]
        public void Read_Supports_Multi_Character_Delimiter_With_Quotes()
        {
            var options = new CsvReadOptions(CultureInfo.InvariantCulture) { Delimiter = "||" };
            var rows = FileHelper_Read("Name||Count\r\nal|pha||3\r\n\"be||ta\"\"x\"||4\r\n", options);

            Assert.Equal(2, rows.Count);
            Assert.Equal("al|pha", rows[0].Name);
            Assert.Equal(3, rows[0].Count);
            Assert.Equal("be||ta\"x", rows[1].Name);
            Assert.Equal(4, rows[1].Count);
        }

        [Fact]
        public void Write_With_Header_Orders_Base_Type_Columns_Before_Derived()
        {
            var options = new CsvReadOptions(CultureInfo.InvariantCulture) { HasHeaderRecord = true };
            var input = new List<DerivedRow> { new DerivedRow { First = "a", Second = 1, Third = "c", Fourth = 4 } };

            using var writer = new StringWriter(CultureInfo.InvariantCulture);
            CsvRecordMapper.Write(writer, input, options);

            var lines = writer.ToString().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal("First,Second,Third,Fourth", lines[0]);
            Assert.Equal("a,1,c,4", lines[1]);
        }

        [Theory]
        [InlineData(",")]
        [InlineData(";")]
        [InlineData("||")]
        public void Write_Then_Read_RoundTrips(string delimiter)
        {
            var options = new CsvReadOptions(CultureInfo.InvariantCulture) { Delimiter = delimiter };
            var input = new List<Row>
            {
                new Row { Name = "a" + delimiter + "b", Count = 1, Score = 2.5 },
                new Row { Name = "q\"uote", Count = 2, Score = null },
            };

            using var writer = new StringWriter(CultureInfo.InvariantCulture);
            CsvRecordMapper.Write(writer, input, options);
            var text = writer.ToString();
            Assert.StartsWith("Name" + delimiter + "Count" + delimiter + "Score", text);

            var rows = CsvRecordMapper.Read<Row>(new StringReader(text), options);

            Assert.Equal(2, rows.Count);
            Assert.Equal("a" + delimiter + "b", rows[0].Name);
            Assert.Equal(2.5, rows[0].Score);
            Assert.Equal("q\"uote", rows[1].Name);
            Assert.Null(rows[1].Score);
        }

        [Fact]
        public void Write_Then_Read_RoundTrips_Fields_Containing_Delimiter_Characters()
        {
            var options = new CsvReadOptions(CultureInfo.InvariantCulture) { Delimiter = "||" };
            var input = new[] { new Row { Name = "a|", Count = 1 }, new Row { Name = "|b", Count = 2 } };

            using var writer = new StringWriter(CultureInfo.InvariantCulture);
            CsvRecordMapper.Write(writer, input, options);
            var rows = CsvRecordMapper.Read<Row>(new StringReader(writer.ToString()), options);

            Assert.Equal(2, rows.Count);
            Assert.Equal("a|", rows[0].Name);
            Assert.Equal(1, rows[0].Count);
            Assert.Equal("|b", rows[1].Name);
            Assert.Equal(2, rows[1].Count);
        }

        [Fact]
        public void Write_Without_Header_Omits_Header_Row()
        {
            var options = new CsvReadOptions(CultureInfo.InvariantCulture) { HasHeaderRecord = false };
            using var writer = new StringWriter(CultureInfo.InvariantCulture);
            CsvRecordMapper.Write(writer, new[] { new Row { Name = "a", Count = 1 } }, options);

            Assert.DoesNotContain("Name", writer.ToString());
            Assert.StartsWith("a,1", writer.ToString());
        }

        [Fact]
        public void Null_Arguments_Throw()
        {
            var options = new CsvReadOptions(CultureInfo.InvariantCulture);
            Assert.Throws<ArgumentNullException>(() => CsvRecordMapper.Read<Row>(null!, options));
            Assert.Throws<ArgumentNullException>(() => CsvRecordMapper.Read<Row>(new StringReader(string.Empty), null!));
            Assert.Throws<ArgumentNullException>(() => CsvRecordMapper.Write<Row>(new StringWriter(), null!, options));
        }

        private static List<Row> FileHelper_Read(string csv, CsvReadOptions options, string? delimiter = null)
        {
            if (delimiter != null)
            {
                options.Delimiter = delimiter;
            }

            return CsvRecordMapper.Read<Row>(new StringReader(csv), options);
        }

        public class Row
        {
            public string? Name { get; set; }

            public int Count { get; set; }

            public double? Score { get; set; }
        }

        // Derived is declared first on purpose: its MetadataTokens are lower than the base type's.
        public class DerivedRow : BaseRow
        {
            public string? Third { get; set; }

            public int Fourth { get; set; }
        }

        public class BaseRow
        {
            public string? First { get; set; }

            public int Second { get; set; }
        }
    }
}
