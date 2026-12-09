using ACLPlugins.Content;
using ACLPlugins.Content.Fields;
using ACLPlugins.Content.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace ACLPlugins.Content.Tests;

internal static class SpeakerLab
{
    public static async Task<IContentManager> OpenAsync(IServiceProvider services)
    {
        var definitions = services.GetRequiredService<IContentDefinitionManager>();
        await definitions.AlterPartDefinitionAsync("Speaker", part => part
            .WithField<NumericField>("Port", field => field.WithDisplayName("端口").Filterable())
            .WithField<TextField>("Site", field => field.WithDisplayName("车间").Filterable())
            .WithField<TextField>("Note", field => field.WithDisplayName("备注"))
            .WithField<BooleanField>("Online", field => field.WithDisplayName("在线").Filterable())
            .WithField<DateTimeField>("Seen", field => field.WithDisplayName("看到").Filterable())
            .WithField<ContentPickerField>("Refs", field => field.WithDisplayName("引用").Filterable()));
        await definitions.AlterTypeDefinitionAsync("Speaker", type => type
            .DisplayedAs("音柱")
            .Creatable()
            .Listable()
            .WithPart("Speaker"));
        return services.GetRequiredService<IContentManager>();
    }

    public static async Task SaveAsync(
        IContentManager content,
        string code,
        decimal port,
        string site,
        bool online,
        DateTime seen,
        string[] refs,
        string note = "内部备注")
    {
        var item = await content.NewAsync("Speaker");
        item.Code = code;
        item.Name = code;
        item.Alter<ContentPart>("Speaker", part =>
        {
            part.Alter<NumericField>("Port", field => field.Value = port);
            part.Alter<TextField>("Site", field => field.Text = site);
            part.Alter<TextField>("Note", field => field.Text = note);
            part.Alter<BooleanField>("Online", field => field.Value = online);
            part.Alter<DateTimeField>("Seen", field => field.Value = seen);
            part.Alter<ContentPickerField>("Refs", field => field.Codes = refs);
        });
        await content.CreateAsync(item);
    }
}
