using ACLPlugins.Commands;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Core.Foundation.Content.Models;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Foundation.Content.Commands
{
    [Command(Label = "新增字段", PermissionCode = "CMD.Core.Foundation.ContentTypes.AddField")]
    public sealed class AddContentFieldHandler : ICommandHandler
    {
        private readonly ContentDefinitionService _definitions;
        private readonly IContentDefinitionManager _manager;

        public AddContentFieldHandler(ContentDefinitionService definitions, IContentDefinitionManager manager)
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
            if (IsReserved(rawName))
                return CommandResult.Fail($"「{rawName}」为系统内置保留字段，无需重复添加。");

            var types = _definitions.GetFieldTypeNames().ToList();
            var fieldType = string.IsNullOrWhiteSpace(payload.FieldType) ? types.FirstOrDefault() ?? "TextField" : payload.FieldType.Trim();
            if (!types.Contains(fieldType, StringComparer.Ordinal))
                return CommandResult.Fail($"字段类型 [{fieldType}] 未登记。");

            var displayName = string.IsNullOrWhiteSpace(payload.DisplayName) ? rawName : payload.DisplayName.Trim();
            var model = new ContentFieldEditModel
            {
                IsNew = true,
                PartName = partName,
                Name = rawName,
                DisplayName = displayName,
                FieldType = fieldType,
                Required = payload.Required,
                DefaultValue = payload.DefaultValue,
                Hint = payload.Description
            };
            await ContentFieldEdit.AddAsync(_definitions, partName, model);
            await ContentFieldEdit.DescribeAsync(_definitions, _manager, partName, ContentDefinitionService.ToSafeName(rawName), model, payload.Description);
            return CommandResult.Ok(new { name = ContentDefinitionService.ToSafeName(rawName) });
        }

        private static bool IsReserved(string name)
            => name.Equals("Code", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Name", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Id", StringComparison.OrdinalIgnoreCase)
                || name.Equals("OrgId", StringComparison.OrdinalIgnoreCase)
                || name.Equals("EnterpriseId", StringComparison.OrdinalIgnoreCase);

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
