using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Core.Foundation.Seeding
{
    internal static class SeedTable
    {
        public static async Task RunAsync(IServiceProvider services, Type[] writtenTables, Func<IServiceProvider, Task> seed)
        {
            using (var scope = services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
                foreach (var type in writtenTables)
                {
                    var table = db.EntityMaintenance.GetTableName(type);
                    if (!db.DbMaintenance.IsAnyTable(table, false))
                        throw new InvalidOperationException(
                            $"Startup seed failed: table '{table}' does not exist. Create the schema (startup.initTables or migration) before starting.");
                }
            }
            await seed(services);
        }

        /// <summary>种子对一张表的写入；失败时异常里带这张表的表名和原因。</summary>
        public static async Task WriteAsync<TEntity>(ISqlSugarClient db, Func<Task> write)
        {
            try
            {
                await write();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Startup seed failed for table '{db.EntityMaintenance.GetTableName<TEntity>()}': {ex.GetBaseException().Message}", ex);
            }
        }
    }
}
