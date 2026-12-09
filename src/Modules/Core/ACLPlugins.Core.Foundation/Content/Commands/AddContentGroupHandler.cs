using ACLPlugins.Commands;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Core.Foundation.Content.Models;
using ACLPlugins.Core.Foundation.Content.Pages;
using ACLPlugins.Core.Foundation.Content.Services;
using ACLPlugins.Security;
using Microsoft.FluentUI.AspNetCore.Components;

namespace ACLPlugins.Core.Foundation.Content.Commands
{
    [Command(Label = "新增分组", PermissionCode = "CMD.Core.Foundation.ContentTypes.AddGroup", RequiresBlazorCircuit = true)]
    public sealed class AddContentGroupHandler : ICommandHandler
    {
        private const string Ungrouped = "未分组";

        private readonly IDialogService _dialog;
        private readonly IContentDefinitionStore _store;
        private readonly ContentDefinitionCatalog _catalog;

        public AddContentGroupHandler(IDialogService dialog, IContentDefinitionStore store, ContentDefinitionCatalog catalog)
        {
            _dialog = dialog;
            _store = store;
            _catalog = catalog;
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            var payload = ContentDefinitionDialog.Parse<AddContentGroupPayload>(payloadJson);
            var model = new ContentGroupEditModel
            {
                IsNew = true,
                ParentCode = payload.ParentCode,
                AvailableParents = await _catalog.ParentGroupOptionsAsync()
            };
            var saved = await ContentDefinitionDialog.ShowAsync<ContentGroupDialog, ContentGroupEditModel>(
                _dialog, model, string.IsNullOrEmpty(payload.ParentCode) ? "新建分组" : "新建子分组");
            if (saved == null) return ContentDefinitionDialog.Cancelled();

            var code = saved.Code.Trim();
            var name = string.IsNullOrWhiteSpace(saved.Name) ? code : saved.Name.Trim();
            if (code.Length == 0 || name.Length == 0 || code == Ungrouped || name == Ungrouped)
                return CommandResult.Fail("分组编码和名称不能为空，也不能叫未分组。");
            if ((await _store.ListGroupsAsync()).Any(g => string.Equals(g.Code, code, StringComparison.Ordinal)))
                return CommandResult.Fail($"分组 [{code}] 已存在。");

            await _store.SaveGroupAsync(code, name, saved.ParentCode);
            return CommandResult.Success("已完成", refresh: true);
        }

        private sealed class AddContentGroupPayload
        {
            public string? ParentCode { get; set; }
        }
    }
}
