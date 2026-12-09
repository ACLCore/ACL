using System.Globalization;

namespace ACLPlugins.Abstractions.FileStorage
{
    /// <summary>
    /// 存储插件共用的键值字典读取辅助方法，避免各插件重复实现大小写无关查找与布尔解析。
    /// </summary>
    public static class FileStorageValueMap
    {
        public static string? Get(IReadOnlyDictionary<string, string?> values, string key)
        {
            if (values.TryGetValue(key, out var direct))
                return direct;
            foreach (var pair in values)
            {
                if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
                    return pair.Value;
            }
            return null;
        }

        public static bool IsTrue(string? raw)
            => raw is "true" or "True" or "1" or "是";

        public static int GetInt(IReadOnlyDictionary<string, string?> values, string key, int defaultValue, int min = int.MinValue, int max = int.MaxValue)
        {
            var raw = Get(values, key);
            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                && parsed >= min && parsed <= max)
                return parsed;
            return defaultValue;
        }
    }
}
