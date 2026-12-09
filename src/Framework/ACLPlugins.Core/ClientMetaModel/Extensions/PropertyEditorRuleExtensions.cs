using System;
using System.Linq.Expressions;
using ACLPlugins.UI.Definition.ClientMetaModel.Rules;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Extensions
{
    /// <summary>
    /// 按条件切换字段编辑器。
    /// </summary>
    public static class PropertyEditorRuleExtensions
    {
        public static PropertyBuilder<TEntity, TProperty> WhenEditor<TEntity, TProperty>(
            this PropertyBuilder<TEntity, TProperty> builder,
            Expression<Func<TEntity, bool>> predicate,
            string editorType)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(predicate);
            if (string.IsNullOrWhiteSpace(editorType))
                throw new ArgumentException("编辑器类型不能为空。", nameof(editorType));

            builder.Meta.EditorSwitchRules.Add(new UiEditorSwitchRuleMeta
            {
                Condition = RuleExpressionParser.Parse(predicate),
                EditorType = editorType
            });
            return builder;
        }
    }
}
