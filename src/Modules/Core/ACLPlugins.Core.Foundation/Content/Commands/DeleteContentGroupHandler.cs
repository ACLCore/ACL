using ACLPlugins.Commands;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Security;

namespace ACLPlugins.Core.Foundation.Content.Commands
{
    [Command(Label = "删除分组", PermissionCode = "CMD.Core.Foundation.ContentTypes.DeleteGroup")]
    public sealed class DeleteContentGroupHandler : ICommandHandler
    {
        private readonly IContentDefinitionStore _store;

        public DeleteContentGroupHandler(IContentDefinitionStore store)
        {
            _store = store;
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            var payload = ContentDefinitionDialog.Parse<DeleteContentGroupPayload>(payloadJson);
            if (string.IsNullOrWhiteSpace(payload.Code)) return CommandResult.Fail("分组编码不能为空。");
            await _store.DeleteGroupAsync(payload.Code);
            return CommandResult.Success("已完成");
        }

        private sealed class DeleteContentGroupPayload
        {
            public string? Code { get; set; }
        }
    }
}
