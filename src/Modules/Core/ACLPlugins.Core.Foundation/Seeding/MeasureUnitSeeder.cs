using System;
using System.Threading.Tasks;
using ACL.SharedEntities;
using ACLPlugins.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;

namespace ACLPlugins.Core.Foundation.Seeding
{
    /// <summary>
    /// 启动时若计量单位表为空（软删行也算非空）则写入常用单位。
    /// </summary>
    public static class MeasureUnitSeeder
    {
        public static async Task SeedIfEmptyAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();
            var sp = scope.ServiceProvider;
            var logger = sp.GetService<ILoggerFactory>()?.CreateLogger("Foundation.MeasureUnitSeeder");

            // 判空只取一行（AnyAsync）。种子看的是所有组织，用显式系统会话，不用 ClearFilter 绕过组织过滤（I17 护栏）
            var db = sp.GetRequiredService<ISqlSugarClient>();
            bool any;
            using (ACLPlugins.Security.DataAuthContext.LoadAll("启动种子：判断计量单位表是否为空，要看所有组织"))
                any = await db.Queryable<MeasureUnit>().ClearFilter<ISoftDelete>().AnyAsync();
            if (any)
            {
                logger?.LogInformation("Fnd_MeasureUnit already has rows, skip seed.");
                return;
            }

            var repo = sp.GetRequiredService<IRepository<MeasureUnit>>();
            var units = MeasureUnitSeedData.CreateDefaultUnits();
            await Seeding.SeedTable.WriteAsync<MeasureUnit>(db, () => repo.InsertManyAsync(units));
            logger?.LogInformation("Seeded {Count} measure unit rows.", units.Count);
        }
    }
}
