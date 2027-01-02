using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Bet.Extensions.UnitTest.Core
{
    public class ExtensionsTests
    {
        [Theory]
        [InlineData("a1b2-C_3", "abC")]
        [InlineData("123", "")]
        [InlineData("", "")]
        public void KeepAllLetters_Strips_NonLetters(string input, string expected)
        {
            Assert.Equal(expected, input.KeepAllLetters());
        }

        [Fact]
        public void Base64_RoundTrips_And_Handles_Empty()
        {
            var encoded = "hello".ToBase64String();

            Assert.Equal("aGVsbG8=", encoded);
            Assert.Equal("hello", encoded.FromBase64String());
            Assert.Equal("hello", encoded.FromBase64String(Encoding.UTF8));
            Assert.Equal(string.Empty, ((string)null).ToBase64String());
            Assert.Equal(string.Empty, string.Empty.FromBase64String());
        }

        [Fact]
        public void FromBase64String_Invalid_Throws()
        {
            Assert.Throws<FormatException>(() => "not base64!".FromBase64String());
        }

        [Fact]
        public void ToBytes_Returns_Ascii_Bytes_Or_Empty()
        {
            Assert.Equal(new byte[] { 104, 105 }, "hi".ToBytes());
            Assert.Empty(((string)null).ToBytes());
            Assert.Empty(string.Empty.ToBytes());
        }

        [Fact]
        public void ConvertToString_Handles_Array_Range_List_And_Empty()
        {
            var bytes = Encoding.ASCII.GetBytes("abcdef");

            Assert.Equal("abcdef", bytes.ConvertToString());
            Assert.Equal("cde", bytes.ConvertToString(2, 3));
            Assert.Equal("abcdef", ((IList<byte>)bytes.ToList()).ConvertToString());
            Assert.Equal(string.Empty, ((byte[])null).ConvertToString());
            Assert.Equal(string.Empty, Array.Empty<byte>().ConvertToString(0, 0));
            Assert.Equal(string.Empty, ((IList<byte>)new List<byte>()).ConvertToString());
            Assert.Equal(string.Empty, ((IList<byte>)null).ConvertToString());
        }

        [Fact]
        public async Task ToByteArrayAsync_Reads_Whole_Stream_From_Start()
        {
            using var stream = new MemoryStream(new byte[] { 1, 2, 3, 4 });
            stream.Position = 3;

            var result = await stream.ToByteArrayAsync();

            Assert.Equal(new byte[] { 1, 2, 3, 4 }, result);
        }

        [Fact]
        public async Task ToByteArrayAsync_Null_Throws()
        {
            Stream stream = null;
            await Assert.ThrowsAsync<ArgumentNullException>(() => stream.ToByteArrayAsync());
        }

        [Fact]
        public void Batch_Splits_Into_Chunks_Of_Size()
        {
            var chunks = Enumerable.Range(1, 5).Batch(2).Select(c => c.ToArray()).ToList();

            Assert.Equal(3, chunks.Count);
            Assert.Equal(new[] { 1, 2 }, chunks[0]);
            Assert.Equal(new[] { 3, 4 }, chunks[1]);
            Assert.Equal(5, chunks[2][0]);
        }

        [Fact]
        public void Batch_Empty_Source_Returns_No_Chunks()
        {
            Assert.Empty(Enumerable.Empty<int>().Batch(3));
        }

        [Fact]
        public void Flatten_Joins_With_Separator_Head_And_Tail()
        {
            var items = new[] { "a", "b", "c" };

            Assert.Equal("a,b,c", items.Flatten(","));
            Assert.Equal("[a, b, c]", items.Flatten(", ", "[", "]"));
            Assert.Equal("a", new[] { "a" }.Flatten(";"));
        }

        [Fact]
        public void Flatten_Null_Or_Empty_Returns_Empty()
        {
            Assert.Equal(string.Empty, ((IEnumerable<string>)null).Flatten(","));
            Assert.Equal(string.Empty, Array.Empty<string>().Flatten(","));
        }

        [Theory]
        [InlineData(typeof(int), true)]
        [InlineData(typeof(string), true)]
        [InlineData(typeof(decimal), true)]
        [InlineData(typeof(DateTime), true)]
        [InlineData(typeof(Guid), true)]
        [InlineData(typeof(TimeSpan), true)]
        [InlineData(typeof(int?), true)]
        [InlineData(typeof(Guid?), true)]
        [InlineData(typeof(object), false)]
        [InlineData(typeof(List<int>), false)]
        [InlineData(typeof(ExtensionsTests), false)]
        [InlineData(typeof(DayOfWeek), true)]
        [InlineData(typeof(DayOfWeek?), true)]
        [InlineData(typeof(DateTimeOffset), true)] // characterization
        [InlineData(typeof(int[]), false)] // characterization
        public void IsSimpleType_Classifies_Types(Type type, bool expected)
        {
            Assert.Equal(expected, type.IsSimpleType());
        }

        [Fact]
        public void IsSimpleType_Enum_Is_Simple()
        {
            Assert.True(typeof(DayOfWeek).IsSimpleType());
        }

        [Fact]
        public void IsSimpleType_Null_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => ((Type)null!).IsSimpleType());
        }

        [Fact]
        public void Json_Deserialize_Maps_Bytes_To_Object()
        {
            var bytes = Encoding.UTF8.GetBytes("{\"Name\":\"bet\",\"Age\":7}");

            var person = JsonExtensions.Deserialize<Person>(bytes);

            Assert.NotNull(person);
            Assert.Equal("bet", person!.Name);
            Assert.Equal(7, person.Age);
        }

        [Fact]
        public void Json_Deserialize_Invalid_Throws()
        {
            Assert.Throws<SerializationException>(() => JsonExtensions.Deserialize<Person>(Encoding.UTF8.GetBytes("not json")));
        }

        [Fact]
        public void Environments_Has_Default_Map()
        {
            var env = new Environments();

            Assert.Equal(3, env.Count);
            Assert.Equal("dev", env["Development"]);
            Assert.Equal("qa", env["Staging"]);
            Assert.Equal("prod", env["Production"]);
        }

        [Fact]
        public void ValueStopwatch_Measures_Elapsed_And_Rejects_Default()
        {
            var sw = ValueStopwatchHelper.Start();

            Assert.True(sw.IsActive);
            Assert.True(sw.GetElapsedTime() >= TimeSpan.Zero);

            var def = default(System.Diagnostics.ValueStopwatch);
            Assert.False(def.IsActive);
            Assert.Throws<InvalidOperationException>(() => def.GetElapsedTime());
        }

        [Fact]
        public async Task ValueStopwatch_Elapsed_Grows()
        {
            var sw = System.Diagnostics.ValueStopwatch.StartNew();
            await Task.Delay(50);
            Assert.True(sw.GetElapsedTime() >= TimeSpan.FromMilliseconds(20));
        }

        [Fact]
        public void AddIf_Applies_Action_Only_When_Condition_True()
        {
            var services = new ServiceCollection();

            services.AddIf(false, s => s.AddSingleton<string>("no"));
            Assert.Empty(services);

            services.AddIf(true, s => s.AddSingleton<string>("yes"));
            Assert.Equal("yes", services.BuildServiceProvider().GetRequiredService<string>());
        }

        [Fact]
        public void AddIfElse_Picks_Branch_By_Condition()
        {
            var t = new ServiceCollection().AddIfElse(true, s => s.AddSingleton<string>("if"), s => s.AddSingleton<string>("else"));
            var f = new ServiceCollection().AddIfElse(false, s => s.AddSingleton<string>("if"), s => s.AddSingleton<string>("else"));

            Assert.Equal("if", t.BuildServiceProvider().GetRequiredService<string>());
            Assert.Equal("else", f.BuildServiceProvider().GetRequiredService<string>());
        }

        [DataContract]
        public class Person
        {
            [DataMember]
            public string Name { get; set; }

            [DataMember]
            public int Age { get; set; }
        }

        private static class ValueStopwatchHelper
        {
            public static System.Diagnostics.ValueStopwatch Start() => System.Diagnostics.ValueStopwatch.StartNew();
        }
    }
}
