using System;
using System.Collections.Concurrent;
using System.ComponentModel.DataAnnotations;
using System.Reflection;
using ACLPlugins.Abstractions.Localization;

namespace ACLPlugins.Abstractions.Extensions
{
    /// <summary>
    /// 枚举扩展工具类
    /// </summary>
    public static class EnumExtensions
    {
        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<Enum, string> DisplayNameCache = new();

        /// <summary>
        /// 获取枚举原始显示名（不走多语言翻译）：读取 <see cref="DisplayAttribute"/>，没有则返回枚举名称。
        /// </summary>
        public static string GetDisplayNameRaw(this Enum value)
        {
            if (value == null) return string.Empty;

            return DisplayNameCache.GetOrAdd(value, enumVal =>
            {
                Type type = enumVal.GetType();
                string? name = Enum.GetName(type, enumVal);
                if (string.IsNullOrEmpty(name)) return enumVal.ToString();

                FieldInfo? field = type.GetField(name);
                if (field != null
                    && Attribute.GetCustomAttribute(field, typeof(DisplayAttribute)) is DisplayAttribute displayAttr)
                {
                    var displayName = displayAttr.GetName();
                    if (!string.IsNullOrEmpty(displayName)) return displayName;
                }

                return name;
            });
        }

        /// <summary>
        /// 获取枚举显示名（按当前 UICulture 读时翻译）：读取 <see cref="DisplayAttribute"/>，没有则返回枚举名称。
        /// </summary>
        public static string GetDisplayName(this Enum value)
        {
            if (value == null) return string.Empty;
            var raw = GetDisplayNameRaw(value);
            return UiText.T(value.GetType().Assembly, raw);
        }
    }
}
