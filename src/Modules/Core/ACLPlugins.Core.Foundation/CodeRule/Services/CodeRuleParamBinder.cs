using System;
using System.Collections.Generic;
using System.Linq;
using ACL.SharedEntities;
using ACLPlugins.Core.CodeRule;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Core.Foundation.CodeRule.Services
{
    /// <summary>把各算法实现自己声明的 <see cref="ICodeRuleAlgorithm.GetParameterSpecs"/> 挂到明细行上。</summary>
    public static class CodeRuleParamBinder
    {
        public static void Attach(IEnumerable<CodeRuleDetail>? details, IServiceProvider sp)
        {
            if (details == null) return;
            var algorithms = sp.GetService<ICodeRuleAlgorithmCatalog>()?.GetAll()
                ?? Array.Empty<ICodeRuleAlgorithm>();
            var map = CodeRuleParamSpecLookup.Index(algorithms);
            var availableTransforms = CodeSegmentTransforms.Describe(
                sp.GetService<ICodeSegmentTransformCatalog>()?.GetAll()
                ?? Array.Empty<ICodeSegmentTransform>());
            foreach (var detail in details)
            {
                var algorithm = CodeRuleAlgorithms.Find(algorithms, detail.AlgorithmClassName);
                detail.ParamSpecs = CodeRuleParamSpecLookup.Resolve(map, detail.AlgorithmClassName);
                detail.AlgorithmName = algorithm?.Name;
                if (algorithm != null)
                {
                    detail.SegmentKind = algorithm.SegmentKind;
                    detail.AlgorithmRole = algorithm.Role;
                }
                detail.AvailableTransforms = availableTransforms;
                detail.HydrateUiFromParameters();
            }
        }
    }
}
