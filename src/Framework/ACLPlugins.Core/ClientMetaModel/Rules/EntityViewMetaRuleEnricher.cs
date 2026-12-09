using System;
using System.Collections.Generic;
using System.Linq;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 在 PageView Build 完成后，为属性/计算字段填充 <see cref="EntityPropertyMeta.RuleDependencies"/>。
    /// </summary>
    public static class EntityViewMetaRuleEnricher
    {
        public static void Enrich(EntityViewMeta meta)
        {
            EnrichProperties(meta.Properties);
            EnrichProperties(meta.QueryProperties);
            EnrichProperties(meta.ListProperties);
            EnrichProperties(meta.DetailProperties);

            foreach (var computed in meta.ComputedFields)
            {
                computed.DependsOn = RuleDependencyExtractor
                    .ExtractFromValue(computed.Expression)
                    .Union(RuleDependencyExtractor.ExtractFromCondition(computed.VisibleWhen))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }

        private static void EnrichProperties(IEnumerable<EntityPropertyMeta> properties)
        {
            foreach (var prop in properties)
            {
                var deps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var name in RuleDependencyExtractor.ExtractFromBehaviorRules(prop.DynamicRules))
                    deps.Add(name);
                foreach (var name in RuleDependencyExtractor.ExtractFromValidationRules(prop.ValidationRules))
                    deps.Add(name);
                foreach (var name in RuleDependencyExtractor.ExtractFromEditorSwitchRules(prop.EditorSwitchRules))
                    deps.Add(name);

                if (prop.DependsOn != null)
                {
                    foreach (var name in prop.DependsOn)
                        deps.Add(name);
                }

                prop.RuleDependencies = deps.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }
    }
}
