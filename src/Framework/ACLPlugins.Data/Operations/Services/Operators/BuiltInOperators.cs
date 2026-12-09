using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace ACLPlugins.Data.Operations.Services.Operators
{
    // ==========================================
    // 内置操作符：字符串类型
    // ==========================================

    /// <summary>eq — 等于（通用）</summary>
    internal sealed class EqOperator : IFilterOperator
    {
        public string Name => "eq";

        public Expression? Build(Expression prop, Type propType, string rawValue)
        {
            var val = FilterValueConverter.Convert(rawValue, propType);
            return val is null ? null : Expression.Equal(prop, Expression.Constant(val, propType));
        }
    }

    /// <summary>neq — 不等于</summary>
    internal sealed class NeqOperator : IFilterOperator
    {
        public string Name => "neq";

        public Expression? Build(Expression prop, Type propType, string rawValue)
        {
            var val = FilterValueConverter.Convert(rawValue, propType);
            return val is null ? null : Expression.NotEqual(prop, Expression.Constant(val, propType));
        }
    }

    /// <summary>like — 包含（仅字符串）</summary>
    internal sealed class LikeOperator : IFilterOperator
    {
        public string Name => "like";
        private static readonly MethodInfo ContainsMethod =
            typeof(string).GetMethod("Contains", new[] { typeof(string) })!;

        public Expression? Build(Expression prop, Type propType, string rawValue)
        {
            if (propType != typeof(string)) return null;
            var cleanValue = FilterValueConverter.Unquote(rawValue);
            return Expression.Call(prop, ContainsMethod, Expression.Constant(cleanValue));
        }
    }

    /// <summary>startswith — 前缀匹配（仅字符串）</summary>
    internal sealed class StartsWithOperator : IFilterOperator
    {
        public string Name => "startswith";
        private static readonly MethodInfo StartsWithMethod =
            typeof(string).GetMethod("StartsWith", new[] { typeof(string) })!;

        public Expression? Build(Expression prop, Type propType, string rawValue)
        {
            if (propType != typeof(string)) return null;
            var cleanValue = FilterValueConverter.Unquote(rawValue);
            return Expression.Call(prop, StartsWithMethod, Expression.Constant(cleanValue));
        }
    }

    /// <summary>endswith — 后缀匹配（仅字符串）</summary>
    internal sealed class EndsWithOperator : IFilterOperator
    {
        public string Name => "endswith";
        private static readonly MethodInfo EndsWithMethod =
            typeof(string).GetMethod("EndsWith", new[] { typeof(string) })!;

        public Expression? Build(Expression prop, Type propType, string rawValue)
        {
            if (propType != typeof(string)) return null;
            var cleanValue = FilterValueConverter.Unquote(rawValue);
            return Expression.Call(prop, EndsWithMethod, Expression.Constant(cleanValue));
        }
    }

    // ==========================================
    // 内置操作符：数值比较类型
    // ==========================================

    /// <summary>gt — 大于</summary>
    internal sealed class GtOperator : IFilterOperator
    {
        public string Name => "gt";

        public Expression? Build(Expression prop, Type propType, string rawValue)
        {
            var val = FilterValueConverter.Convert(rawValue, propType);
            return val is null ? null : Expression.GreaterThan(prop, Expression.Constant(val, propType));
        }
    }

    /// <summary>ge — 大于等于</summary>
    internal sealed class GeOperator : IFilterOperator
    {
        public string Name => "ge";

        public Expression? Build(Expression prop, Type propType, string rawValue)
        {
            var val = FilterValueConverter.Convert(rawValue, propType);
            return val is null ? null : Expression.GreaterThanOrEqual(prop, Expression.Constant(val, propType));
        }
    }

    /// <summary>lt — 小于</summary>
    internal sealed class LtOperator : IFilterOperator
    {
        public string Name => "lt";

        public Expression? Build(Expression prop, Type propType, string rawValue)
        {
            var val = FilterValueConverter.Convert(rawValue, propType);
            return val is null ? null : Expression.LessThan(prop, Expression.Constant(val, propType));
        }
    }

    /// <summary>le — 小于等于</summary>
    internal sealed class LeOperator : IFilterOperator
    {
        public string Name => "le";

        public Expression? Build(Expression prop, Type propType, string rawValue)
        {
            var val = FilterValueConverter.Convert(rawValue, propType);
            return val is null ? null : Expression.LessThanOrEqual(prop, Expression.Constant(val, propType));
        }
    }

    // ==========================================
    // 内置操作符：集合类型
    // ==========================================

    /// <summary>in — 集合包含（逗号分隔多值，如 Status in 1,2,3）</summary>
    internal sealed class InOperator : IFilterOperator
    {
        public string Name => "in";

        public Expression? Build(Expression prop, Type propType, string rawValue)
        {
            var cleanRaw = rawValue.Trim().Trim('(', ')');
            var values = cleanRaw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var targetListType = typeof(List<>).MakeGenericType(propType);
            var listInstance = Activator.CreateInstance(targetListType)!;
            var addMethod = targetListType.GetMethod("Add")!;

            foreach (var v in values)
            {
                var converted = FilterValueConverter.Convert(v.Trim(), propType);
                if (converted is not null)
                    addMethod.Invoke(listInstance, new[] { converted });
            }

            var constantList = Expression.Constant(listInstance, targetListType);
            var containsMethod = targetListType.GetMethod("Contains", new[] { propType })!;
            return Expression.Call(constantList, containsMethod, prop);
        }
    }
}
