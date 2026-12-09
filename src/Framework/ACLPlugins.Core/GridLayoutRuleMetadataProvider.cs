using System;
using System.Linq;

namespace ACLPlugins.UI.Definition
{
    /// <summary>
    /// 将 UI 层的 IGridLayoutRegistry 适配为实体模型可用的校验元数据提供者。
    /// 使实体模型与 UI 注册表解耦——实体只依赖 IEntityRuleMetadataProvider 抽象。
    /// </summary>
    public class GridLayoutRuleMetadataProvider : IEntityRuleMetadataProvider
    {
        private readonly IGridLayoutRegistry _registry;

        public GridLayoutRuleMetadataProvider(IGridLayoutRegistry registry)
        {
            _registry = registry;
        }

        public EntityFieldRule? GetFieldRule(Type entityType, string propertyName)
        {
            var schema = _registry.GetSchemaFor(entityType);
            var field = schema.FirstOrDefault(x => x.PropertyName == propertyName);
            if (field == null) return null;

            return new EntityFieldRule
            {
                IsRequired = field.IsRequired,
                Label = field.Label
            };
        }
    }
}