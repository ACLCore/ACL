using System.Text.Json;

namespace ACLPlugins.Abstractions
{
    /// <summary>
    /// 插件 config.json 中的启动开关。
    /// InitTables / SyncCatalog 缺省 false；AutoRegisterMenus 缺省 true。
    /// </summary>
    public class PluginStartupOptions
    {
        /// <summary>是否 CodeFirst 建表 / 补表。</summary>
        public bool InitTables { get; set; }

        /// <summary>是否把本插件的模块/视图/按钮同步到 SysModule 目录。</summary>
        public bool SyncCatalog { get; set; }

        /// <summary>
        /// 是否将本插件 <c>IMenuRegistrar</c> 声明的默认侧栏菜单合并进 SYS_MENU。
        /// 缺省 true。最终与 Host <c>Menu:AutoRegisterMenus</c>、条目 <c>AutoRegisterMenus</c> 取 AND。
        /// </summary>
        public bool AutoRegisterMenus { get; set; } = true;

        public static PluginStartupOptions Load(string pluginDirectory)
        {
            var options = new PluginStartupOptions();
            if (string.IsNullOrWhiteSpace(pluginDirectory)) return options;

            var path = Path.Combine(pluginDirectory, "config.json");
            if (!File.Exists(path)) return options;

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return options;

                if (TryGetObject(root, "startup", out var startup))
                {
                    options.InitTables = ReadBool(startup, "initTables");
                    options.SyncCatalog = ReadBool(startup, "syncCatalog");
                    if (HasProperty(startup, "autoRegisterMenus"))
                        options.AutoRegisterMenus = ReadBool(startup, "autoRegisterMenus");
                }

                if (TryGetObject(root, "menu", out var menu))
                {
                    if (HasProperty(menu, "autoRegisterMenus"))
                        options.AutoRegisterMenus = ReadBool(menu, "autoRegisterMenus");
                }

                // 允许写在根上：{ "initTables": true }
                if (!options.InitTables) options.InitTables = ReadBool(root, "initTables");
                if (!options.SyncCatalog) options.SyncCatalog = ReadBool(root, "syncCatalog");
                if (HasProperty(root, "autoRegisterMenus"))
                    options.AutoRegisterMenus = ReadBool(root, "autoRegisterMenus");
            }
            catch
            {
                // 配置损坏时按安全默认处理，避免拖垮启动
            }

            return options;
        }

        private static bool TryGetObject(JsonElement root, string name, out JsonElement obj)
        {
            obj = default;
            foreach (var prop in root.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase)
                    && prop.Value.ValueKind == JsonValueKind.Object)
                {
                    obj = prop.Value;
                    return true;
                }
            }
            return false;
        }

        private static bool HasProperty(JsonElement obj, string name)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool ReadBool(JsonElement obj, string name)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (!string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                return prop.Value.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.String => bool.TryParse(prop.Value.GetString(), out var b) && b,
                    _ => false
                };
            }
            return false;
        }
    }
}
