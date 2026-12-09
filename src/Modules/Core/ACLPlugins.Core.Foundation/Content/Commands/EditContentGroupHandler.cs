using ACLPlugins.Commands;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Core.Foundation.Content.Models;
using ACLPlugins.Core.Foundation.Content.Pages;
using ACLPlugins.Security;
using Microsoft.FluentUI.AspNetCore.Components;

namespace ACLPlugins.Core.Foundation.Content.Commands
{
    [Command(Label = "修改分组", PermissionCode = "CMD.Core.Foundation.ContentTypes.EditGroup", RequiresBlazorCircuit = true)]
    public sealed class EditContentGroupHandler : ICommandHandler
    {
        private const string Ungrouped = "未分组";

        private readonly IDialogService _dialog;
        private readonly IContentDefinitionStore _store;

        public EditContentGroupHandler(IDialogService dialog, IContentDefinitionStore store)
        {
            _dialog = dialog;
            _store = store;
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            var payload = ContentDefinitionDialog.Parse<EditContentGroupPayload>(payloadJson);
            if (string.IsNullOrWhiteSpace(payload.Code))
                return CommandResult.Fail("分组编码不能为空。");

            var renamed = await ContentDefinitionDialog.ShowAsync<ContentGroupDialog, ContentGroupEditModel>(
                _dialog,
                new ContentGroupEditModel { Code = payload.Code, Name = payload.Name ?? "", ParentCode = payload.ParentCode },
                "重命名分组");
            if (renamed == null) return ContentDefinitionDialog.Cancelled();

            var next = renamed.Name.Trim();
            if (next.Length == 0 || next == Ungrouped)
                return CommandResult.Fail("分组名不能为空，也不能叫未分组。");
            if (next == (payload.Name ?? "").Trim()) return ContentDefinitionDialog.Cancelled();

            await _store.SaveGroupAsync(payload.Code, next, payload.ParentCode);
            return CommandResult.Success("已完成", refresh: true);
        }

        private sealed class EditContentGroupPayload
        {
            public string? Code { get; set; }
            public string? Name { get; set; }
            public string? ParentCode { get; set; }
        }
    }
}
