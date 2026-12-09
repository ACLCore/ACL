using System.Threading.Tasks;
using ACLPlugins.Core.Rbac.Models;
using Microsoft.FluentUI.AspNetCore.Components;

namespace ACLPlugins.Core.Rbac.Services
{
    public sealed class RbacCommandDialogHost : ICommandDialogHost
    {
        private readonly IDialogService _dialogService;

        public RbacCommandDialogHost(IDialogService dialogService)
        {
            _dialogService = dialogService;
        }

        public Task<CommandDialogResult> ShowGrantPermissionsAsync(
            GrantPermissionsDialogModel model,
            CommandDialogShowOptions options)
            => ShowAsync<GrantPermissionsDialog, GrantPermissionsDialogModel>(model, options);

        private async Task<CommandDialogResult> ShowAsync<TDialog, TData>(TData data, CommandDialogShowOptions options)
            where TDialog : Microsoft.AspNetCore.Components.ComponentBase
            where TData : class
        {
            var result = await _dialogService.ShowDialogAsync<TDialog>(opt =>
            {
                opt.Header.Title = options.Title;
                opt.Header.CloseAction.Visible = true;
                opt.Header.CloseAction.Title = "关闭";
                opt.Footer.PrimaryAction.Label = options.PrimaryAction;
                opt.Footer.SecondaryAction.Label = options.SecondaryAction;
                opt.Width = options.Width;
                opt.Modal = options.Modal;
                opt.Parameters = new System.Collections.Generic.Dictionary<string, object?> { ["Content"] = data };
            });

            return new CommandDialogResult
            {
                Cancelled = result.Cancelled,
                Data = result.Value ?? data
            };
        }
    }
}
