namespace ACLPlugins.Abstractions.FileStorage
{
    /// <summary>
    /// 统一规范化虚拟存储键，防止路径穿越和跨系统分隔符不一致。
    /// </summary>
    public static class StorageKeyPath
    {
        public static string Normalize(string? key)
        {
            if (!TryNormalize(key, out var normalized))
                throw new ACLPlugins.Abstractions.Routing.InvalidRequestException("存储键格式无效。");
            return normalized;
        }

        public static string NormalizePrefix(string? prefix)
        {
            if (string.IsNullOrWhiteSpace(prefix))
                return string.Empty;
            var trimmed = prefix.Trim().Replace('\\', '/').Trim('/');
            return string.IsNullOrEmpty(trimmed) ? string.Empty : Normalize(trimmed);
        }

        public static bool TryNormalize(string? key, out string normalized)
        {
            normalized = string.Empty;
            if (string.IsNullOrWhiteSpace(key))
                return false;

            var raw = key.Trim().Replace('\\', '/');
            if (raw.StartsWith('/') || raw.Contains(':'))
                return false;

            foreach (var ch in raw)
            {
                if (ch < 32)
                    return false;
            }

            var rawSegments = raw.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (rawSegments.Length == 0)
                return false;

            var segments = new List<string>(rawSegments.Length);
            foreach (var seg in rawSegments)
            {
                if (seg is "." or "..")
                    return false;
                segments.Add(seg);
            }

            normalized = string.Join('/', segments);
            return true;
        }

        public static string Combine(string? prefix, string key)
        {
            var normalizedKey = Normalize(key);
            var normalizedPrefix = NormalizePrefix(prefix);
            return string.IsNullOrEmpty(normalizedPrefix)
                ? normalizedKey
                : $"{normalizedPrefix}/{normalizedKey}";
        }
    }
}
