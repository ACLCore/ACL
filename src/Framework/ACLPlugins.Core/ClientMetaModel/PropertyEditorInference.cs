using System;
using ACLPlugins.Abstractions.Extensions;

namespace ACLPlugins.UI.Definition.ClientMetaModel
{
    /// <summary>按 CLR 类型定编辑器、对齐和枚举选项。实体页和内容代码部件共用这一份。</summary>
    public static class PropertyEditorInference
    {
        public static void Apply(EntityPropertyMeta meta, Type propType)
        {
            ArgumentNullException.ThrowIfNull(meta);
            ArgumentNullException.ThrowIfNull(propType);

            var t = Nullable.GetUnderlyingType(propType) ?? propType;
            if (t.IsEnum)
            {
                meta.EditorType = "Dropdown";
                meta.EnumOptions = EnumHelper.GetOptions(t);
            }
            else if (IsNumeric(t))
            {
                meta.EditorType = "Number";
                if (string.IsNullOrEmpty(meta.Align)) meta.Align = "right";
            }
            else if (t == typeof(bool))
            {
                meta.EditorType = "Bool";
                if (string.IsNullOrEmpty(meta.Align)) meta.Align = "center";
            }
            else if (t == typeof(DateOnly))
            {
                meta.EditorType = "Date";
            }
            else if (t == typeof(TimeOnly))
            {
                meta.EditorType = "Time";
            }
            else if (t == typeof(DateTime) || t == typeof(DateTimeOffset))
            {
                meta.EditorType = "DateTime";
            }
        }

        public static bool IsNumeric(Type type)
        {
            var t = Nullable.GetUnderlyingType(type) ?? type;
            return t == typeof(int) || t == typeof(long) || t == typeof(decimal)
                || t == typeof(double) || t == typeof(float) || t == typeof(short)
                || t == typeof(byte) || t == typeof(sbyte) || t == typeof(uint)
                || t == typeof(ulong) || t == typeof(ushort);
        }
    }
}
