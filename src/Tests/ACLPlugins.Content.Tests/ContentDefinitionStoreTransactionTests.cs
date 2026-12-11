using ACL.SharedEntities;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Metadata.Records;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Core.Framework;
using ACLPlugins.Data;
using Microsoft.Data.Sqlite;
using SqlSugar;

namespace ACLPlugins.Content.Tests;

public class ContentDefinitionStoreTransactionTests : IDisposable
{
    private readonly string _dbFile = Path.Combine(Path.GetTempPath(), $"content_def_tx_{Guid.NewGuid():N}.sqlite");
    private readonly SqlSugarClient _db;
    private Action<string>? _sqlHook;

    public ContentDefinitionStoreTransactionTests()
    {
        EntityRuntime.IdGenerator ??= new SnowflakeIdGenerator(0);
        _db = new SqlSugarClient(ConnectionConfigFactory.Create("DefaultConnection", $"DataSource={_dbFile}", DbType.Sqlite));
        _db.CodeFirst.InitTables(
            typeof(ContentItemRecord),
            typeof(ContentCatalogRecord),
            typeof(ContentGroupRecord),
            typeof(ContentTypeRecord),
            typeof(ContentFieldRecord),
            typeof(ContentPartRecord),
            typeof(ContentTypePartRecord));
        _db.Aop.OnLogExecuting = (sql, _) => _sqlHook?.Invoke(sql);
    }

    public void Dispose()
    {
        _db.Dispose();
        SqliteConnection.ClearAllPools();
        try { File.Delete(_dbFile); } catch { }
    }

    private IContentDefinitionStore CreateStore(ISqlSugarClient? client = null)
    {
        var db = client ?? _db;
        return new DatabaseContentDefinitionStore(
            db,
            new SqlSugarRepository<ContentCatalogRecord>(db),
            new SqlSugarRepository<ContentGroupRecord>(db),
            new SqlSugarRepository<ContentTypeRecord>(db),
            new SqlSugarRepository<ContentFieldRecord>(db),
            new SqlSugarRepository<ContentPartRecord>(db),
            new SqlSugarRepository<ContentTypePartRecord>(db));
    }

    [Fact]
    public async Task SaveAsync_WhenMidSaveInsertThrows_RollsBackAndPreservesExistingDefinitions()
    {
        var store = CreateStore();
        var initial = await store.LoadAsync();
        initial.Record.ContentPartDefinitionRecords.Add(new ContentPartDefinitionRecord
        {
            Name = "Article",
            ContentPartFieldDefinitionRecords =
            {
                new ContentPartFieldDefinitionRecord { Name = "Title", FieldName = "TextField" }
            }
        });
        initial.Record.ContentTypeDefinitionRecords.Add(new ContentTypeDefinitionRecord
        {
            Name = "Article",
            DisplayName = "文章",
            ContentTypePartDefinitionRecords =
            {
                new ContentTypePartDefinitionRecord { Name = "Article", PartName = "Article" }
            }
        });
        await store.SaveAsync(initial);

        var second = await store.LoadAsync();
        second.Record.ContentTypeDefinitionRecords[0].DisplayName = "未提交的草稿名";
        second.Record.ContentTypeDefinitionRecords.Add(new ContentTypeDefinitionRecord
        {
            Name = "Notice",
            DisplayName = "公告"
        });

        // 在清空旧表之后、写回第一条 ContentTypeRecord 时模拟数据库写入异常
        _sqlHook = sql =>
        {
            if (sql.TrimStart().StartsWith("INSERT", StringComparison.OrdinalIgnoreCase) &&
                sql.Contains("CONTENT_TYPE", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Simulated mid-save failure");
            }
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(second));
        _sqlHook = null;

        var recovered = await store.LoadAsync();
        var article = Assert.Single(recovered.Record.ContentTypeDefinitionRecords);
        Assert.Equal("Article", article.Name);
        Assert.Equal("文章", article.DisplayName);
        var articlePart = Assert.Single(recovered.Record.ContentPartDefinitionRecords, p => p.Name == "Article");
        Assert.Single(articlePart.ContentPartFieldDefinitionRecords, f => f.Name == "Title");
    }
}
