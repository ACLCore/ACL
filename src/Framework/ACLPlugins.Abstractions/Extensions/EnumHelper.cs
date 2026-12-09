using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using ACLPlugins.Abstractions.Localization;

namespace ACLPlugins.Abstractions.Extensions
{
    /// <summary>
    /// 枚举操作工具类
    /// </summary>
    public static class EnumHelper
    {
        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<Type, List<EnumOption>> OptionsCache = new();

        /// <summary>
        /// 获取泛型枚举对应的完整选项列表 (Key, Value, Label)
        /// </summary>
        public static List<EnumOption> GetOptions<T>() where T : Enum
        {
            return GetOptions(typeof(T));
        }

        /// <summary>
        /// 根据 Type 获取枚举对应的完整选项列表（原始未翻译 Label，每次返回独立实例副本）
        /// </summary>
        public static List<EnumOption> GetOptionsRaw(Type enumType)
        {
            if (enumType == null) throw new ArgumentNullException(nameof(enumType));

            Type underlyingType = Nullable.GetUnderlyingType(enumType) ?? enumType;
            if (!underlyingType.IsEnum)
            {
                throw new ArgumentException($"类型 {enumType.FullName} 不是有效的 Enum 类型。");
            }

            var cached = OptionsCache.GetOrAdd(underlyingType, type =>
            {
                var list = new List<EnumOption>();
                foreach (Enum value in Enum.GetValues(type))
                {
                    list.Add(new EnumOption
                    {
                        Key = value.ToString(),
                        Value = Convert.ToInt32(value),
                        Label = value.GetDisplayNameRaw()
                    });
                }
                return list;
            });

            var result = new List<EnumOption>(cached.Count);
            foreach (var o in cached)
            {
                result.Add(new EnumOption
                {
                    Key = o.Key,
                    RawValue = o.RawValue,
                    Label = o.Label
                });
            }
            return result;
        }

        /// <summary>
        /// 根据 Type 获取枚举对应的完整选项列表（按当前 UICulture 读时翻译 Label，每次返回独立实例副本）
        /// </summary>
        public static List<EnumOption> GetOptions(Type enumType)
        {
            if (enumType == null) throw new ArgumentNullException(nameof(enumType));

            Type underlyingType = Nullable.GetUnderlyingType(enumType) ?? enumType;
            var owner = underlyingType.Assembly;
            var raw = GetOptionsRaw(underlyingType);
            foreach (var o in raw)
            {
                if (!string.IsNullOrEmpty(o.Label))
                {
                    o.Label = UiText.T(owner, o.Label);
                }
            }
            return raw;
        }

        /// <summary>
        /// 将枚举转为 Dictionary<int, string> (Value -> Label)
        /// </summary>
        public static Dictionary<int, string> ToValueLabelDictionary<T>() where T : Enum
        {
            return GetOptions<T>().ToDictionary(x => x.Value, x => x.Label);
        }

        /// <summary>
        /// 将枚举转为 Dictionary<string, int> (Key/Name -> Value)
        /// </summary>
        public static Dictionary<string, int> ToKeyValueDictionary<T>() where T : Enum
        {
            return GetOptions<T>().ToDictionary(x => x.Key, x => x.Value);
        }
    }
}
