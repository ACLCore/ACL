using System.Text.RegularExpressions;
using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Data;
using SqlSugar;
using Xunit;

namespace ACLPlugins.Content.Tests.Functional;

/// <summary>值行按差异写：改一个字段只写内容行 + 变了的值行；并发保存仍由 ETag 拒绝。</summary>
public abstract class DiffWriteCases(DbType kind) : ContentFunctionalTestsBase(kind)
{
    // Oracle Updateable 包成 Begin\nUPDATE ... End;，不能要求整段以 UPDATE 开头
    private static List<string> Writes(List<(string Sql, string[] Params)> log)
        => log.Where(l =>
        {
            var s = l.Sql.TrimStart();
            if (Regex.IsMatch(s, @"^\s*SELECT\b", RegexOptions.IgnoreCase)) return false;
            return Regex.IsMatch(s, @"\b(INSERT|DELETE|UPDATE|MERGE)\b", RegexOptions.IgnoreCase);
        }).Select(l => l.Sql).ToList();

    private static int Count(List<string> writes, string verb, string table)
        => writes.Count(w => Regex.IsMatch(w, @"\b" + verb + @"\b", RegexOptions.IgnoreCase) && w.Contains(table, StringComparison.OrdinalIgnoreCase));

    [SkippableFact]
    public async Task Changing_One_Field_Writes_Item_Row_And_Its_Index_Row_Only()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "D", f: "old", n: 1, refs: new[] { "a", "b", "c" });
        var before = ValueRows(item.Id);

        var loaded = (await content.GetByIdAsync(item.Id))!;
        loaded.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "new"));
        var writes = Writes(await CaptureAsync(() => content.UpdateAsync(loaded)));

        Assert.True(writes.Count == 2, string.Join("\n---\n", writes));
        Assert.Equal(1, Count(writes, "UPDATE", "SYS_CONTENT_ITEM"));
        Assert.Equal(1, Count(writes, "UPDATE", "SYS_CONTENT_IX_"));
        Assert.Contains("new", TextIndex(item.Id));
        Assert.DoesNotContain("old", TextIndex(item.Id));
        Assert.Equal(before, ValueRows(item.Id)); // 多值字段没变，值行一行不动
    }

    [SkippableFact]
    public async Task Removing_And_Adding_Multi_Values_Deletes_And_Inserts_Only_Those()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "D", f: "x", refs: new[] { "a", "b" });

        var loaded = (await content.GetByIdAsync(item.Id))!;
        loaded.Alter<ContentPart>(Type, p => p.Alter<ContentPickerField>("Refs", f => f.Codes = new[] { "a" }));
        var shrink = Writes(await CaptureAsync(() => content.UpdateAsync(loaded)));
        Assert.Equal(1, Count(shrink, "DELETE", ValueTable));
        Assert.Equal(0, Count(shrink, "INSERT", ValueTable) + Count(shrink, "UPDATE", ValueTable));

        loaded = (await content.GetByIdAsync(item.Id))!;
        loaded.Alter<ContentPart>(Type, p => p.Alter<ContentPickerField>("Refs", f => f.Codes = new[] { "a", "z" }));
        var grow = Writes(await CaptureAsync(() => content.UpdateAsync(loaded)));
        Assert.Equal(1, Count(grow, "INSERT", ValueTable));
        Assert.Equal(0, Count(grow, "DELETE", ValueTable) + Count(grow, "UPDATE", ValueTable));

        var page = await content.ListPageAsync(Type, new ContentListQuery { FilterField = "Refs", FilterValue = "z" });
        Assert.Equal(1, page.Total);
        Assert.Equal(0, (await content.ListPageAsync(Type, new ContentListQuery { FilterField = "Refs", FilterValue = "b" })).Total);
    }

    [SkippableFact]
    public async Task Concurrent_Save_Is_Rejected_By_ETag_And_Leaves_The_First_Writers_Index()
    {
        var content = await ContentAsync();
        var item = await SaveAsync(content, "D", f: "v0", n: 1);
        var a = (await content.GetByIdAsync(item.Id))!;
        var b = (await content.GetByIdAsync(item.Id))!;
        a.Alter<ContentPart>(Type, p => p.Alter<NumericField>("N", f => f.Value = 2));
        await content.UpdateAsync(a);
        b.Alter<ContentPart>(Type, p => p.Alter<TextField>("F", f => f.Text = "B"));
        await Assert.ThrowsAsync<OptimisticConcurrencyException>(() => content.UpdateAsync(b));
        Assert.Contains("v0", TextIndex(item.Id));
        Assert.DoesNotContain("b", TextIndex(item.Id));
        Assert.Equal(1, (await content.ListPageAsync(Type, new ContentListQuery { FilterField = "N", FilterValue = "2" })).Total);
    }

    private List<long> ValueRows(long itemId) => Db.Queryable<ACL.SharedEntities.ContentValueRecord>().Where(v => v.ItemId == itemId).Select(v => v.Id).ToList().OrderBy(i => i).ToList();
}

public class DiffWriteTests_Sqlite() : DiffWriteCases(DbType.Sqlite);
public class DiffWriteTests_SqlServer() : DiffWriteCases(DbType.SqlServer);
public class DiffWriteTests_MySql() : DiffWriteCases(DbType.MySql);
public class DiffWriteTests_PostgreSql() : DiffWriteCases(DbType.PostgreSQL);
public class DiffWriteTests_Oracle() : DiffWriteCases(DbType.Oracle);
