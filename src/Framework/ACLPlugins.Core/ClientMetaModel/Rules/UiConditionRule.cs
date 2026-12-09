using System.Collections.Generic;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 前端可求值的布尔条件 AST。
    /// 简单比较：Field + Operator + Value；
    /// 复杂比较：Logic=COMPARE + Operator + LeftValue + RightValue；
    /// 组合：Logic=AND|OR|NOT|CONST + Children。
    /// </summary>
    public class UiConditionRule
    {
        /// <summary>
        /// 实体属性名（PascalCase）。特殊字段 <c>__isNew</c> 表示是否新建行。
        /// </summary>
        public string? Field { get; set; }

        public string? Operator { get; set; }

        public object? Value { get; set; }

        public string? Logic { get; set; }

        public List<UiConditionRule>? Children { get; set; }

        /// <summary>复杂比较左操作数（与 Field 互斥）。</summary>
        public UiValueExpression? LeftValue { get; set; }

        /// <summary>复杂比较右操作数（与 Value 互斥）。</summary>
        public UiValueExpression? RightValue { get; set; }

        public UiConditionRule Clone()
        {
            var clone = new UiConditionRule
            {
                Field = Field,
                Operator = Operator,
                Value = Value,
                Logic = Logic,
                LeftValue = LeftValue?.Clone(),
                RightValue = RightValue?.Clone()
            };

            if (Children != null)
            {
                clone.Children = new List<UiConditionRule>(Children.Count);
                foreach (var child in Children)
                    clone.Children.Add(child.Clone());
            }

            return clone;
        }
    }
}
