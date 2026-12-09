using System;
using System.Text.Json.Serialization;

namespace ACLPlugins.Abstractions.Extensions
{
    /// <summary>
    /// 用于前端下拉框或数据绑定的标准枚举选项结构
    /// </summary>
    public class EnumOption
    {
        /// <summary>
        /// 枚举字段名 (如 "Paid" 或 "Enable")，常用作 Key
        /// </summary>
        [JsonPropertyName("key")]
        public string Key { get; set; } = string.Empty;

        /// <summary>
        /// 枚举的数值。对传统数值枚举通常为 int；支持向下兼容的数值读写
        /// </summary>
        [JsonIgnore]
        public int Value
        {
            get
            {
                if (RawValue is int i) return i;
                if (RawValue != null && int.TryParse(RawValue.ToString(), out var parsed)) return parsed;
                return 0;
            }
            set => RawValue = value;
        }

        /// <summary>
        /// 实际值 (支持数值 int 或字符串 string)，对外序列化为 "value" 供前端下拉组件直接绑定
        /// </summary>
        [JsonPropertyName("value")]
        public object RawValue { get; set; } = 0;

        /// <summary>
        /// 中文标签/描述 (如 "已支付" 或 "业务开关")
        /// </summary>
        [JsonPropertyName("label")]
        public string Label { get; set; } = string.Empty;
    }
}
