using System;
using System.Collections.Generic;
using System.Linq;

namespace ACLPlugins.Runtime.Services.Shell
{
    public enum PluginChangeKind
    {
        Added,
        Updated,
        Removed,
        Unchanged,
        Failed,
        /// <summary>管理员停用了它（这一代不再加载）。</summary>
        Disabled,
        /// <summary>从停用恢复为加载。</summary>
        Enabled
    }

    /// <summary>一次插件重载中单个插件的前后对比。</summary>
    public sealed class PluginChange
    {
        public string PluginId { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public PluginChangeKind Kind { get; init; }

        /// <summary>DLL 文件版本（没有文件版本时退回 Manifest.Version）。</summary>
        public string? OldVersion { get; init; }
        public string? NewVersion { get; init; }
        public string? OldHash { get; init; }
        public string? NewHash { get; init; }
        public string? Error { get; init; }

        public string ShortOldHash => Shorten(OldHash);
        public string ShortNewHash => Shorten(NewHash);

        /// <summary>版本号没动但文件换了（忘了改版本号就直接覆盖 DLL 的情况）。</summary>
        public bool SameVersionDifferentFile =>
            Kind == PluginChangeKind.Updated
            && string.Equals(OldVersion, NewVersion, StringComparison.OrdinalIgnoreCase);

        private static string Shorten(string? hash)
            => string.IsNullOrEmpty(hash) ? "-" : hash.Length > 8 ? hash[..8] : hash;
    }

    /// <summary>
    /// 一代 Shell 的生命周期记录：什么时候为什么构建、相对上一代改了哪些插件、什么时候退役。
    /// 构建失败也留一条（<see cref="Error"/> 非空、<see cref="ActivatedAt"/> 为空）。
    /// </summary>
    public sealed class ShellSwitchRecord
    {
        public int Generation { get; init; }
        public int? PreviousGeneration { get; init; }
        public string Trigger { get; init; } = string.Empty;
        public DateTime StartedAt { get; init; }
        public DateTime? ActivatedAt { get; set; }
        public string? Error { get; set; }
        public IReadOnlyList<PluginChange> Changes { get; set; } = Array.Empty<PluginChange>();

        public DateTime? RetireStartedAt { get; set; }
        public int? InflightAtRetire { get; set; }
        public DateTime? RetiredAt { get; set; }
        public bool RetireTimedOut { get; set; }

        public bool IsActive => ActivatedAt != null && RetireStartedAt == null && Error == null;
        public bool IsRetiring => RetireStartedAt != null && RetiredAt == null;
        public TimeSpan? BuildDuration => ActivatedAt - StartedAt;

        public int AddedCount => Changes.Count(c => c.Kind == PluginChangeKind.Added);
        public int UpdatedCount => Changes.Count(c => c.Kind == PluginChangeKind.Updated);
        public int RemovedCount => Changes.Count(c => c.Kind == PluginChangeKind.Removed);
        public int FailedCount => Changes.Count(c => c.Kind == PluginChangeKind.Failed);
    }

    /// <summary>供插件管理页读取插件重载历史。</summary>
    public interface IShellSwitchLog
    {
        /// <summary>最新在前。</summary>
        IReadOnlyList<ShellSwitchRecord> Records { get; }
    }

    public static class PluginChangeDiff
    {
        /// <summary>
        /// 按 PluginId 对比两代插件集。Hash 不同算 Updated；新代加载失败的插件单列 Failed，
        /// 让人一眼看出「换是换了，但没换成功」。
        /// </summary>
        public static IReadOnlyList<PluginChange> Compute(
            IReadOnlyList<PluginInfo>? previous,
            IReadOnlyList<PluginInfo> current)
        {
            var old = (previous ?? Array.Empty<PluginInfo>())
                .GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var result = new List<PluginChange>();
            foreach (var plugin in current)
            {
                old.TryGetValue(plugin.Id, out var before);
                var kind = Classify(before, plugin);

                result.Add(new PluginChange
                {
                    PluginId = plugin.Id,
                    Name = plugin.Manifest.Name,
                    Kind = kind,
                    OldVersion = before?.DisplayVersion,
                    NewVersion = plugin.DisplayVersion,
                    OldHash = before?.FileHash,
                    NewHash = plugin.FileHash,
                    Error = plugin.ErrorMessage
                });
                if (before != null) old.Remove(plugin.Id);
            }

            foreach (var gone in old.Values)
            {
                result.Add(new PluginChange
                {
                    PluginId = gone.Id,
                    Name = gone.Manifest.Name,
                    Kind = PluginChangeKind.Removed,
                    OldVersion = gone.DisplayVersion,
                    OldHash = gone.FileHash
                });
            }

            return result
                .OrderBy(c => c.Kind switch
                {
                    PluginChangeKind.Failed => 0,
                    PluginChangeKind.Updated => 1,
                    PluginChangeKind.Added => 2,
                    PluginChangeKind.Enabled => 3,
                    PluginChangeKind.Disabled => 4,
                    PluginChangeKind.Removed => 5,
                    _ => 6
                })
                .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static PluginChangeKind Classify(PluginInfo? before, PluginInfo now)
        {
            var wasDisabled = before?.State == PluginState.Disabled;

            if (now.State == PluginState.Disabled)
            {
                // 上一代也是停用：没变；上一代在跑或者第一次见到：这次停用了
                return wasDisabled ? PluginChangeKind.Unchanged : PluginChangeKind.Disabled;
            }

            if (now.State != PluginState.Active) return PluginChangeKind.Failed;
            if (before == null) return PluginChangeKind.Added;
            if (wasDisabled) return PluginChangeKind.Enabled;

            return string.Equals(before.FileHash, now.FileHash, StringComparison.OrdinalIgnoreCase)
                ? PluginChangeKind.Unchanged
                : PluginChangeKind.Updated;
        }
    }
}
