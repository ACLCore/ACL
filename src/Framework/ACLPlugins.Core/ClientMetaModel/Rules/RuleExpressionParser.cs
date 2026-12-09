using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using ACLPlugins.Core.Framework;

namespace ACLPlugins.UI.Definition.ClientMetaModel.Rules
{
    /// <summary>
    /// 将强类型布尔 Lambda 解析为 <see cref="UiConditionRule"/> AST。
    /// 支持简单比较、算术比较（如 <c>p.SalePrice &lt; p.PurchasePrice * 2</c>）与逻辑组合。
    /// </summary>
    public static class RuleExpressionParser
    {
        public const string IsNewField = "__isNew";

        public static UiConditionRule Parse(LambdaExpression expression)
        {
            ArgumentNullException.ThrowIfNull(expression);
            try
            {
                return ParseCore(expression.Body);
            }
            catch (NotSupportedException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new NotSupportedException(
                    $"无法解析 UI 条件表达式：{expression}。", ex);
            }
        }

        private static UiConditionRule ParseCore(Expression expr)
        {
            expr = UnwrapConvert(expr);

            if (expr is BinaryExpression binaryLogic
                && (binaryLogic.NodeType == ExpressionType.AndAlso || binaryLogic.NodeType == ExpressionType.OrElse))
            {
                var logicType = binaryLogic.NodeType == ExpressionType.AndAlso ? "AND" : "OR";
                var children = new List<UiConditionRule>();
                FlattenSameLogic(children, ParseCore(binaryLogic.Left), logicType);
                FlattenSameLogic(children, ParseCore(binaryLogic.Right), logicType);
                return new UiConditionRule { Logic = logicType, Children = children };
            }

            if (expr is UnaryExpression unary && unary.NodeType == ExpressionType.Not)
            {
                return new UiConditionRule
                {
                    Logic = "NOT",
                    Children = new List<UiConditionRule> { ParseCore(unary.Operand) }
                };
            }

            if (expr is BinaryExpression binary && IsComparison(binary.NodeType))
            {
                return ParseComparison(binary);
            }

            if (RuleValueExpressionParser.TryGetMemberPath(expr, out var boolMemberPath))
            {
                return BuildSimpleComparison(boolMemberPath!, "==", true);
            }

            if (expr is ConstantExpression constExpr && constExpr.Value is bool boolVal)
            {
                return new UiConditionRule { Logic = "CONST", Value = boolVal };
            }

            var folded = TryEvaluateConstant(expr);
            if (folded is bool b)
                return new UiConditionRule { Logic = "CONST", Value = b };

            throw new NotSupportedException(
                $"不支持的表达式节点：{expr}。仅支持属性比较、算术比较、布尔属性、&&、||、!。");
        }

        private static UiConditionRule ParseComparison(BinaryExpression binary)
        {
            var op = GetOperatorString(binary.NodeType);

            // == / != 才写成枚举名，对齐 FlexibleEnumConverter；> < 仍走底层数字给算术比较。
            if (IsEqualityOperator(op)
                && TryGetEnumMember(binary.Left, out var enumField, out var enumType)
                && TryGetEnumConstantName(binary.Right, enumType, out var enumName))
            {
                return BuildSimpleComparison(enumField, op, enumName);
            }

            if (IsEqualityOperator(op)
                && TryGetEnumMember(binary.Right, out enumField, out enumType)
                && TryGetEnumConstantName(binary.Left, enumType, out enumName))
            {
                return BuildSimpleComparison(enumField, InvertOperatorString(binary.NodeType), enumName);
            }

            var left = RuleValueExpressionParser.Parse(binary.Left);
            var right = RuleValueExpressionParser.Parse(binary.Right);

            if (TryCompactSimpleComparison(left, right, op, out var simple))
                return simple;

            return new UiConditionRule
            {
                Logic = "COMPARE",
                Operator = op,
                LeftValue = left,
                RightValue = right
            };
        }

        private static bool TryGetEnumMember(Expression expr, out string field, out Type enumType)
        {
            expr = UnwrapConvert(expr);
            if (expr is MemberExpression member && member.Expression is ParameterExpression)
            {
                var type = Nullable.GetUnderlyingType(member.Type) ?? member.Type;
                if (type.IsEnum)
                {
                    field = member.Member.Name;
                    enumType = type;
                    return true;
                }
            }

            field = null!;
            enumType = null!;
            return false;
        }

        private static bool TryGetEnumConstantName(Expression expr, Type enumType, out string name)
        {
            expr = UnwrapConvert(expr);
            object? value = expr is ConstantExpression constant
                ? constant.Value
                : TryEvaluateConstant(expr);

            if (value == null)
            {
                name = null!;
                return false;
            }

            if (value is Enum e)
            {
                name = e.ToString();
                return true;
            }

            try
            {
                var numeric = Convert.ChangeType(value, Enum.GetUnderlyingType(enumType));
                var boxed = Enum.ToObject(enumType, numeric!);
                if (!Enum.IsDefined(enumType, boxed))
                {
                    name = null!;
                    return false;
                }

                name = boxed.ToString()!;
                return true;
            }
            catch
            {
                name = null!;
                return false;
            }
        }

