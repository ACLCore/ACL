using System.Collections.Generic;

namespace ACLPlugins.Core.Foundation.Taxonomy.Services
{
    /// <summary>Foundation <c>config.json</c> 的 <c>taxonomy.seed</c> 段。</summary>
    public sealed class TaxonomySeedOptions
    {
        public List<TaxonomySeedEntry> Seed { get; set; } = new();
    }

    public sealed class TaxonomySeedEntry
    {
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string? Description { get; set; }
        public int SortOrder { get; set; }
        public List<TaxonomyTermSeedEntry> Terms { get; set; } = new();
    }

    public sealed class TaxonomyTermSeedEntry
    {
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string? Description { get; set; }
        public int SortOrder { get; set; }
        public List<TaxonomyTermSeedEntry> Children { get; set; } = new();
    }
}
