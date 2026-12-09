namespace ACLPlugins.Workflows.Abstractions;

/// <summary>
/// 设计期活动属性的检查器控件类型。
/// StringList 序列化仍是逗号分隔字符串，蓝图 JSON 形状不变。
/// </summary>
public enum ActivityPropertyType
{
    String = 0,
    Integer = 1,
    Boolean = 2,
    Select = 3,
    StringList = 4,

    /// <summary>名称/值多行。蓝图存 JSON 数组，如 [{"Name":"ta","Value":"123"}]。</summary>
    KeyValueList = 5,

    /// <summary>多行文本（表达式、脚本）。蓝图仍是字符串。</summary>
    Multiline = 6,

    /// <summary>JSON 数组。条件分支的 if / else if 列表用这个，归一化时不能压成字符串。</summary>
    JsonArray = 7
}
