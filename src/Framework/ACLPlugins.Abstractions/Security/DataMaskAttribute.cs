using System;

namespace ACLPlugins.Core.Security;

/// <summary>
/// 字段脱敏特性
/// 标记在实体、DTO 或视图属性上，指明该字段在输出给前端展示时需要遵循的脱敏规则。
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false, Inherited = true)]
public class DataMaskAttribute : Attribute
{
    /// <summary>
    /// 脱敏规则类型
    /// </summary>
    public MaskType MaskType { get; }

    /// <summary>
    /// 开头保留明文字符数（用于 Custom 模式）
    /// </summary>
    public int PrefixKeep { get; set; }

    /// <summary>
    /// 结尾保留明文字符数（用于 Custom 模式）
    /// </summary>
    public int SuffixKeep { get; set; }

    /// <summary>
    /// 替换字符，默认为 '*'
    /// </summary>
    public char MaskChar { get; set; } = '*';

    /// <summary>
    /// 预留字段权限标识。拥有该权限策略的用户可绕过脱敏直接查看明文。
    /// </summary>
    public string? Permission { get; set; }

    /// <summary>
    /// 使用预定义的脱敏规则初始化
    /// </summary>
    public DataMaskAttribute(MaskType maskType)
    {
        MaskType = maskType;
    }

    /// <summary>
    /// 使用自定义的前后保留字符数初始化
    /// </summary>
    /// <param name="prefixKeep">前缀保留字符数</param>
    /// <param name="suffixKeep">后缀保留字符数</param>
    public DataMaskAttribute(int prefixKeep, int suffixKeep)
    {
        MaskType = MaskType.Custom;
        PrefixKeep = prefixKeep;
        SuffixKeep = suffixKeep;
    }
}
