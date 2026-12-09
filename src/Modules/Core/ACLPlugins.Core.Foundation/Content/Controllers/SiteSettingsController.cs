using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Json;
using ACLPlugins.Abstractions.Routing;
using ACLPlugins.Content;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Handlers;
using ACLPlugins.Content.Settings;
using ACLPlugins.Core.Content.Handlers;
using ACLPlugins.Core.Content.Ui;
using ACLPlugins.Security;
using ACLPlugins.UI.Definition.ClientMetaModel;

namespace ACLPlugins.Core.Foundation.Content.Controllers
{
    /// <summary>全局系统设置节的表单读写。只认模块用 AsSiteSettings 登记的节。</summary>
    [ApiRoute(BasePath = "/api/site-settings", Name = "SiteSettings", Description = "系统设置")]
    public class SiteSettingsController : ApiEndpoint
    {
        private ISiteSettingsService Settings => GetService<ISiteSettingsService>();

        [ApiFunction(Route = "/{section}", Method = "GET", Description = "读设置节", Permission = PermissionCodes.SiteSettingsView)]
        public async Task<ApiResponse<JsonObject>> Get(string section)
        {
            var meta = BuildMeta(section);
            if (meta == null) return Fail<JsonObject>($"设置节 [{section}] 未登记", "NotFound");

            var stored = await Settings.GetSectionAsync(section);
            return Ok(new JsonObject
            {
                ["section"] = section,
                ["ui"] = JsonSerializer.SerializeToNode(meta, AclJsonDefaults.Options),
                ["form"] = ContentFormMapper.ToForm(Wrap(section, stored), meta)
            });
        }

        [ApiFunction(Route = "/{section}", Method = "PUT", Description = "写设置节", Permission = PermissionCodes.SiteSettingsManage)]
        public async Task<ApiResponse<JsonObject>> Put(string section, JsonObject body)
        {
            var meta = BuildMeta(section);
            if (meta == null) return Fail<JsonObject>($"设置节 [{section}] 未登记", "NotFound");
            if (body?["form"] is not JsonObject form) return Fail<JsonObject>("请提交 form");

            var item = Wrap(section, await Settings.GetSectionAsync(section));
            ContentFormMapper.ApplyForm(item, meta, form);
            var json = item.Data[section] as JsonObject;

            var validation = new ContentValidateResult();
            ContentPartValidator.Validate(SectionType(section)!, section, json, validation);
            if (!validation.Succeeded)
                return ContentValidationResponse.Failed(validation);

            await Settings.UpdateSectionAsync(section, json);
            return await Get(section);
        }

        private Type? SectionType(string section)
            => GetService<ACLPlugins.Core.Content.ContentTypeActivators>().FindSiteSettingsType(section);

        private ContentUiMeta? BuildMeta(string section)
        {
            if (SectionType(section) == null) return null;

            var synthetic = new ContentTypeDefinition(
                section,
                section,
                new[] { new ContentTypePartDefinition(section, new ContentPartDefinition(section), null) },
                null);
            var meta = GetService<ContentUiMetaBuilder>().Build(synthetic);
            meta.UiConfig.DefaultGroupStyle = GroupStyle.Plain;
            return meta;
        }

        private static ContentItem Wrap(string section, JsonObject? sectionJson)
            => new(new JsonObject { [section] = sectionJson ?? new JsonObject() }) { ContentType = section };
    }
}
