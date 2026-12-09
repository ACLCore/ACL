using System.Text.Json;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Json;
using ACLPlugins.Commands;
using ACLPlugins.Core.Foundation.Content.Models;
using Microsoft.FluentUI.AspNetCore.Components;

namespace ACLPlugins.Core.Foundation.Content.Commands
{
    internal static class ContentDefinitionDialog
    {
        public static T Parse<T>(string payloadJson) where T : class, new()
        {
            if (string.IsNullOrWhiteSpace(payloadJson)) return new T();
            return JsonSerializer.Deserialize<T>(payloadJson, AclJsonDefaults.Options) ?? new T();
        }

        public static async Task<T?> ShowAsync<TDialog, T>(IDialogService dialog, T model, string title)
            where TDialog : Microsoft.AspNetCore.Components.ComponentBase
            where T : class
        {
            var result = await dialog.ShowDialogAsync<TDialog>(options =>
            {
                options.Header.Title = title;
                options.Header.CloseAction.Visible = true;
                options.Header.CloseAction.Title = "关闭";
                options.Footer.PrimaryAction.Label = "确定";
                options.Footer.SecondaryAction.Label = "取消";
                options.Width = "620px";
                options.Modal = true;
                options.Parameters = new Dictionary<string, object?>
                {
                    { "Content", model }
                };
            });
            if (result.Cancelled) return null;
            return result.Value as T ?? model;
        }

        public static CommandResult Cancelled() => CommandResult.Ok(new { cancelled = true });
    }
}
