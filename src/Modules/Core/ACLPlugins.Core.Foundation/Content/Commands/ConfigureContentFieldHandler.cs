using System.Text.Json.Nodes;
using ACLPlugins.Commands;
using ACLPlugins.Content.Metadata;
using ACLPlugins.Core.Content.Metadata;
using ACLPlugins.Core.Foundation.Content.Models;
using ACLPlugins.Core.Foundation.Content.Pages;
using ACLPlugins.Security;
using Microsoft.FluentUI.AspNetCore.Components;

namespace ACLPlugins.Core.Foundation.Content.Commands
{
    [Command(Label = "设置字段", PermissionCode = "CMD.Core.Foundation.ContentTypes.ConfigureField", RequiresBlazorCircuit = true)]
    public sealed class ConfigureContentFieldHandler : ICommandHandler
    {
        private readonly IDialogService _dialog;
        private readonly ContentDefinitionService _definitions;
        private readonly IContentDefinitionManager _manager;

        public ConfigureContentFieldHandler(
            IDialogService dialog,
            ContentDefinitionService definitions,
            IContentDefinitionManager manager)
        {
            _dialog = dialog;
            _definitions = definitions;
            _manager = manager;
        }

        public async Task<object?> HandleAsync(string payloadJson)
        {
            var payload = ContentDefinitionDialog.Parse<ConfigureContentFieldPayload>(payloadJson);
            var partName = string.IsNullOrWhiteSpace(payload.PartName) ? payload.TypeName : payload.PartName;
            if (string.IsNullOrWhiteSpace(partName) || string.IsNullOrWhiteSpace(payload.FieldName))
                return CommandResult.Fail("字段不能为空。");

            var types = _definitions.GetFieldTypeNames().ToList();
            var part = await _manager.LoadPartDefinitionAsync(partName);
            var field = part?.Fields.FirstOrDefault(f => f.Name == payload.FieldName);
            if (field == null) return CommandResult.Fail($"字段 [{payload.FieldName}] 不存在。");

            var model = ContentFieldEdit.From(field, types);
            var saved = await ContentDefinitionDialog.ShowAsync<ContentFieldDialog, ContentFieldEditModel>(
                _dialog, model, "设置字段");
            if (saved == null) return ContentDefinitionDialog.Cancelled();

            var existing = field.Settings.DeepClone().AsObject();
            await _definitions.AlterFieldAsync(partName, payload.FieldName, ContentFieldEdit.ToSettings(saved, existing));
            return CommandResult.Success("已完成", refresh: true);
        }

        private sealed class ConfigureContentFieldPayload
        {
            public string? TypeName { get; set; }
            public string? PartName { get; set; }
            public string? FieldName { get; set; }
        }
    }
}
