using System.Diagnostics;
using ACL.SharedEntities;
using ACLPlugins.Content;
using ACLPlugins.Core.Content;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;

namespace ACLPlugins.Content.Tests;

/// <summary>
/// 灌一百万行内容（DataJson 里带端口），索引由 <see cref="IContentIndexRebuilder"/> 按产品规则回填。查询测试只读这一页。
/// 内容行用 SqlSugar 的 Fastest.BulkCopy，四个库同一条路径，10 万行一页。
/// </summary>
public static class MillionRowLab
{
    public const int RowCount = 1_000_000;
    public const string TypeName = "Speaker";
    private const int PageSize = 100_000;

    public static Task<long> SeedAsync(IServiceProvider services) => SeedAsync(services, RowCount);

    public static async Task<long> SeedAsync(IServiceProvider services, int rows)
    {
        await SpeakerLab.OpenAsync(services);
        var db = services.GetRequiredService<ISqlSugarClient>();
        db.Ado.CommandTimeOut = 600;
        if (db.CurrentConnectionConfig.DbType == DbType.MySql)
            db.Ado.ExecuteCommand("SET GLOBAL local_infile = 1");

        var watch = Stopwatch.StartNew();
        DropSecondaryIndexes(db);
        var stamp = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var offset = 0; offset < rows; offset += PageSize)
        {
            var count = Math.Min(PageSize, rows - offset);
            var items = new List<ContentItemRecord>(count);
            for (var i = 0; i < count; i++)
            {
                var index = offset + i;
                items.Add(new ContentItemRecord
                {
                    Id = index + 1L,
                    ETag = "1",
                    CreatedAt = stamp,
                    CreatedBy = "",
                    UpdatedAt = stamp,
                    UpdatedBy = "",
                    IsDeleted = false,
                    ContentType = TypeName,
                    Code = CodeFor(index),
                    Name = "音柱",
                    OrgId = "*",
                    EnterpriseId = "*",
                    DataJson = $"{{\"Port\":{8000 + index % 1000}}}"
                });
            }
            await db.Fastest<ContentItemRecord>().PageSize(PageSize).BulkCopyAsync(items);
        }

        ContentSchema.Ensure(db);
        await services.GetRequiredService<IContentIndexRebuilder>().RebuildAsync(TypeName, 20_000);
        return watch.ElapsedMilliseconds;
    }

    public static string CodeFor(int index) => $"SP{index:D7}";

    private static void DropSecondaryIndexes(ISqlSugarClient db)
    {
        switch (db.CurrentConnectionConfig.DbType)
        {
            case DbType.Sqlite:
                foreach (var name in db.Ado.SqlQuery<string>("SELECT name FROM sqlite_master WHERE type = 'index' AND sql IS NOT NULL AND tbl_name IN ('SYS_CONTENT_ITEM', 'SYS_CONTENT_VALUE')"))
                    db.Ado.ExecuteCommand($"DROP INDEX IF EXISTS \"{name}\"");
                break;
            case DbType.PostgreSQL:
                foreach (var name in db.Ado.SqlQuery<string>("""
                    SELECT indexname FROM pg_indexes
                    WHERE schemaname = 'public'
                      AND tablename IN ('sys_content_item', 'sys_content_value')
                      AND indexname NOT LIKE '%pkey'
                    """))
                    db.Ado.ExecuteCommand($"DROP INDEX IF EXISTS {name}");
                break;
            case DbType.SqlServer:
                var server = db.Ado.GetDataTable("""
                    SELECT t.name AS TableName, i.name AS IndexName
                    FROM sys.indexes i
                    JOIN sys.tables t ON i.object_id = t.object_id
                    WHERE t.name IN (N'SYS_CONTENT_ITEM', N'SYS_CONTENT_VALUE')
                      AND i.is_primary_key = 0 AND i.name IS NOT NULL
                    """);
                foreach (System.Data.DataRow row in server.Rows)
                    db.Ado.ExecuteCommand($"DROP INDEX [{row["IndexName"]}] ON [{row["TableName"]}]");
                break;
            case DbType.MySql:
                var mysql = db.Ado.GetDataTable("""
                    SELECT table_name AS TableName, index_name AS IndexName
                    FROM information_schema.statistics
                    WHERE table_schema = DATABASE()
                      AND table_name IN ('SYS_CONTENT_ITEM', 'SYS_CONTENT_VALUE')
                      AND index_name <> 'PRIMARY'
                    GROUP BY table_name, index_name
                    """);
                foreach (System.Data.DataRow row in mysql.Rows)
                    db.Ado.ExecuteCommand($"ALTER TABLE `{row["TableName"]}` DROP INDEX `{row["IndexName"]}`");
                break;
        }
    }
}
