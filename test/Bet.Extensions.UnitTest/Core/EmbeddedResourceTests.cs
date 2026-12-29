using System;
using System.IO;
using System.Linq;
using System.Reflection;

using Xunit;

namespace Bet.Extensions.UnitTest.Core
{
    public class EmbeddedResourceTests
    {
        // Use an assembly that is guaranteed to carry manifest resources, without changing the test csproj.
        private static readonly Assembly Asm = typeof(object).Assembly;

        private static string ResourceName => Asm.GetManifestResourceNames().First(n => n.EndsWith(".resources", StringComparison.Ordinal));

        private static string Key => ResourceName.Substring(ResourceName.LastIndexOf('/') + 1);

        [Fact]
        public void GetAsString_Throws_FileNotFound_When_Resource_Missing()
        {
            Assert.Throws<FileNotFoundException>(() => EmbeddedResource.GetAsString(Asm, "no-such-resource.xyz"));
        }

        [Fact]
        public void GetAsStream_Finds_Resource_By_Partial_Name_Case_Insensitive()
        {
            using var stream = EmbeddedResource.GetAsStream(Asm, Key.ToUpperInvariant());

            Assert.NotNull(stream);
            Assert.True(stream.Length > 0);
        }

        [Fact]
        public void GetAsByteArray_Returns_Full_Resource()
        {
            var bytes = EmbeddedResource.GetAsByteArray(Asm, Key);

            Assert.NotNull(bytes);
            Assert.Equal(Asm.GetManifestResourceStream(ResourceName).Length, bytes.Length);
        }

        [Theory]
        [InlineData("definitely-not-there.xyz")]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        public void Missing_Resource_Returns_Null(string? name)
        {
            Assert.Null(EmbeddedResource.GetAsStream(Asm, name));
            Assert.Null(EmbeddedResource.GetAsByteArray(Asm, name));
        }

        [Fact]
        public void CallingAssembly_Variants_Return_Null_When_Missing()
        {
            Assert.Null(EmbeddedResource.GetAsStreamFromCallingAssembly("nope.bin"));
            Assert.Null(EmbeddedResource.GetAsByteArrayFromCallingAssembly("nope.bin"));
        }

        [Fact]
        public void GetAsString_Missing_Throws()
        {
            Assert.ThrowsAny<Exception>(() => EmbeddedResource.GetAsString(Asm, "nope.txt"));
            Assert.ThrowsAny<Exception>(() => EmbeddedResource.GetAsStringFromCallingAssemly("nope.txt"));
        }

        [Fact]
        public void SaveToDisk_Writes_Resource_Bytes()
        {
            var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var path = EmbeddedResource.SaveToDisk(Asm, Key, dir);

                Assert.Equal(Path.Combine(dir, Key), path);
                Assert.Equal(EmbeddedResource.GetAsByteArray(Asm, Key), File.ReadAllBytes(path));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public void SaveToDisk_CallingAssembly_Missing_Creates_Empty_File()
        {
            var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var path = EmbeddedResource.SaveToDisk("missing.bin", dir);

                Assert.True(File.Exists(path));
                Assert.Equal(0, new FileInfo(path).Length);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
