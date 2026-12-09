using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace ACLPlugins.Core.Foundation.FileStorage
{
    /// <summary>
    /// 文件存储敏感字段（Editor = "password"）加密、解密与前端回显脱敏。
    /// </summary>
    public sealed class FileStorageSecretProtector
    {
        public const string Prefix = "enc:";
        public const string MaskPlaceholder = "******";
        private const string Purpose = "ACL.FileStorage.Secrets.v1";

        private readonly IDataProtector? _protector;

        public FileStorageSecretProtector(IDataProtectionProvider? provider = null)
        {
            _protector = provider?.CreateProtector(Purpose);
        }

        public string? Protect(string? plain)
        {
            if (string.IsNullOrEmpty(plain) || plain.StartsWith(Prefix, StringComparison.Ordinal))
                return plain;
            if (_protector == null)
                return plain;
            return Prefix + _protector.Protect(plain);
        }

        public string? Unprotect(string? stored)
        {
            if (string.IsNullOrEmpty(stored) || !stored.StartsWith(Prefix, StringComparison.Ordinal))
                return stored;
            if (_protector == null)
                return stored;
            return _protector.Unprotect(stored[Prefix.Length..]);
        }

        public Dictionary<string, string?> ProtectValues(
            IReadOnlyDictionary<string, string?> incoming,
            IEnumerable<IFileStorageProvider> providers,
            IReadOnlyDictionary<string, string?>? previousValues)
        {
            var secretKeys = CollectSecretKeys(providers);
            // 先保留旧配置中其他存储提供方的参数，避免切换默认 Provider 时丢失历史档案配置
            var result = previousValues != null
                ? new Dictionary<string, string?>(previousValues, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

            foreach (var pair in incoming)
            {
                if (!secretKeys.Contains(pair.Key))
                {
                    result[pair.Key] = pair.Value;
                    continue;
                }

                if (string.Equals(pair.Value, MaskPlaceholder, StringComparison.Ordinal))
                {
                    result[pair.Key] = previousValues != null ? FileStorageValues.Get(previousValues, pair.Key) : null;
                    continue;
                }

                result[pair.Key] = Protect(pair.Value);
            }
            return result;
        }

        public Dictionary<string, string?> UnprotectValues(
            IReadOnlyDictionary<string, string?> stored,
            IEnumerable<IFileStorageProvider> providers)
        {
            var secretKeys = CollectSecretKeys(providers);
            var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in stored)
            {
                result[pair.Key] = secretKeys.Contains(pair.Key) ? Unprotect(pair.Value) : pair.Value;
            }
            return result;
        }

        public Dictionary<string, string?> MaskValues(
            IReadOnlyDictionary<string, string?> stored,
            IEnumerable<IFileStorageProvider> providers)
        {
            var secretKeys = CollectSecretKeys(providers);
            var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in stored)
            {
                result[pair.Key] = secretKeys.Contains(pair.Key) && !string.IsNullOrEmpty(pair.Value)
                    ? MaskPlaceholder
                    : pair.Value;
            }
            return result;
        }

        public string ProtectJson(string json, IEnumerable<IFileStorageProvider> providers, string? previousJson)
        {
            if (string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith('{'))
                return json;
            var incoming = FileStorageValues.Parse(json).Values;
            var previous = !string.IsNullOrWhiteSpace(previousJson) && previousJson.TrimStart().StartsWith('{')
                ? FileStorageValues.Parse(previousJson).Values
                : null;
            var protectedMap = ProtectValues(incoming, providers, previous);
            return JsonSerializer.Serialize(protectedMap);
        }

        public string MaskJson(string? json, IEnumerable<IFileStorageProvider> providers)
        {
            if (string.IsNullOrWhiteSpace(json) || !json.TrimStart().StartsWith('{'))
                return json ?? string.Empty;
            var stored = FileStorageValues.Parse(json).Values;
            var masked = MaskValues(stored, providers);
            return JsonSerializer.Serialize(masked);
        }

        private static HashSet<string> CollectSecretKeys(IEnumerable<IFileStorageProvider> providers)
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var provider in providers)
            {
                foreach (var field in provider.Fields)
                {
                    if (string.Equals(field.Editor, "password", StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrWhiteSpace(field.Key))
                    {
                        keys.Add(field.Key);
                    }
                }
            }
            return keys;
        }
    }
}
