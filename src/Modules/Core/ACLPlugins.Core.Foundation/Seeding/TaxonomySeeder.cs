using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Core.Foundation.Taxonomy.Services;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Core.Foundation.Seeding
{
    /// <summary>
    /// 从插件 <c>config.json</c> 的 <c>taxonomy.seed</c> 初始化层级分类与节点树。
    /// 已存在同编码层级分类则跳过（不覆盖管理员改动）。
    /// </summary>
    public static class TaxonomySeeder
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        public static async Task SeedFromConfigAsync(IServiceProvider serviceProvider, string? pluginDirectory)
        {
            var entries = LoadSeedEntries(pluginDirectory);
            if (entries.Count == 0) return;
            await SeedAsync(serviceProvider, entries);
        }

        public static IReadOnlyList<TaxonomySeedEntry> LoadSeedEntries(string? pluginDirectory)
        {
            if (string.IsNullOrWhiteSpace(pluginDirectory)) return Array.Empty<TaxonomySeedEntry>();
            var path = Path.Combine(pluginDirectory, "config.json");
            if (!File.Exists(path)) return Array.Empty<TaxonomySeedEntry>();

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (!doc.RootElement.TryGetProperty("taxonomy", out var taxonomy)
                    && !TryGetPropertyIgnoreCase(doc.RootElement, "taxonomy", out taxonomy))
                    return Array.Empty<TaxonomySeedEntry>();

                var options = taxonomy.Deserialize<TaxonomySeedOptions>(JsonOptions);
                return options?.Seed?
                    .Where(e => !string.IsNullOrWhiteSpace(e.Code) && !string.IsNullOrWhiteSpace(e.Name))
                    .ToList()
                    ?? (IReadOnlyList<TaxonomySeedEntry>)Array.Empty<TaxonomySeedEntry>();
            }
            catch
            {
                return Array.Empty<TaxonomySeedEntry>();
            }
        }

        public static async Task SeedAsync(IServiceProvider serviceProvider, IReadOnlyList<TaxonomySeedEntry> entries)
        {
            if (entries == null || entries.Count == 0) return;

            using var scope = serviceProvider.CreateScope();
            var sp = scope.ServiceProvider;
            var logger = sp.GetService<ILoggerFactory>()?.CreateLogger("Foundation.TaxonomySeeder");
            var taxonomies = sp.GetRequiredService<IRepository<ACL.SharedEntities.Taxonomy>>();
            var terms = sp.GetRequiredService<IRepository<TaxonomyTerm>>();

            foreach (var entry in entries)
            {
                try
                {
                    await SeedOneAsync(entry, taxonomies, terms, logger);
                }
                catch (Exception ex)
                {
                    logger?.LogWarning(ex, "Failed to seed taxonomy {Code}.", entry.Code);
                }
            }
        }

        private static async Task SeedOneAsync(
            TaxonomySeedEntry entry,
            IRepository<ACL.SharedEntities.Taxonomy> taxonomies,
            IRepository<TaxonomyTerm> terms,
            ILogger? logger)
        {
            var code = entry.Code.Trim();
            var existing = await taxonomies.GetListAsync(t => t.Code == code);
            if (existing.Count > 0)
            {
                logger?.LogInformation("Taxonomy {Code} already exists, skip seed.", code);
                return;
            }

            var taxonomy = new ACL.SharedEntities.Taxonomy
            {
                Id = EntityRuntime.NextLongId(),
                Code = code,
                Name = entry.Name.Trim(),
                Description = entry.Description,
                SortOrder = entry.SortOrder,
                IsEnabled = true
            };
            await taxonomies.InsertAsync(taxonomy);

            var built = new List<TaxonomyTerm>();
            BuildTerms(entry.Terms, taxonomy.Id, parentId: 0, parentPath: "/", level: 1, sortBase: 0, built);
            if (built.Count > 0)
                await terms.InsertManyAsync(built);

            logger?.LogInformation("Seeded taxonomy {Code} with {Count} terms.", code, built.Count);
        }

        private static void BuildTerms(
            IReadOnlyList<TaxonomyTermSeedEntry>? nodes,
            long taxonomyId,
            long parentId,
            string parentPath,
            int level,
            int sortBase,
            List<TaxonomyTerm> sink)
        {
            if (nodes == null || nodes.Count == 0) return;

            var sort = sortBase;
            foreach (var node in nodes)
            {
                if (string.IsNullOrWhiteSpace(node.Code) || string.IsNullOrWhiteSpace(node.Name))
                    continue;

                sort += 10;
                var id = EntityRuntime.NextLongId();
                var idPath = parentId <= 0 ? $"/{id}/" : $"{parentPath}{id}/";
                var hasChildren = node.Children is { Count: > 0 };
                var term = new TaxonomyTerm
                {
                    Id = id,
                    TaxonomyId = taxonomyId,
                    Code = node.Code.Trim(),
                    Name = node.Name.Trim(),
                    Description = node.Description,
                    ParentId = parentId,
                    Level = level,
                    IdPath = idPath,
                    IsLeaf = !hasChildren,
                    SortOrder = node.SortOrder != 0 ? node.SortOrder : sort,
                    IsEnabled = true
                };
                sink.Add(term);

                if (hasChildren)
                    BuildTerms(node.Children, taxonomyId, id, idPath, level + 1, 0, sink);
            }
        }

        private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
            value = default;
            return false;
        }
    }
}