        private static bool TryCompactSimpleComparison(
            UiValueExpression left,
            UiValueExpression right,
            string op,
            out UiConditionRule rule)
        {
            rule = null!;
            if (left.Kind == "FIELD" && right.Kind == "CONST")
            {
                rule = BuildSimpleComparison(left.Field!, op, right.Value);
                return true;
            }

            if (right.Kind == "FIELD" && left.Kind == "CONST")
            {
                rule = BuildSimpleComparison(right.Field!, InvertOperatorString(ParseOp(op)), left.Value);
                return true;
            }

            return false;
        }

        private static ExpressionType ParseOp(string op) => op switch
        {
            "==" => ExpressionType.Equal,
            "!=" => ExpressionType.NotEqual,
            ">" => ExpressionType.GreaterThan,
            ">=" => ExpressionType.GreaterThanOrEqual,
            "<" => ExpressionType.LessThan,
            "<=" => ExpressionType.LessThanOrEqual,
            _ => ExpressionType.Equal
        };

        private static UiConditionRule BuildSimpleComparison(string fieldPath, string op, object? rawValue)
        {
            var value = NormalizeValue(rawValue);
            if (string.Equals(fieldPath, "PersistenceStatus", StringComparison.Ordinal))
                return RewritePersistenceStatus(op, value);

            return new UiConditionRule
            {
                Field = fieldPath,
                Operator = op,
                Value = value
            };
        }

        private static UiConditionRule RewritePersistenceStatus(string op, object? value)
        {
            var status = ToEnumNumeric(value, typeof(PersistenceStatus));
            if (status == 0)
            {
                if (op == "==")
                    return new UiConditionRule { Field = IsNewField, Operator = "==", Value = true };
                if (op == "!=")
                    return new UiConditionRule { Field = IsNewField, Operator = "==", Value = false };
            }

            throw new NotSupportedException(
                "PersistenceStatus 仅支持与 PersistenceStatus.New 的 == / !=。");
        }

        private static void FlattenSameLogic(List<UiConditionRule> children, UiConditionRule node, string logicType)
        {
            if (node.Logic == logicType && node.Children != null)
                children.AddRange(node.Children);
            else
                children.Add(node);
        }

        private static bool IsEqualityOperator(string op) => op is "==" or "!=";

        private static bool IsComparison(ExpressionType nodeType) =>
            nodeType is ExpressionType.Equal or ExpressionType.NotEqual
                or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual;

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

        private static int ToEnumNumeric(object? value, Type enumType)
        {
            if (value == null) return -1;
            var type = Nullable.GetUnderlyingType(enumType) ?? enumType;
            if (value is Enum e)
                return Convert.ToInt32(e);
            if (value is string s)
            {
                if (int.TryParse(s, out var n)) return n;
                if (type.IsEnum && Enum.TryParse(type, s, ignoreCase: true, out var parsed) && parsed is Enum pe)
                    return Convert.ToInt32(pe);
                return -1;
            }
            return Convert.ToInt32(value);
        }

        /// <summary>
        /// 枚举常量与 <c>FlexibleEnumConverter</c> 一致，发给前端名字而不是底层数字，
        /// 否则 <c>Visible(p => p.Type == InspectionType.IncomingInsp)</c> 对不上接口里的 <c>"IncomingInsp"</c>。
        /// </summary>
        private static object? NormalizeValue(object? value)
        {
            if (value == null) return null;
            var type = value.GetType();
            if (type.IsEnum)
                return value.ToString();
            return value;
        }

        private static string GetOperatorString(ExpressionType nodeType) => nodeType switch
        {
            ExpressionType.Equal => "==",
            ExpressionType.NotEqual => "!=",
            ExpressionType.GreaterThan => ">",
            ExpressionType.GreaterThanOrEqual => ">=",
            ExpressionType.LessThan => "<",
            ExpressionType.LessThanOrEqual => "<=",
            _ => throw new NotSupportedException($"不支持的比较运算符：{nodeType}")
        };

        private static string InvertOperatorString(ExpressionType nodeType) => nodeType switch
        {
            ExpressionType.Equal => "==",
            ExpressionType.NotEqual => "!=",
            ExpressionType.GreaterThan => "<",
            ExpressionType.GreaterThanOrEqual => "<=",
            ExpressionType.LessThan => ">",
            ExpressionType.LessThanOrEqual => ">=",
            _ => "=="
        };
    }
}
