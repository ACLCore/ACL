using ACLPlugins.Commands;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Foundation.Content.Commands
{
    [Command(Label = "删除模型", PermissionCode = "CMD.Core.Foundation.ContentTypes.Delete")]
    public sealed class DeleteContentTypeHandler : ICommandHandler
    {
        private readonly ContentDefinitionService _definitions;

        public DeleteContentTypeHandler(ContentDefinitionService definitions)
        {
            _definitions = definitions;
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            var payload = ContentDefinitionDialog.Parse<DeleteContentTypePayload>(payloadJson);
            if (string.IsNullOrWhiteSpace(payload.Name)) return CommandResult.Fail("模型编码不能为空。");
            await _definitions.RemoveTypeAsync(payload.Name);
            return CommandResult.Success("已完成");
        }

        private sealed class DeleteContentTypePayload
        {
            public string? Name { get; set; }
        }
    }
}
