using System;

namespace ACLPlugins.Core.Content.Ui
{
    /// <summary>
    /// 内容项表列 Code / Name 只对应模型自有部件上的同名字段。
    /// 自有部件的挂接名与内容类型名相同。其他部件上的 Code / Name 是普通字段。
    /// </summary>
    public static class ContentBuiltinFields
    {
        public static bool IsCode(string? contentType, string? propertyName)
            => Is(contentType, propertyName, "Code");

        public static bool IsName(string? contentType, string? propertyName)
            => Is(contentType, propertyName, "Name");

        public static bool Is(string? contentType, string? propertyName, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(contentType) || string.IsNullOrWhiteSpace(propertyName) || string.IsNullOrWhiteSpace(fieldName))
                return false;

            var dot = propertyName.IndexOf('.');
            if (dot <= 0 || dot != propertyName.LastIndexOf('.')) return false;

            var part = propertyName[..dot];
            var field = propertyName[(dot + 1)..];
            return string.Equals(part, contentType, StringComparison.OrdinalIgnoreCase)
                && string.Equals(field, fieldName, StringComparison.OrdinalIgnoreCase);
        }
    }
}
