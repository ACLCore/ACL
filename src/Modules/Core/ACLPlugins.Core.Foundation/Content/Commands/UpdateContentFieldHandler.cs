using ACLPlugins.Commands;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Core.Foundation.Content.Models;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Foundation.Content.Commands
{
    [Command(Label = "修改字段", PermissionCode = "CMD.Core.Foundation.ContentTypes.EditField")]
    public sealed class UpdateContentFieldHandler : ICommandHandler
    {
        private readonly ContentDefinitionService _definitions;
        private readonly IContentDefinitionManager _manager;

        public UpdateContentFieldHandler(ContentDefinitionService definitions, IContentDefinitionManager manager)
        {
            _definitions = definitions;
            _manager = manager;
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            var payload = ContentDefinitionDialog.Parse<ContentFieldSavePayload>(payloadJson);
            var partName = (payload.PartName ?? "").Trim();
            var rawName = (payload.Name ?? "").Trim();
            if (partName.Length == 0) return CommandResult.Fail("没有可添加字段的模型。");
            if (rawName.Length == 0) return CommandResult.Fail("字段编码不能为空。");

            var part = await _manager.LoadPartDefinitionAsync(partName);
            var field = part?.Fields.FirstOrDefault(f => f.Name == rawName);
            if (field == null) return CommandResult.Fail($"字段 [{rawName}] 不存在。");

            var types = _definitions.GetFieldTypeNames().ToList();
            var displayName = string.IsNullOrWhiteSpace(payload.DisplayName) ? rawName : payload.DisplayName.Trim();
            var model = ContentFieldEdit.From(field, types);
            model.DisplayName = displayName;
            model.Required = payload.Required;
            model.DefaultValue = payload.DefaultValue;
            model.Hint = payload.Description;
            await ContentFieldEdit.DescribeAsync(_definitions, _manager, partName, field.Name, model, payload.Description);
            return CommandResult.Ok(new { name = ContentDefinitionService.ToSafeName(rawName) });
        }

        private sealed class ContentFieldSavePayload
        {
            public string? PartName { get; set; }
            public string? Name { get; set; }
            public string? DisplayName { get; set; }
            public string? FieldType { get; set; }
            public bool Required { get; set; }
            public string? DefaultValue { get; set; }
            public string? Description { get; set; }
        }
    }
}
