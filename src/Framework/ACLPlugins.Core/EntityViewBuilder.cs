using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

namespace ACLPlugins.UI.Definition
{
    /// <summary>
    /// UI 配置的聚合构建器，提供 View.Property(x => x.Name) 入口
    /// </summary>
    public class EntityViewBuilder<T>
    {
        private readonly Dictionary<string, FieldViewBuilder> _builders = new();

        /// <summary>
        /// 选中实体的一个属性进行 UI 配置
        /// </summary>
        public FieldViewBuilder Property<TProperty>(Expression<Func<T, TProperty>> propertyExpression)
        {
            var propertyName = GetPropertyName(propertyExpression);
            if (!_builders.ContainsKey(propertyName))
            {
                _builders[propertyName] = new FieldViewBuilder(propertyName);
            }
            return _builders[propertyName];
        }

        /// <summary>
        /// 收集并生成最终的 UI Schema
        /// </summary>
        public List<FieldViewMetadata> BuildSchema()
        {
            return _builders.Values.Select(b => b.Build()).ToList();
        }

        private string GetPropertyName<TProperty>(Expression<Func<T, TProperty>> propertyExpression)
        {
            if (propertyExpression.Body is MemberExpression memberExpr)
            {
                return memberExpr.Member.Name;
            }
            throw new ArgumentException("必须传递简单的属性访问表达式，例如 x => x.Name", nameof(propertyExpression));
        }
    }
}