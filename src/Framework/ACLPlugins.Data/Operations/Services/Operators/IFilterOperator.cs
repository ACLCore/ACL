using System;
using System.Linq.Expressions;

namespace ACLPlugins.Data.Operations.Services.Operators
{
    /// <summary>
    /// 过滤操作符策略接口，负责将字段表达式与字面量值组合为 LINQ 比较表达式。
    /// 实现此接口并通过 <see cref="FilterOperators.Register"/> 注册即可扩展自定义操作符。
    /// </summary>
    public interface IFilterOperator
    {
        /// <summary>
        /// 操作符名称（小写），用于从 filter 字符串匹配，如 "eq" "gt" "like" "in"。
        /// </summary>
        string Name { get; }

        /// <summary>
        /// 构建比较表达式节点。
        /// </summary>
        /// <param name="prop">列表达式：属性访问（如 x.Age），或路径投影列的子查询。</param>
        /// <param name="propType">属性的 CLR 类型。</param>
        /// <param name="rawValue">前端传入的原始字符串值（如 "18" "张三" "1,2,3"）。</param>
        /// <returns>LINQ 表达式节点，返回 null 表示跳过该条件。</returns>
        Expression? Build(Expression prop, Type propType, string rawValue);
    }
}
