using System.ComponentModel.DataAnnotations;
using System.Globalization;
using ACLPlugins.Abstractions.Extensions;
using ACLPlugins.Abstractions.Localization;

namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 流程变量在数据库里统一存字符串，此枚举决定读取时如何解析。
/// Byte / Float 不单独开：一个给不了业务语义，一个精度不够。
/// </summary>
public enum WorkflowVariableDataType
{
    [Display(Name = "字符串")]
    String = 0,

    [Display(Name = "整数")]
    Integer = 1,

    [Display(Name = "长整数")]
    Long = 2,

    [Display(Name = "小数")]
    Decimal = 3,

    [Display(Name = "布尔")]
    Boolean = 4,

    [Display(Name = "日期时间")]
    DateTime = 5,

    [Display(Name = "双精度")]
    Double = 6
}

public static class WorkflowVariableDataTypes
{
    public static bool TryParse(WorkflowVariableDataType type, string? raw, out object? value, out string? error)
    {
        value = null;
        error = null;
        var text = raw?.Trim() ?? string.Empty;

        if (type == WorkflowVariableDataType.String)
        {
            value = text;
            return true;
        }

        if (text.Length == 0)
        {
            error = UiText.T(typeof(WorkflowVariableDataTypes).Assembly, "{0}的变量值不能为空", type.GetDisplayName());
            return false;
        }

        var culture = CultureInfo.InvariantCulture;
        switch (type)
        {
            case WorkflowVariableDataType.Integer
                when int.TryParse(text, NumberStyles.Integer, culture, out var i):
                value = i;
                return true;
            case WorkflowVariableDataType.Long
                when long.TryParse(text, NumberStyles.Integer, culture, out var l):
                value = l;
                return true;
            case WorkflowVariableDataType.Decimal
                when decimal.TryParse(text, NumberStyles.Number, culture, out var d):
                value = d;
                return true;
            case WorkflowVariableDataType.Double
                when double.TryParse(text, NumberStyles.Float, culture, out var n):
                value = n;
                return true;
            case WorkflowVariableDataType.Boolean
                when TryParseBoolean(text, out var b):
                value = b;
                return true;
            case WorkflowVariableDataType.DateTime
                when DateTime.TryParse(text, culture, DateTimeStyles.RoundtripKind, out var t):
                value = t;
                return true;
        }

        error = UiText.T(typeof(WorkflowVariableDataTypes).Assembly, "变量值不是有效的{0}", type.GetDisplayName());
        return false;
    }

    private static bool TryParseBoolean(string text, out bool value)
    {
        if (bool.TryParse(text, out value)) return true;
        if (text is "1") { value = true; return true; }
        if (text is "0") { value = false; return true; }
        value = false;
        return false;
    }
}
