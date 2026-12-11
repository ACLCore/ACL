using System.Linq;
using ACLPlugins.UI.Definition.ClientMetaModel;
using Xunit;

namespace ACLPlugins.PluginLoad.Tests;

public class ViewBuilderGroupEquivalenceTests
{
    private class SampleDoc
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
    }

    [Fact]
    public void GroupOverloads_ProduceIdenticalGroupAndFieldMetadata_RegardlessOfFluentCallOrder()
    {
        var viaConfig = new ViewBuilder<SampleDoc>();
        viaConfig.Group(
            "基础信息",
            cfg => cfg
                .Style(GroupStyle.Card)
                .Columns(3)
                .ColumnDefinitions("1fr", "2fr")
                .Collapsible(defaultCollapsed: true)
                .Description("单据主信息")
                .CustomClass("grp-card")
                .CustomStyle("padding:8px"),
            g => g.BindProperty(x => x.Code));

        var viaBuilder = new ViewBuilder<SampleDoc>();
        viaBuilder.Group(
            "基础信息",
            g =>
            {
                g.BindProperty(x => x.Code);
                g.Style(GroupStyle.Card)
                 .Columns(3)
                 .ColumnDefinitions("1fr", "2fr")
                 .Collapsible(defaultCollapsed: true)
                 .Description("单据主信息")
                 .CustomClass("grp-card")
                 .CustomStyle("padding:8px");
            });

        var expectedGroup = Assert.Single(viaConfig.Meta.Groups);
        var actualGroup = Assert.Single(viaBuilder.Meta.Groups);

        Assert.Equal(expectedGroup.Name, actualGroup.Name);
        Assert.Equal(expectedGroup.Style, actualGroup.Style);
        Assert.Equal(expectedGroup.FormColumns, actualGroup.FormColumns);
        Assert.Equal(expectedGroup.ColumnDefinitions, actualGroup.ColumnDefinitions);
        Assert.Equal(expectedGroup.Collapsible, actualGroup.Collapsible);
        Assert.Equal(expectedGroup.DefaultCollapsed, actualGroup.DefaultCollapsed);
        Assert.Equal(expectedGroup.Description, actualGroup.Description);
        Assert.Equal(expectedGroup.CustomClass, actualGroup.CustomClass);
        Assert.Equal(expectedGroup.CustomStyle, actualGroup.CustomStyle);

        var expectedProp = viaConfig.Meta.Properties.Single(p => p.PropertyName == nameof(SampleDoc.Code));
        var actualProp = viaBuilder.Meta.Properties.Single(p => p.PropertyName == nameof(SampleDoc.Code));

        Assert.Equal("基础信息", actualProp.Group);
        Assert.Equal(expectedProp.GroupStyle, actualProp.GroupStyle);
        Assert.Equal(GroupStyle.Card.ToString(), actualProp.GroupStyle);
    }

    [Fact]
    public void ReEnteringExistingGroup_WithoutExplicitStyle_PreservesConfiguredStyle()
    {
        var builder = new ViewBuilder<SampleDoc>();
        builder.Group("基础信息", g => g.Style(GroupStyle.Card).BindProperty(x => x.Code));

        // Re-entering the same group to append another property must not reset Card back to DefaultGroupStyle
        builder.Group("基础信息", g => g.BindProperty(x => x.Name));

        var group = Assert.Single(builder.Meta.Groups);
        Assert.Equal(GroupStyle.Card, group.Style);
        Assert.All(builder.Meta.Properties, p => Assert.Equal(GroupStyle.Card.ToString(), p.GroupStyle));
    }
}
