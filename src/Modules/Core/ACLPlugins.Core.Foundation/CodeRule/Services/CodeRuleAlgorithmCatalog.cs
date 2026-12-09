using System.Collections.Generic;
using System.Linq;
using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.CodeRule.Services
{
    public sealed class CodeRuleAlgorithmCatalog : ICodeRuleAlgorithmCatalog
    {
        private readonly IEnumerable<ICodeRuleAlgorithm> _algorithms;

        public CodeRuleAlgorithmCatalog(IEnumerable<ICodeRuleAlgorithm> algorithms)
        {
            _algorithms = algorithms;
        }

        public IReadOnlyList<ICodeRuleAlgorithm> GetAll() =>
            _algorithms
                .GroupBy(a => a.GetType().FullName ?? a.GetType().Name)
                .Select(g => g.First())
                .ToList();
    }
}
