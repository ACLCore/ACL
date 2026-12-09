using System;

namespace ACLPlugins.Core.Security;

/// <summary>
/// 数据脱敏计算工具类
/// 提供针对常见敏感字段（手机号、身份证、姓名、银行卡、邮箱、地址、金额等）的高性能脱敏格式化。
/// </summary>
public static class MaskHelper
{
    /// <summary>
    /// 根据指定的脱敏规则对字符串进行脱敏处理
    /// </summary>
    /// <param name="value">原始明文字符串</param>
    /// <param name="maskType">脱敏类型</param>
    /// <param name="maskChar">掩码替换符号，默认 '*'</param>
    /// <param name="prefixKeep">自定义模式下的前缀保留字符数</param>
    /// <param name="suffixKeep">自定义模式下的后缀保留字符数</param>
    /// <returns>脱敏后的字符串</returns>
    public static string Mask(string? value, MaskType maskType, char maskChar = '*', int prefixKeep = 0, int suffixKeep = 0)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value ?? string.Empty;
        }

        return maskType switch
        {
            MaskType.PhoneNumber => MaskPhoneNumber(value, maskChar),
            MaskType.IdCard => MaskIdCard(value, maskChar),
            MaskType.ChineseName => MaskChineseName(value, maskChar),
            MaskType.BankCard => MaskBankCard(value, maskChar),
            MaskType.Email => MaskEmail(value, maskChar),
            MaskType.Address => MaskAddress(value, maskChar),
            MaskType.Complete => new string(maskChar, 4),
            MaskType.Custom => MaskCustom(value, prefixKeep, suffixKeep, maskChar),
            _ => MaskCustom(value, prefixKeep, suffixKeep, maskChar)
        };
    }

    /// <summary>
    /// 根据 DataMaskAttribute 配置进行脱敏
    /// </summary>
    public static string Mask(string? value, DataMaskAttribute attribute)
    {
        if (attribute == null)
        {
            return value ?? string.Empty;
        }

        return Mask(value, attribute.MaskType, attribute.MaskChar, attribute.PrefixKeep, attribute.SuffixKeep);
    }

    /// <summary>
    /// 手机号脱敏：保留前3后4，中间打星（如 138****8888）
    /// </summary>
    public static string MaskPhoneNumber(string phone, char maskChar = '*')
    {
        if (string.IsNullOrWhiteSpace(phone) || phone.Length < 7)
        {
            return phone;
        }

        if (phone.Length == 11)
        {
            return $"{phone[..3]}{new string(maskChar, 4)}{phone[7..]}";
        }

        // 非11位电话号码按比例或通用规则处理（前3后4，如果长度不足则保守只留前2后2）
        return MaskCustom(phone, 3, 4, maskChar);
    }

    /// <summary>
    /// 身份证号脱敏：18位保留前4后2（如 4201************12），15位保留前4后2
    /// </summary>
    public static string MaskIdCard(string idCard, char maskChar = '*')
    {
        if (string.IsNullOrWhiteSpace(idCard) || idCard.Length < 8)
        {
            return idCard;
        }

        return MaskCustom(idCard, 4, 2, maskChar);
    }

    /// <summary>
    /// 姓名脱敏：
    /// 双字姓名隐藏后一位（张三 -> 张*）
    /// 三字姓名隐藏中间一位（李小明 -> 李*明）
    /// 四字及以上姓名隐藏中间所有字符（诸葛孔明 -> 诸**明）
    /// </summary>
    public static string MaskChineseName(string name, char maskChar = '*')
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return name;
        }

        int length = name.Length;
        if (length <= 1)
        {
            return name;
        }

        if (length == 2)
        {
            return $"{name[0]}{maskChar}";
        }

        // 3位及以上：保留首位和末位，中间全打星
        int maskLength = length - 2;
        return $"{name[0]}{new string(maskChar, maskLength)}{name[^1]}";
    }

    /// <summary>
    /// 银行卡号脱敏：保留前4后4，中间打星（如 6222***********1234）
    /// </summary>
    public static string MaskBankCard(string card, char maskChar = '*')
    {
        if (string.IsNullOrWhiteSpace(card) || card.Length <= 8)
        {
            return card;
        }

        return MaskCustom(card, 4, 4, maskChar);
    }

    /// <summary>
    /// 电子邮箱脱敏：保留 @ 之前首尾字符，如 a***b@domain.com
    /// </summary>
    public static string MaskEmail(string email, char maskChar = '*')
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return email;
        }

        int atIndex = email.IndexOf('@');
        if (atIndex <= 1)
        {
            return email;
        }

        string prefix = email[..atIndex];
        string suffix = email[atIndex..];

        if (prefix.Length <= 2)
        {
            return $"{prefix[0]}{maskChar}{suffix}";
        }

        string maskedPrefix = $"{prefix[0]}{new string(maskChar, Math.Min(prefix.Length - 2, 4))}{prefix[^1]}";
        return $"{maskedPrefix}{suffix}";
    }

    /// <summary>
    /// 地址脱敏：保留前6个字符（如“广东省深圳市南山区******”）
    /// </summary>
    public static string MaskAddress(string address, char maskChar = '*')
    {
        if (string.IsNullOrWhiteSpace(address) || address.Length <= 6)
        {
            return address;
        }

        int maskLength = Math.Min(address.Length - 6, 8);
        return $"{address[..6]}{new string(maskChar, maskLength)}";
    }

    /// <summary>
    /// 通用自定义脱敏：保留前 prefixKeep 位和后 suffixKeep 位
    /// </summary>
    public static string MaskCustom(string value, int prefixKeep, int suffixKeep, char maskChar = '*')
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        int length = value.Length;
        if (prefixKeep < 0) prefixKeep = 0;
        if (suffixKeep < 0) suffixKeep = 0;

        if (prefixKeep + suffixKeep >= length)
        {
            return value;
        }

        int maskLength = length - prefixKeep - suffixKeep;
        return string.Create(length, (value, prefixKeep, suffixKeep, maskLength, maskChar), static (span, state) =>
        {
            state.value.AsSpan(0, state.prefixKeep).CopyTo(span);
            span.Slice(state.prefixKeep, state.maskLength).Fill(state.maskChar);
            state.value.AsSpan(state.value.Length - state.suffixKeep, state.suffixKeep).CopyTo(span.Slice(state.prefixKeep + state.maskLength));
        });
    }
}
