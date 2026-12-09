using System;
using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using System.Reflection;
using ACLPlugins.UI.Definition.ClientMetaModel.Rules;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Extensions
{
    /// <summary>
    /// 视图级计算字段 Fluent API。
    /// </summary>
    public static class ViewComputedFieldExtensions
    {
        /// <summary>
        /// 绑定实体已有属性的计算表达式（目标属性用胖箭头，用法接近 <c>BindProperty</c>）。
        /// </summary>
        /// <example>
        /// <code>
        /// View.BindComputed(p => p.ConsumeVolume, p => p.TestData2 - p.TestData);
        /// View.BindProperty(p => p.ConsumeVolume).Header("标液消耗量").Readonly();
        /// </code>
        /// </example>
        public static ViewBuilder<TEntity> BindComputed<TEntity, TProperty, TResult>(
            this ViewBuilder<TEntity> view,
            Expression<Func<TEntity, TProperty>> property,
            Expression<Func<TEntity, TResult>> expression,
            Expression<Func<TEntity, bool>>? visibleWhen = null)
        {
            ArgumentNullException.ThrowIfNull(property);
            var name = GetMemberName(property);
            var label = GetDisplayName(property) ?? name;
            return BindComputed(view, name, label, expression, visibleWhen);
        }

        /// <summary>
        /// 绑定虚拟计算字段（实体上无对应属性时使用字符串名）。
        /// </summary>
        public static ViewBuilder<TEntity> BindComputed<TEntity, TResult>(
            this ViewBuilder<TEntity> view,
            string name,
            string label,
            Expression<Func<TEntity, TResult>> expression,
            Expression<Func<TEntity, bool>>? visibleWhen = null)
        {
            ArgumentNullException.ThrowIfNull(view);
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("计算字段名不能为空。", nameof(name));

            view.Meta.ComputedFields.Add(new UiComputedFieldMeta
            {
                Name = name,
                Label = string.IsNullOrWhiteSpace(label) ? name : label,
                Expression = RuleValueExpressionParser.Parse(expression),
                Readonly = true,
                VisibleWhen = visibleWhen == null ? null : RuleExpressionParser.Parse(visibleWhen)
            });
            return view;
        }

        private static string GetMemberName<TEntity, TProperty>(Expression<Func<TEntity, TProperty>> expression)
        {
            var body = expression.Body;
            if (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Operand: var operand })
                body = operand;

            if (body is MemberExpression member)
                return member.Member.Name;

            throw new ArgumentException("仅支持属性访问表达式，例如 p => p.ConsumeVolume。", nameof(expression));
        }

        private static string? GetDisplayName<TEntity, TProperty>(Expression<Func<TEntity, TProperty>> expression)
        {
            var body = expression.Body;
            if (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Operand: var operand })
                body = operand;

            if (body is not MemberExpression member)
                return null;

            var display = member.Member.GetCustomAttribute<DisplayAttribute>();
            return string.IsNullOrWhiteSpace(display?.Name) ? null : display.Name;
        }
    }
}
