using System;

namespace ACLPlugins.UI.Definition
{
    /// <summary>
    /// 实体字段校验规则元数据。由显示层（UI Schema）提供，供实体模型做必填等基础校验。
    /// </summary>
    public class EntityFieldRule
    {
        /// <summary>是否必填</summary>
        public bool IsRequired { get; set; }

        /// <summary>字段显示名（用于生成中文校验提示）</summary>
        public string Label { get; set; } = string.Empty;
    }

    /// <summary>
    /// 实体校验元数据提供者抽象。实体模型通过它获取字段校验规则，而不直接依赖 UI 注册表。
    /// </summary>
    public interface IEntityRuleMetadataProvider
    {
        /// <summary>获取实体某属性的校验规则，未配置返回 null。</summary>
        EntityFieldRule? GetFieldRule(Type entityType, string propertyName);
    }
}