using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;


namespace Bet.Extensions.ML.Helpers
{
    public sealed class EmbeddedResourceHelper
    {
        public static List<TData> GetRecords<TData>(
            string fileName,
            CsvReadOptions configuration) where TData : class
        {
            var assembly = typeof(TData).GetTypeInfo().Assembly;

            using var resource = assembly.GetManifestResourceStream($"{assembly.GetName().Name}.{fileName}");
            if (resource == null)
            {
                throw new FileNotFoundException($"Embedded resource {fileName} was not found in assembly {assembly.GetName().Name}.");
            }

            using var reader = new StreamReader(resource);
            return CsvRecordMapper.Read<TData>(reader, configuration);
        }

        public static List<TData> GetRecords<TData>(
            string fileName,
            string delimiter = ",",
            bool hasHeaderRecord = true) where TData : class
        {
            var configReader = FileHelper.GetConfiguration(delimiter, hasHeaderRecord);
            return GetRecords<TData>(fileName, configuration: configReader);
        }
    }
}
