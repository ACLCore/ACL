using System.Collections.Generic;
using System.Linq;
using ACLPlugins.Core.CodeRule;

namespace ACLPlugins.Core.Foundation.CodeRule.Services
{
    public sealed class CodeSegmentTransformCatalog : ICodeSegmentTransformCatalog
    {
        private readonly IEnumerable<ICodeSegmentTransform> _transforms;

        public CodeSegmentTransformCatalog(IEnumerable<ICodeSegmentTransform> transforms)
        {
            _transforms = transforms;
        }

        public IReadOnlyList<ICodeSegmentTransform> GetAll() =>
            _transforms
                .GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
    }
}
