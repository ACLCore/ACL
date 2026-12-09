using System;
using System.Collections.Generic;

namespace ACLPlugins.Core.CodeRule
{
    /// <summary>
    /// 当前 Shell 里已注册的全部编码段算法（含各业务插件）。
    /// Host / Blazor 经 ForwardShellScoped 注入，不要从 Host 容器 GetServices。
    /// </summary>
    public interface ICodeRuleAlgorithmCatalog
    {
        IReadOnlyList<ICodeRuleAlgorithm> GetAll();
    }

    public static class CodeRuleAlgorithms
    {
        /// <summary>按明细里存的算法类 FullName 查找。</summary>
        public static ICodeRuleAlgorithm? Find(IEnumerable<ICodeRuleAlgorithm> algorithms, string? algorithmClassName)
        {
            if (string.IsNullOrWhiteSpace(algorithmClassName)) return null;
            foreach (var algorithm in algorithms)
            {
                var fullName = algorithm.GetType().FullName;
                if (string.Equals(fullName, algorithmClassName, StringComparison.OrdinalIgnoreCase))
                    return algorithm;
            }
            return null;
        }
    }
}
