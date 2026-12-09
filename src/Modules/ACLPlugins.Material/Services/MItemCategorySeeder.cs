using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ACLPlugins.Material.Services
{
    public static class MItemCategorySeeder
    {
        public static async Task SeedIfEmptyAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();
            var sp = scope.ServiceProvider;
            var logger = sp.GetService<ILoggerFactory>()?.CreateLogger("Material.MItemCategorySeeder");

            try
            {
                var repo = sp.GetRequiredService<IRepository<MItemCategory>>();
                var existing = await repo.GetListAsync();
                if (existing != null && existing.Count > 0)
                {
                    await CategoryTreeRules.BackfillAsync(repo);
                    logger?.LogInformation("MAT_MITEM_CATEGORY already has {Count} rows, backfill tree fields.", existing.Count);
                    return;
                }

                MItemCategory Node(string code, string name, MItemType? type, long parentId, int sort)
                {
                    var id = EntityRuntime.NextLongId();
                    return new MItemCategory
                    {
                        Id = id,
                        Code = code,
                        Name = name,
                        ItemType = type,
                        ParentId = parentId,
                        SortOrder = sort,
                        IsEnabled = true,
                        IsLeaf = true,
                        Level = 1,
                        IdPath = $"/{id}/"
                    };
                }

                var raw = Node("RAW", "原材料", MItemType.Raw, 0, 10);
                var board = Node("RAW-BOARD", "板材", MItemType.Raw, raw.Id, 10);
                var ccl = Node("RAW-CCL", "覆铜板", MItemType.Raw, board.Id, 10);
                var aux = Node("RAW-AUX", "辅料", MItemType.Raw, raw.Id, 20);
                var pkg = Node("PKG", "包材", MItemType.Raw, 0, 20);
                var sf = Node("SF", "半成品", MItemType.SemiFinished, 0, 30);
                var fg = Node("FG", "成品", MItemType.Product, 0, 40);

                raw.IsLeaf = false;
                raw.Level = 1;
                raw.IdPath = $"/{raw.Id}/";
                board.IsLeaf = false;
                board.Level = 2;
                board.IdPath = $"{raw.IdPath}{board.Id}/";
                ccl.Level = 3;
                ccl.IdPath = $"{board.IdPath}{ccl.Id}/";
                aux.Level = 2;
                aux.IdPath = $"{raw.IdPath}{aux.Id}/";
                pkg.Level = 1;
                pkg.IdPath = $"/{pkg.Id}/";
                sf.Level = 1;
                sf.IdPath = $"/{sf.Id}/";
                fg.Level = 1;
                fg.IdPath = $"/{fg.Id}/";

                await repo.InsertManyAsync(new List<MItemCategory> { raw, board, ccl, aux, pkg, sf, fg });
                logger?.LogInformation("Seeded material category tree.");
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Failed to seed MAT_MITEM_CATEGORY. Ensure initTables=true and tables exist.");
            }
        }
    }
}
