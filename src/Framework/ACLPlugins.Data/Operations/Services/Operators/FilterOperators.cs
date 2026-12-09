using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace ACLPlugins.Data.Operations.Services.Operators
{
    /// <summary>
    /// 线程安全的过滤操作符注册中心，内置标准操作符（eq/neq/gt/ge/lt/le/like/startswith/endswith/in）。
    /// 支持插件在运行时通过 <see cref="Register"/> 热注册自定义操作符。
    /// </summary>
    public static class FilterOperators
    {
        private static readonly ConcurrentDictionary<string, IFilterOperator> _operators = new(StringComparer.OrdinalIgnoreCase);

        static FilterOperators()
        {
            // 注册所有内置操作符
            RegisterBuiltIn(
                new EqOperator(),
                new NeqOperator(),
                new GtOperator(),
                new GeOperator(),
                new LtOperator(),
                new LeOperator(),
                new LikeOperator(),
                new StartsWithOperator(),
                new EndsWithOperator(),
                new InOperator()
            );
            _operators["contains"] = _operators["like"];

            // 查询栏元数据里 QueryOperatorType 按枚举名序列化（Equal、GreaterThan…），页面曾把它小写后直接拼进 filter；
            // 认这些拼写，避免旧页面的等值、比较条件被当成未知操作符静默丢掉
            _operators["equal"] = _operators["eq"];
            _operators["notequal"] = _operators["neq"];
            _operators["greaterthan"] = _operators["gt"];
            _operators["greaterthanorequal"] = _operators["ge"];
            _operators["lessthan"] = _operators["lt"];
            _operators["lessthanorequal"] = _operators["le"];
        }

        private static void RegisterBuiltIn(params IFilterOperator[] operators)
        {
            foreach (var op in operators)
                _operators[op.Name] = op;
        }

        /// <summary>
        /// 注册自定义操作符（或覆盖内置操作符）。
        /// 操作符名称不区分大小写。
        /// </summary>
        public static void Register(IFilterOperator op)
        {
            if (op is null) throw new ArgumentNullException(nameof(op));
            _operators[op.Name] = op;
        }

        /// <summary>
        /// 批量注册自定义操作符。
        /// </summary>
        public static void Register(IEnumerable<IFilterOperator> operators)
        {
            foreach (var op in operators) Register(op);
        }

        /// <summary>
        /// 根据名称查找操作符（大小写不敏感）。
        /// </summary>
        public static IFilterOperator? Find(string name)
        {
            _operators.TryGetValue(name, out var op);
            return op;
        }

        /// <summary>
        /// 获取所有已注册的操作符名称列表。
        /// </summary>
        public static IEnumerable<string> GetAllNames() => _operators.Keys;
    }
}
