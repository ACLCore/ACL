using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Framework.Validation;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using DA = System.ComponentModel.DataAnnotations;

namespace ACLPlugins.Data.Validation
{
    /// <summary>
    /// 依据实体上的 DataAnnotations 特性构建保存期校验规则。
    /// <see cref="PageView{TEntity}"/> 与未配置 PageView 的实体共用此处，保证两者特性覆盖面一致。
    /// </summary>
    public static class EntityRuleFactory
    {
        private static readonly ACLPlugins.Abstractions.Reflection.PluginTypeCache<Type, ValidationRuleSet> _ruleSetCache = new();

        /// <summary>
        /// 构建指定实体类型的特性规则（不缓存），供 <see cref="PageView{TEntity}"/> 注入自身 RuleSet。
        /// </summary>
        public static List<IValidationRule> BuildAttributeRules(Type entityType)
        {
            var rules = new List<IValidationRule>();
            if (entityType == null) return rules;

            // 托管属性在实体静态构造中注册，而 typeof() 不会触发静态构造。
            // 少了这步属性表可能为空，导致所有特性被静默跳过。
            RuntimeHelpers.RunClassConstructor(entityType.TypeHandle);

            var managedProperties = ManagedPropertyRepository.Instance.GetProperties(entityType);
            if (managedProperties.Count == 0) return rules;

            var notDuplicates = new List<(IManagedProperty Managed, System.Reflection.PropertyInfo Info, NotDuplicateAttribute Attr, string DisplayName)>();

            foreach (var prop in entityType.GetProperties())
            {
                var managedProp = managedProperties.FirstOrDefault(p => p.Name == prop.Name);
                if (managedProp == null) continue;

                var displayAttr = (DA.DisplayAttribute)Attribute.GetCustomAttribute(prop, typeof(DA.DisplayAttribute));
                var displayName = displayAttr?.Name ?? prop.Name;

                foreach (var attr in prop.GetCustomAttributes(typeof(DA.ValidationAttribute), true).Cast<DA.ValidationAttribute>())
                {
                    switch (attr)
                    {
                        case DA.RequiredAttribute required:
                            rules.Add(new RequiredRule(managedProp, required.ErrorMessage, displayName));
                            break;

                        case DA.RegularExpressionAttribute regex:
                            rules.Add(new RegexMatchRule(managedProp, regex.Pattern, regex.ErrorMessage, displayName));
                            break;

                        default:
                            rules.Add(new DataAnnotationRule(managedProp, attr, displayName));
                            break;
                    }
                }

                // NotDuplicate 不是 ValidationAttribute，且需要访问数据库，单独承接
                var notDuplicate = (NotDuplicateAttribute)Attribute.GetCustomAttribute(prop, typeof(NotDuplicateAttribute));
                if (notDuplicate != null)
                    notDuplicates.Add((managedProp, prop, notDuplicate, displayName));
            }

            foreach (var rule in BuildNotDuplicateRules(notDuplicates))
                rules.Add(rule);

            return rules;
        }

        private static IEnumerable<NotDuplicateRule> BuildNotDuplicateRules(
            List<(IManagedProperty Managed, System.Reflection.PropertyInfo Info, NotDuplicateAttribute Attr, string DisplayName)> items)
        {
            var singles = items.Where(x => string.IsNullOrWhiteSpace(x.Attr.Group));
            foreach (var item in singles)
            {
                yield return new NotDuplicateRule(item.Managed)
                {
                    MessageTemplate = string.IsNullOrWhiteSpace(item.Attr.ErrorMessage) ? ValidationMessages.Duplicate : item.Attr.ErrorMessage,
                    DisplayNames = new[] { item.DisplayName }
                };
            }

            var groups = items
                .Where(x => !string.IsNullOrWhiteSpace(x.Attr.Group))
                .GroupBy(x => x.Attr.Group!.Trim(), StringComparer.OrdinalIgnoreCase);

            foreach (var g in groups)
            {
                var ordered = g.OrderBy(x => x.Info.MetadataToken).ToList();
                var chosen = ordered
                    .Select(x => x.Attr.ErrorMessage)
                    .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m) && m != ValidationMessages.Duplicate);
                yield return new NotDuplicateRule(ordered.Select(x => x.Managed).ToArray())
                {
                    MessageTemplate = string.IsNullOrWhiteSpace(chosen) ? ValidationMessages.Duplicate : chosen,
                    DisplayNames = ordered.Select(x => x.DisplayName).ToArray()
                };
            }
        }

        /// <summary>
        /// 获取指定实体类型的特性规则集（带缓存），供未配置 <see cref="PageView{TEntity}"/> 的实体使用。
        /// </summary>
        public static ValidationRuleSet GetAttributeRuleSet(Type entityType)
        {
            return _ruleSetCache.GetOrAdd(entityType, type =>
            {
                var ruleSet = new ValidationRuleSet();
                foreach (var rule in BuildAttributeRules(type))
                {
                    ruleSet.AddRule(rule);
                }
                return ruleSet;
            });
        }
    }
}
