using System;
using System.Collections.Generic;
using System.Linq;

namespace ACLPlugins.Core.CodeRule
{
    /// <summary>按算法类 FullName 解析参数规格。</summary>
    public static class CodeRuleParamSpecLookup
    {
        public static Dictionary<string, List<CodeRuleParamSpec>> Index(IEnumerable<ICodeRuleAlgorithm> algorithms)
        {
            var map = new Dictionary<string, List<CodeRuleParamSpec>>(StringComparer.OrdinalIgnoreCase);
            foreach (var algo in algorithms)
            {
                var type = algo.GetType();
                var key = type.FullName ?? type.Name;
                map[key] = algo.GetParameterSpecs().ToList();
            }
            return map;
        }

        public static List<CodeRuleParamSpec> Resolve(
            IReadOnlyDictionary<string, List<CodeRuleParamSpec>> map,
            string? algorithmClass)
        {
            if (string.IsNullOrWhiteSpace(algorithmClass) || map.Count == 0)
                return new List<CodeRuleParamSpec>();

            return map.TryGetValue(algorithmClass, out var specs)
                ? specs
                : new List<CodeRuleParamSpec>();
        }
    }
}
