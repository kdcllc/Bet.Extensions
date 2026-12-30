using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

using CsvHelper;

namespace Bet.Extensions.ML.Helpers
{
    /// <summary>
    /// Reflection based CSV reading/writing over CsvHelper 34 (which maps only source-generated record types).
    /// Single character delimiters use CsvHelper; multi-character delimiters use a built-in RFC 4180 style parser/writer.
    /// </summary>
    internal static class CsvRecordMapper
    {
        public static List<TData> Read<TData>(TextReader reader, CsvReadOptions configuration)
        {
            if (reader == null)
            {
                throw new ArgumentNullException(nameof(reader));
            }

            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            var properties = typeof(TData).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanWrite && p.GetIndexParameters().Length == 0)
                .OrderBy(p => HierarchyDepth(p.DeclaringType)).ThenBy(p => p.MetadataToken).ToArray();

            var result = new List<TData>();
            var map = default(PropertyInfo?[]);
#pragma warning disable SA1011 // StyleCop mis-parses nullable array types ('string[]?'); a space would trigger SA1018.
            string[]? headers = null;
#pragma warning restore SA1011

            foreach (var row in ReadRows(reader, configuration))
            {
                if (configuration.HasHeaderRecord && headers == null)
                {
                    headers = row;
                    continue;
                }

                if (map == null)
                {
                    map = new PropertyInfo?[row.Length];
                    for (var i = 0; i < map.Length; i++)
                    {
                        if (headers != null)
                        {
                            var name = i < headers.Length ? headers[i] : string.Empty;
                            map[i] = properties.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                        }
                        else
                        {
                            map[i] = i < properties.Length ? properties[i] : null;
                        }
                    }
                }

                var item = Activator.CreateInstance<TData>();
                for (var i = 0; i < map.Length && i < row.Length; i++)
                {
                    var property = map[i];
                    if (property == null)
                    {
                        continue;
                    }

                    var text = row[i];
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

        public static void Write<T>(TextWriter writer, IEnumerable<T> records, CsvReadOptions configuration)
        {
            if (writer == null)
            {
                throw new ArgumentNullException(nameof(writer));
            }

            if (records == null)
            {
                throw new ArgumentNullException(nameof(records));
            }

            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            var properties = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
                .OrderBy(p => HierarchyDepth(p.DeclaringType)).ThenBy(p => p.MetadataToken).ToArray();

            var rows = new List<string[]>();
            if (configuration.HasHeaderRecord)
            {
                rows.Add(properties.Select(p => p.Name).ToArray());
            }

            foreach (var record in records)
            {
                rows.Add(properties
                    .Select(p => Convert.ToString(p.GetValue(record), configuration.CultureInfo) ?? string.Empty)
                    .ToArray());
            }

            if (configuration.Delimiter.Length == 1)
            {
                var options = new CsvWriterOptions { Separator = configuration.Delimiter[0] };
                using var csv = CsvWriter.Create(writer, options, leaveOpen: true);
                foreach (var row in rows)
                {
                    csv.WriteRecord(row);
                }

                return;
            }

            foreach (var row in rows)
            {
                writer.Write(string.Join(configuration.Delimiter, row.Select(f => Quote(f, configuration.Delimiter))));
                writer.Write("\r\n");
            }
        }

        /// <summary>
        /// Number of base types above <paramref name="type"/>; base-type properties sort first.
        /// MetadataToken is only comparable within one type, so it is applied per hierarchy level.
        /// </summary>
        private static int HierarchyDepth(Type? type)
        {
            var depth = 0;
            for (var t = type?.BaseType; t != null; t = t.BaseType)
            {
                depth++;
            }

            return depth;
        }

        private static IEnumerable<string[]> ReadRows(TextReader reader, CsvReadOptions configuration)
        {
            if (configuration.Delimiter.Length == 1)
            {
                var options = new CsvReaderOptions
                {
                    HasHeader = false,
                    Separator = configuration.Delimiter[0],
                    FormatProvider = configuration.CultureInfo,
                };

                using var csv = CsvReader.Create(reader, options);
                while (csv.Read())
                {
                    var row = new string[csv.FieldCount];
                    for (var i = 0; i < row.Length; i++)
                    {
                        row[i] = csv.GetString(i);
                    }

                    yield return row;
                }

                yield break;
            }

            foreach (var row in ParseMultiCharacter(reader.ReadToEnd(), configuration.Delimiter))
            {
                yield return row;
            }
        }

        private static string Quote(string field, string delimiter)
        {
            if (field.IndexOfAny(delimiter.ToCharArray()) >= 0 || field.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0)
            {
                return "\"" + field.Replace("\"", "\"\"") + "\"";
            }

            return field;
        }

        private static IEnumerable<string[]> ParseMultiCharacter(string text, string delimiter)
        {
            var fields = new List<string>();
            var sb = new StringBuilder();
            var inQuotes = false;
            var hasContent = false;

            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            sb.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        sb.Append(c);
                    }

                    continue;
                }

                if (c == '"' && sb.Length == 0)
                {
                    inQuotes = true;
                    hasContent = true;
                }
                else if (string.CompareOrdinal(text, i, delimiter, 0, delimiter.Length) == 0)
                {
                    fields.Add(sb.ToString());
                    sb.Clear();
                    hasContent = true;
                    i += delimiter.Length - 1;
                }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    if (hasContent || sb.Length > 0)
                    {
                        fields.Add(sb.ToString());
                        yield return fields.ToArray();
                    }

                    fields.Clear();
                    sb.Clear();
                    hasContent = false;
                }
                else
                {
                    sb.Append(c);
                    hasContent = true;
                }
            }

            if (hasContent || sb.Length > 0)
            {
                fields.Add(sb.ToString());
                yield return fields.ToArray();
            }
        }
    }
}
