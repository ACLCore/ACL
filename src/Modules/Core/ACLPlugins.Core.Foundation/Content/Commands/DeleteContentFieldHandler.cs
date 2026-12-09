using ACLPlugins.Commands;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Foundation.Content.Commands
{
    [Command(Label = "删除字段", PermissionCode = "CMD.Core.Foundation.ContentTypes.DeleteField")]
    public sealed class DeleteContentFieldHandler : ICommandHandler
    {
        private readonly ContentDefinitionService _definitions;

        public DeleteContentFieldHandler(ContentDefinitionService definitions)
        {
            _definitions = definitions;
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            var payload = ContentDefinitionDialog.Parse<DeleteContentFieldPayload>(payloadJson);
            if (string.IsNullOrWhiteSpace(payload.PartName) || string.IsNullOrWhiteSpace(payload.FieldName))
                return CommandResult.Fail("字段不能为空。");
            if (payload.FieldName.Equals("Code", StringComparison.OrdinalIgnoreCase))
                return CommandResult.Fail("「Code (编码)」为系统核心主键基础字段，不允许删除。");
            await _definitions.RemoveFieldFromPartAsync(payload.FieldName, payload.PartName);
            return CommandResult.Success("已完成");
        }

        private sealed class DeleteContentFieldPayload
        {
            public string? PartName { get; set; }
            public string? FieldName { get; set; }
        }
    }
}
