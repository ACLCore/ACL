using System;
using System.Linq.Expressions;
using ACLPlugins.UI.Definition.ClientMetaModel.Rules;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Extensions
{
    /// <summary>
    /// 列表行条件样式 Fluent API。
    /// </summary>
    public static class ViewRowStyleRuleExtensions
    {
        public static ViewBuilder<TEntity> AddRowStyleRule<TEntity>(
            this ViewBuilder<TEntity> view,
            Expression<Func<TEntity, bool>> predicate,
            string? inlineStyle = null,
            string? cssClass = null)
        {
            ArgumentNullException.ThrowIfNull(view);
            ArgumentNullException.ThrowIfNull(predicate);

            view.Meta.RowStyleRules.Add(new RowStyleRuleMeta
            {
                Condition = RuleExpressionParser.Parse(predicate),
                Style = new UiStylePayload
                {
                    InlineStyle = inlineStyle,
                    CssClass = cssClass
                }
            });
            return view;
        }

        /// <summary>兼容旧版字符串表达式（不推荐新代码使用）。</summary>
        [Obsolete("请改用 AddRowStyleRule(Expression<Func<TEntity,bool>> predicate, ...)。", false)]
        public static void AddRowStyleRuleLegacy<TEntity>(
            this ViewBuilder<TEntity> view,
            string expression,
            string style,
            string? cssClass = null)
        {
            ArgumentNullException.ThrowIfNull(view);
            if (string.IsNullOrWhiteSpace(expression)) return;

            view.Meta.RowStyleRules.Add(new RowStyleRuleMeta
            {
                LegacyExpression = expression.Trim(),
                Style = new UiStylePayload
                {
                    InlineStyle = style ?? string.Empty,
                    CssClass = cssClass
                },
                Condition = new UiConditionRule { Logic = "CONST", Value = false }
            });
        }
    }
}
