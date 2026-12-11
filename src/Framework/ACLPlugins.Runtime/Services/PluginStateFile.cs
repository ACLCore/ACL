using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ACLPlugins.Runtime.Services
{
    /// <summary>
    /// 插件启停状态，落在 plugins 根目录的 <c>.state.json</c>：<c>{ "disabled": ["QMS"] }</c>。
    /// 按插件目录名记，不写进插件自己的 config.json——那个文件随插件包一起覆盖，
    /// 上传新版本或回滚时会把开关冲掉。放在根目录，插件包怎么换它都在。
    /// </summary>
    public static class PluginStateFile
    {
        public const string FileName = ".state.json";

        private static readonly object Gate = new();
        private static long _changeVersion;

        internal static long ChangeVersion => System.Threading.Volatile.Read(ref _changeVersion);

        public static IReadOnlySet<string> LoadDisabled(string pluginsDirectory)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var path = PathOf(pluginsDirectory);
            if (path == null || !File.Exists(path)) return result;

            try
            {
                var root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
                if (root?["disabled"] is JsonArray disabled)
                {
                    foreach (var item in disabled)
                    {
                        var name = item?.GetValue<string>();
                        if (!string.IsNullOrWhiteSpace(name)) result.Add(name.Trim());
                    }
                }
            }
            catch
            {
                // 文件损坏按「全部启用」处理，不拖垮启动
            }

            return result;
        }

        public static bool IsDisabled(string pluginsDirectory, string pluginFolderName)
            => LoadDisabled(pluginsDirectory).Contains(pluginFolderName);

        public static void SetDisabled(string pluginsDirectory, string pluginFolderName, bool disabled)
        {
            if (string.IsNullOrWhiteSpace(pluginFolderName)) throw new ArgumentException("插件目录名不能为空", nameof(pluginFolderName));
            var path = PathOf(pluginsDirectory) ?? throw new ArgumentException("plugins 目录不能为空", nameof(pluginsDirectory));

            lock (Gate)
            {
                var current = LoadDisabled(pluginsDirectory).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var changed = disabled ? current.Add(pluginFolderName.Trim()) : current.Remove(pluginFolderName.Trim());
                if (!changed && File.Exists(path)) return;

                Directory.CreateDirectory(pluginsDirectory);
                var root = new JsonObject
                {
                    ["disabled"] = new JsonArray(current.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Select(n => (JsonNode)n).ToArray())
                };
                File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                System.Threading.Interlocked.Increment(ref _changeVersion);
            }
        }

        private static string? PathOf(string pluginsDirectory)
            => string.IsNullOrWhiteSpace(pluginsDirectory) ? null : Path.Combine(pluginsDirectory, FileName);
    }
}
