using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;

using CsvHelper;
using CsvHelper.Configuration;

namespace Bet.Extensions.ML.Helpers
{
    /// <summary>
    /// Reflection based CSV reading/writing over CsvHelper 34 (which maps only source-generated record types).
    /// </summary>
    internal static class CsvRecordMapper
    {
        public static List<TData> Read<TData>(TextReader reader, CsvConfiguration configuration)
        {
            var options = new CsvReaderOptions
            {
                HasHeader = configuration.HasHeaderRecord,
                Separator = configuration.Delimiter.Length == 1 ? configuration.Delimiter[0] : ',',
                FormatProvider = configuration.CultureInfo,
            };

            var properties = typeof(TData).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanWrite && p.GetIndexParameters().Length == 0)
                .ToArray();

            using var csv = CsvReader.Create(reader, options);
            var result = new List<TData>();
            var map = default(PropertyInfo?[]);

            while (csv.Read())
            {
                if (map == null)
                {
                    map = new PropertyInfo?[csv.FieldCount];
                    for (var i = 0; i < map.Length; i++)
                    {
                        if (configuration.HasHeaderRecord)
                        {
                            var name = i < csv.Headers.Count ? csv.Headers[i] : string.Empty;
                            map[i] = properties.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                        }
                        else
                        {
                            map[i] = i < properties.Length ? properties[i] : null;
                        }
                    }
                }

                var item = Activator.CreateInstance<TData>();
                for (var i = 0; i < map.Length && i < csv.FieldCount; i++)
                {
                    var property = map[i];
                    if (property == null)
                    {
                        continue;
                    }

                    var text = csv.GetString(i);
                    var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                    object? value = type == typeof(string)
                        ? text
                        : string.IsNullOrEmpty(text) ? null : TypeDescriptor.GetConverter(type).ConvertFromString(null, configuration.CultureInfo, text);
                    property.SetValue(item, value);
                }

                result.Add(item);
            }

            return result;
        }

        public static void Write<T>(TextWriter writer, IEnumerable<T> records, CsvConfiguration configuration)
        {
            var options = new CsvWriterOptions
            {
                Separator = configuration.Delimiter.Length == 1 ? configuration.Delimiter[0] : ',',
            };

            var properties = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
                .ToArray();

            using var csv = CsvWriter.Create(writer, options, leaveOpen: true);
            if (configuration.HasHeaderRecord)
            {
                csv.WriteRecord(properties.Select(p => p.Name).ToArray());
            }

            foreach (var record in records)
            {
                csv.WriteRecord(properties
                    .Select(p => Convert.ToString(p.GetValue(record), configuration.CultureInfo) ?? string.Empty)
                    .ToArray());
            }
        }
    }
}
