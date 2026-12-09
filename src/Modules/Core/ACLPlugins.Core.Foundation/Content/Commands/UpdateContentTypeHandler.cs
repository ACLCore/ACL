using ACLPlugins.Commands;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Content.Settings;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Core.Foundation.Content.Models;
using ACLPlugins.Core.Foundation.Content.Services;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Foundation.Content.Commands
{
    [Command(Label = "修改模型", PermissionCode = "CMD.Core.Foundation.ContentTypes.Edit")]
    public sealed class UpdateContentTypeHandler : ICommandHandler
    {
        private readonly ContentDefinitionService _definitions;
        private readonly IContentDefinitionManager _manager;
        private readonly ContentDefinitionCatalog _catalog;

        public UpdateContentTypeHandler(
            ContentDefinitionService definitions,
            IContentDefinitionManager manager,
            ContentDefinitionCatalog catalog)
        {
            _definitions = definitions;
            _manager = manager;
            _catalog = catalog;
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            var payload = ContentDefinitionDialog.Parse<ContentTypeSavePayload>(payloadJson);
            var rawName = (payload.Name ?? "").Trim();
            if (rawName.Length == 0) return CommandResult.Fail("模型编码不能为空。");

            var options = await _catalog.GroupOptionsAsync();
            var group = options.FirstOrDefault(g => string.Equals(g.Key, payload.GroupKey ?? "", StringComparison.Ordinal));
            if (group == null) return CommandResult.Fail("所属目录不存在。");

            var existing = await _manager.LoadTypeDefinitionAsync(rawName);
            if (existing == null) return CommandResult.Fail($"模型 [{rawName}] 不存在。");

            var displayName = string.IsNullOrWhiteSpace(payload.DisplayName) ? rawName : payload.DisplayName.Trim();
            var settings = new ContentTypeSettings();
            ContentDefinitionService.ApplyAdminSettings(
                settings, group.Category, group.Group, payload.Creatable, payload.Listable, payload.Description);
            await _definitions.AlterTypeAsync(existing.Name, displayName, settings);
            return CommandResult.Ok(new { name = ContentDefinitionService.ToSafeName(rawName) });
        }

        private sealed class ContentTypeSavePayload
        {
            public string? Name { get; set; }
            public string? DisplayName { get; set; }
            public string? Description { get; set; }
            public bool Creatable { get; set; } = true;
            public bool Listable { get; set; } = true;
            public string? GroupKey { get; set; }
        }
    }
}
