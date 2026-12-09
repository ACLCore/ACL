using System.Threading.Tasks;
using ACLPlugins.Core.Rbac.Models;

namespace ACLPlugins.Core.Rbac.Services
{
    public sealed class CommandDialogShowOptions
    {
        public string Title { get; set; } = "";
        public string PrimaryAction { get; set; } = "确定";
        public string SecondaryAction { get; set; } = "取消";
        public string? Width { get; set; }
        public bool TrapFocus { get; set; }
        public bool Modal { get; set; } = true;
        public bool PreventDismissOnOverlayClick { get; set; } = true;
    }

    public sealed class CommandDialogResult
    {
        public bool Cancelled { get; init; }
        public object? Data { get; init; }
    }

    /// <summary>
    /// Blazor 命令弹窗宿主：插件命令经 Shell 打开 Host Fluent 弹窗（IDialogService 桥接）。
    /// </summary>
    public interface ICommandDialogHost
    {
        Task<CommandDialogResult> ShowGrantPermissionsAsync(
            GrantPermissionsDialogModel model,
            CommandDialogShowOptions options);
    }
}
