using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Content.Tests.MainReview;

public class RepeatedFilterNormalizationTests : IDisposable
{
    private const string Type = "RepeatFilterLab";
    private readonly ContentTestHost _host = new();
    public void Dispose() => _host.Dispose();

    private static async Task<IContentManager> SeedAsync(IServiceProvider sp)
    {
        var defs = sp.GetRequiredService<IContentDefinitionManager>();
        await defs.AlterPartDefinitionAsync(Type, part => part
            .WithField<NumericField>("Qty", f => f.Filterable())
            .WithField<TextField>("Tag", f => f.Filterable())
            .WithField<ContentPickerField>("Refs", f => f.Filterable()));
        await defs.AlterTypeDefinitionAsync(Type, t => t.DisplayedAs(Type).Creatable().Listable().WithPart(Type));
        var content = sp.GetRequiredService<IContentManager>();
        foreach (var (code, qty, tag, refs) in new[]
                 {
                     ("HIT", 1m, "ABC", new[] { "ref-a", "ref-b" }),
                     ("MISS", 2m, "XYZ", new[] { "ref-c" }),
                 })
        {
            var item = await content.NewAsync(Type);
            item.Code = code; item.Name = code;
            item.Alter<ContentPart>(Type, p =>
            {
                p.Alter<NumericField>("Qty", x => x.Value = qty);
                p.Alter<TextField>("Tag", x => x.Text = tag);
                p.Alter<ContentPickerField>("Refs", x => x.Codes = refs);
            });
            await content.CreateAsync(item);
        }
        return content;
    }

    private static ContentColumnFilter F(string field, string value) => new() { Field = field, Values = new[] { value } };

    private static async Task<string[]> CodesAsync(IContentManager content, params ContentColumnFilter[] filters)
    {
        var page = await content.ListPageAsync(Type, new ContentListQuery { Take = 100, Filters = filters });
        return page.Items.Select(i => i.Code).OrderBy(c => c, StringComparer.Ordinal).ToArray();
    }

    private async Task AssertAndMatchesAsync(ContentColumnFilter a, ContentColumnFilter b)
    {
        using var scope = _host.CreateScope();
        var content = await SeedAsync(scope.ServiceProvider);
        Assert.Equal(new[] { "HIT" }, await CodesAsync(content, a));
        Assert.Equal(new[] { "HIT" }, await CodesAsync(content, b));
        var both = await CodesAsync(content, a, b);
        Assert.True(both.SequenceEqual(new[] { "HIT" }),
            $"{a.Field}={a.Values[0]} 与 {b.Field}={b.Values[0]} 单独都命中 HIT，AND 起来应仍命中 HIT，实际 [{string.Join(",", both)}]" +
            "（MergeFilters 先按原文取交集、后做类型归一）");
    }

    [Fact]
    public Task Numeric_One_And_One_Point_Zero_Still_Match()
        => AssertAndMatchesAsync(F("Qty", "1"), F("Qty", "1.0"));

    [Fact]
    public Task Text_Index_Upper_And_Lower_Case_Still_Match()
        => AssertAndMatchesAsync(F("Tag", "ABC"), F("Tag", "abc"));

    [Fact]
    public Task Multi_Value_Picker_Contains_A_And_Contains_B_Still_Match()
        => AssertAndMatchesAsync(F("Refs", "ref-a"), F("Refs", "ref-b"));
}
