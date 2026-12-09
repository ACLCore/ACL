namespace ACLPlugins.Core.Security;

/// <summary>
/// 脱敏规则类型
/// </summary>
public enum MaskType
{
    /// <summary>
    /// 自定义规则（按 PrefixKeep / SuffixKeep 设置保留位数）
    /// </summary>
    Custom = 0,

    /// <summary>
    /// 手机号（保留前3后4，中间4位星号，如 138****8888）
    /// </summary>
    PhoneNumber = 1,

    /// <summary>
    /// 身份证号（保留前4后2，如 4201************12）
    /// </summary>
    IdCard = 2,

    /// <summary>
    /// 中文/英文姓名（双字隐藏后一位"张*"；三字隐藏中间"李*明"；多字隐藏中间"诸**明"）
    /// </summary>
    ChineseName = 3,

    /// <summary>
    /// 银行卡号（保留前4后4，中间打星）
    /// </summary>
    BankCard = 4,

    /// <summary>
    /// 电子邮箱（@前面只保留首尾字符，如 a***b@domain.com）
    /// </summary>
    Email = 5,

    /// <summary>
    /// 地址信息（保留省市区县等前6字符，后面打星）
    /// </summary>
    Address = 6,

    /// <summary>
    /// 敏感数值/金额（完全遮蔽为固定星号 ****）
    /// </summary>
    Complete = 7
}
