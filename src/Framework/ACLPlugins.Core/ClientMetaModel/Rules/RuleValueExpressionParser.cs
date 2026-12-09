using System;
using System.Collections.Generic;
using System.Linq.Expressions;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 解析 Lambda 中的数值/字段算术表达式（如 <c>p.Qty * p.UnitPrice</c>、<c>p.PurchasePrice * 2</c>）。
    /// </summary>
    public static class RuleValueExpressionParser
    {
        public static UiValueExpression Parse(LambdaExpression expression)
        {
            ArgumentNullException.ThrowIfNull(expression);
            return ParseCore(UnwrapConvert(expression.Body));
        }

        public static UiValueExpression Parse(Expression expression)
        {
            if (expression == null) throw new ArgumentNullException(nameof(expression));
            return ParseCore(UnwrapConvert(expression));
        }

        private static UiValueExpression ParseCore(Expression expr)
        {
            expr = UnwrapConvert(expr);

            if (TryGetMemberPath(expr, out var field))
            {
                return new UiValueExpression { Kind = "FIELD", Field = field };
            }

            if (expr is ConstantExpression constExpr)
            {
                return new UiValueExpression { Kind = "CONST", Value = NormalizeValue(constExpr.Value) };
            }

            var folded = TryEvaluateConstant(expr);
            if (folded != null)
            {
                return new UiValueExpression { Kind = "CONST", Value = NormalizeValue(folded) };
            }

            if (expr is BinaryExpression binary
                && binary.NodeType is ExpressionType.Add or ExpressionType.Subtract
                    or ExpressionType.Multiply or ExpressionType.Divide)
            {
                var kind = binary.NodeType switch
                {
                    ExpressionType.Add => "ADD",
                    ExpressionType.Subtract => "SUB",
                    ExpressionType.Multiply => "MUL",
                    ExpressionType.Divide => "DIV",
                    _ => throw new NotSupportedException()
                };

                return new UiValueExpression
                {
                    Kind = kind,
                    Args = new List<UiValueExpression>
                    {
                        ParseCore(binary.Left),
                        ParseCore(binary.Right)
                    }
                };
            }

            if (expr is UnaryExpression unary && unary.NodeType == ExpressionType.Negate)
            {
                var inner = ParseCore(unary.Operand);
                return new UiValueExpression
                {
                    Kind = "MUL",
                    Args = new List<UiValueExpression>
                    {
                        new UiValueExpression { Kind = "CONST", Value = -1 },
                        inner
                    }
                };
            }

            throw new NotSupportedException(
                $"不支持的数值表达式：{expr}。仅支持字段、常量与 + - * / 运算。");
        }

        internal static bool TryGetMemberPath(Expression expr, out string? path)
        {
            expr = UnwrapConvert(expr);
            if (expr is MemberExpression memberExpr && memberExpr.Expression is ParameterExpression)
            {
                path = memberExpr.Member.Name;
                return true;
            }

            if (expr is MemberExpression nested && nested.Expression is MemberExpression)
            {
                throw new NotSupportedException(
                    $"不支持嵌套属性路径。请只引用实体顶层属性。");
            }

            path = null;
            return false;
        }

        private static Expression UnwrapConvert(Expression expr)
        {
            while (expr.NodeType is ExpressionType.Convert or ExpressionType.ConvertChecked)
            {
                if (expr is UnaryExpression unary)
                    expr = unary.Operand;
                else
                    break;
            }
            return expr;
        }

        private static object? TryEvaluateConstant(Expression expr)
        {
            try
            {
                return Expression.Lambda(expr).Compile().DynamicInvoke();
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 算术表达式里的枚举常量用底层数字（<c>p.Price * SomeEnum.X</c>）。
        /// 相等比较的名字由 <see cref="RuleExpressionParser"/> 单独处理。
        /// </summary>
        private static object? NormalizeValue(object? value)
        {
            if (value == null) return null;
            var type = value.GetType();
            if (type.IsEnum)
                return Convert.ChangeType(value, Enum.GetUnderlyingType(type));
            return value;
        }
    }
}
