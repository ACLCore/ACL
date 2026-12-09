using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace ACLPlugins.Core.Foundation.FileStorage
{
    public sealed class FileStorageSnapshot
    {
        public string Provider { get; init; } = "Local";
        public long MaxBytes { get; init; } = FileStorageOptions.DefaultMaxBytes;
        public IReadOnlyDictionary<string, string?> Values { get; init; }
            = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
    }

    public static class FileStorageValues
    {
        public static string? Get(IReadOnlyDictionary<string, string?> values, string key)
            => FileStorageValueMap.Get(values, key);

        public static FileStorageSnapshot Parse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in doc.RootElement.EnumerateObject())
                    values[prop.Name] = Scalar(prop.Value);
            }
            return FromValues(values);
        }

        public static FileStorageSnapshot FromConfiguration(IConfiguration configuration)
        {
            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var child in configuration.GetSection(FileStorageOptions.SectionName).GetChildren())
                values[child.Key] = child.Value;
            return FromValues(values);
        }

        public static Dictionary<string, string?> FromOptions(FileStorageOptions options)
        {
            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in typeof(FileStorageOptions).GetProperties())
            {
                if (!prop.CanRead || prop.GetIndexParameters().Length > 0)
                    continue;
                values[prop.Name] = Format(prop.GetValue(options));
            }
            return values;
        }

        public static FileStorageOptions ToOptions(IReadOnlyDictionary<string, string?> values)
        {
            var options = new FileStorageOptions();
            foreach (var prop in typeof(FileStorageOptions).GetProperties())
            {
                if (!prop.CanWrite || prop.GetIndexParameters().Length > 0)
                    continue;
                var raw = Get(values, prop.Name);
                if (raw == null)
                    continue;
                if (prop.PropertyType == typeof(string))
                    prop.SetValue(options, raw);
                else if (prop.PropertyType == typeof(bool))
                    prop.SetValue(options, IsTrue(raw));
                else if (prop.PropertyType == typeof(long) && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                    prop.SetValue(options, n);
                else if (prop.PropertyType == typeof(int) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i))
                    prop.SetValue(options, i);
            }
            return options;
        }

        public static FileStorageSnapshot FromValues(Dictionary<string, string?> values)
        {
            var copy = new Dictionary<string, string?>(values, StringComparer.OrdinalIgnoreCase);
            var provider = Get(copy, "Provider");
            if (string.IsNullOrWhiteSpace(provider))
            {
                provider = "Local";
                copy["Provider"] = provider;
            }

            var max = FileStorageOptions.DefaultMaxBytes;
            var maxMbRaw = Get(copy, "MaxSizeMB");
            if (double.TryParse(maxMbRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedMb) && parsedMb > 0)
            {
                max = (long)Math.Round(parsedMb * 1024d * 1024d);
            }
            else
            {
                var maxRaw = Get(copy, "MaxBytes");
                if (long.TryParse(maxRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
                    max = parsed;
            }

            return new FileStorageSnapshot
            {
                Provider = provider,
                MaxBytes = max,
                Values = copy
            };
        }

        public static bool IsTrue(string? raw)
            => FileStorageValueMap.IsTrue(raw);

        private static string? Format(object? value)
            => value switch
            {
                null => null,
                bool b => b ? "true" : "false",
                IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString()
            };

        private static string? Scalar(JsonElement element)
            => element.ValueKind switch
            {
                JsonValueKind.String => element.GetString(),
                JsonValueKind.Number => element.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                _ => element.GetRawText()
            };
    }
}
