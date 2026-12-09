using ACLPlugins.Abstractions.Attachments;
using ACLPlugins.Abstractions.Localization;

namespace ACLPlugins.Core.Foundation.Attachments
{
    /// <summary>
    /// 附件上传策略合并与校验：全站硬黑名单 → 全站配置 → 业务模块策略（只能收紧，不能放宽）。
    /// </summary>
    public static class AttachmentUploadRules
    {
        private static readonly HashSet<string> HardBlockedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".dll", ".bat", ".cmd", ".ps1", ".sh", ".msi", ".vbs", ".com", ".scr",
            ".js", ".mjs", ".cjs", ".html", ".htm", ".xhtml", ".svg", ".aspx", ".ashx", ".php", ".jsp"
        };

        public static string? Validate(
            string qualifiedOwnerType,
            string fileName,
            long sizeBytes,
            int existingCount,
            long globalMaxBytes,
            string? globalAllowedExtensions,
            IEnumerable<IAttachmentPolicyProvider>? providers)
        {
            var asm = typeof(AttachmentUploadRules).Assembly;
            var ext = NormalizeExt(Path.GetExtension(fileName ?? string.Empty));
            if (!string.IsNullOrEmpty(ext) && HardBlockedExtensions.Contains(ext))
                return UiText.T(asm, "禁止上传此类型文件：{0}", ext);

            var policy = ResolvePolicy(qualifiedOwnerType, providers);

            var effectiveMaxBytes = globalMaxBytes > 0 ? globalMaxBytes : 50 * 1024 * 1024;
            if (policy?.MaxBytes is > 0 && policy.MaxBytes.Value < effectiveMaxBytes)
                effectiveMaxBytes = policy.MaxBytes.Value;

            if (sizeBytes > effectiveMaxBytes)
            {
                var limitMb = Math.Round(effectiveMaxBytes / (1024d * 1024d), 2);
                return UiText.T(asm, "文件超出大小限制（上限 {0} MB）", limitMb);
            }

            if (policy?.MaxCount is > 0 && existingCount >= policy.MaxCount.Value)
                return UiText.T(asm, "附件数量已达上限（最多 {0} 个）", policy.MaxCount.Value);

            var globalSet = ParseExtensions(globalAllowedExtensions);
            var moduleSet = policy?.AllowedExtensions != null
                ? ParseExtensions(policy.AllowedExtensions)
                : null;

            HashSet<string>? effectiveAllowed = null;
            if (globalSet != null && moduleSet != null)
            {
                effectiveAllowed = new HashSet<string>(globalSet, StringComparer.OrdinalIgnoreCase);
                effectiveAllowed.IntersectWith(moduleSet);
            }
            else if (globalSet != null)
            {
                effectiveAllowed = globalSet;
            }
            else if (moduleSet != null)
            {
                effectiveAllowed = moduleSet;
            }

            if (effectiveAllowed != null)
            {
                effectiveAllowed.ExceptWith(HardBlockedExtensions);
                if (string.IsNullOrEmpty(ext) || !effectiveAllowed.Contains(ext))
                {
                    var allowedText = effectiveAllowed.Count == 0
                        ? UiText.T(asm, "无")
                        : string.Join(", ", effectiveAllowed.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
                    return UiText.T(asm, "不支持的文件类型：{0}（允许：{1}）", ext, allowedText);
                }
            }

            return null;
        }

        private static AttachmentUploadPolicy? ResolvePolicy(
            string qualifiedOwnerType,
            IEnumerable<IAttachmentPolicyProvider>? providers)
        {
            if (providers == null)
                return null;

            var list = providers.ToList();
            if (list.Count == 0)
                return null;

            // 1) 精确匹配 "模块:实体"
            var exact = list.FirstOrDefault(p =>
                string.Equals(p.OwnerPattern?.Trim(), qualifiedOwnerType, StringComparison.OrdinalIgnoreCase));
            if (exact != null)
                return exact.GetPolicy();

            // 2) 模块通配 "模块:*"
            var module = AttachmentOwner.ModuleOf(qualifiedOwnerType);
            if (!string.IsNullOrEmpty(module))
            {
                var wildcard = $"{module}:*";
                var match = list.FirstOrDefault(p =>
                    string.Equals(p.OwnerPattern?.Trim(), wildcard, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                    return match.GetPolicy();
            }

            return null;
        }

        private static HashSet<string>? ParseExtensions(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return null;
            var items = raw.Split([',', ';', ' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            return ParseExtensions(items);
        }

        private static HashSet<string>? ParseExtensions(IEnumerable<string> items)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                var ext = NormalizeExt(item);
                if (!string.IsNullOrEmpty(ext))
                    set.Add(ext);
            }
            return set.Count == 0 ? null : set;
        }

        private static string NormalizeExt(string? raw)
        {
            var s = (raw ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(s))
                return string.Empty;
            if (!s.StartsWith('.'))
                s = "." + s;
            return s.ToLowerInvariant();
        }
    }
}
