using System;
using System.Collections.Generic;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 从规则 AST 提取字段依赖，用于构建统一依赖图。
    /// </summary>
    public static class RuleDependencyExtractor
    {
        public static IReadOnlyCollection<string> ExtractFromCondition(UiConditionRule? condition)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (condition == null) return set;
            CollectFromCondition(condition, set);
            set.Remove(RuleExpressionParser.IsNewField);
            return set;
        }

        public static IReadOnlyCollection<string> ExtractFromValue(UiValueExpression? expression)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (expression == null) return set;
            CollectFromValue(expression, set);
            return set;
        }

        public static IReadOnlyCollection<string> ExtractFromBehaviorRules(IEnumerable<UiBehaviorRule>? rules)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (rules == null) return set;
            foreach (var rule in rules)
                CollectFromCondition(rule.Condition, set);
            set.Remove(RuleExpressionParser.IsNewField);
            return set;
        }

        public static IReadOnlyCollection<string> ExtractFromValidationRules(IEnumerable<UiValidationRuleMeta>? rules)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (rules == null) return set;
            foreach (var rule in rules)
            {
                if (rule.When != null)
                    CollectFromCondition(rule.When, set);
            }
            set.Remove(RuleExpressionParser.IsNewField);
            return set;
        }

        public static IReadOnlyCollection<string> ExtractFromEditorSwitchRules(IEnumerable<UiEditorSwitchRuleMeta>? rules)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (rules == null) return set;
            foreach (var rule in rules)
                CollectFromCondition(rule.Condition, set);
            set.Remove(RuleExpressionParser.IsNewField);
            return set;
        }

        private static void CollectFromCondition(UiConditionRule node, HashSet<string> set)
        {
            if (!string.IsNullOrEmpty(node.Field))
                set.Add(node.Field);

            if (node.LeftValue != null)
                CollectFromValue(node.LeftValue, set);
            if (node.RightValue != null)
                CollectFromValue(node.RightValue, set);

            if (node.Children == null) return;
            foreach (var child in node.Children)
                CollectFromCondition(child, set);
        }

        private static void CollectFromValue(UiValueExpression node, HashSet<string> set)
        {
            if (node.Kind == "FIELD" && !string.IsNullOrEmpty(node.Field))
                set.Add(node.Field);

            if (node.Args == null) return;
            foreach (var arg in node.Args)
                CollectFromValue(arg, set);
        }
    }
}
