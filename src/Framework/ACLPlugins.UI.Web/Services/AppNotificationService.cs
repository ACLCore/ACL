using System;
using System.Threading.Tasks;
using ACLPlugins.Abstractions.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.FluentUI.AspNetCore.Components;
using Icons = Microsoft.FluentUI.AspNetCore.Components.Icons;

namespace ACLPlugins.UI.Definition.Services
{
    public class AppNotificationService : IAppNotificationService
    {
        private readonly INotificationService? _notificationService;
        private readonly IDialogService? _dialogService;
        private readonly IClientErrorMapper _errorMapper;
        private readonly ILogger _logger;

        public Action<string, string?>? OnToastDispatchedForTesting { get; set; }

        public AppNotificationService(
            INotificationService? notificationService,
            IDialogService? dialogService = null,
            IClientErrorMapper? errorMapper = null,
            ILogger<AppNotificationService>? logger = null)
        {
            _notificationService = notificationService;
            _dialogService = dialogService;
            _errorMapper = ACLPlugins.Abstractions.Routing.ClientErrorMappers.Required(errorMapper);
            _logger = logger ?? NullLogger<AppNotificationService>.Instance;
        }

        public void ShowSuccess(string message)
        {
            OnToastDispatchedForTesting?.Invoke(message, null);
            _ = _notificationService?.ShowSuccessToastAsync(title: message);
        }

        public void ShowError(string message, Exception? ex = null)
        {
            var errorTitle = ACLPlugins.Abstractions.Localization.UiText.T("错误");
            if (ex == null)
            {
                OnToastDispatchedForTesting?.Invoke(errorTitle, message);
                _ = _notificationService?.ShowErrorToastAsync(title: errorTitle, message: message);
                return;
            }
            var mapped = _errorMapper.Map(ex, new ClientErrorContext("AppNotification", message), _logger);
            var detail = mapped.Error?.Message ?? "服务器处理请求时出错。";
            var title = string.IsNullOrEmpty(message) ? errorTitle : message;
            OnToastDispatchedForTesting?.Invoke(title, detail);
            _ = _notificationService?.ShowErrorToastAsync(title: title, message: detail);
        }

        public void ShowWarning(string message)
        {
            _ = _notificationService?.ShowWarningToastAsync(title: message);
        }

        public void ShowInfo(string message)
        {
            _ = _notificationService?.ShowInfoToastAsync(title: message);
        }

        public async Task<bool> ConfirmAsync(string title, string message)
        {
            if (_dialogService == null) return true;
            var isDanger = (title != null && (title.Contains("删除") || title.Contains("清空") || title.Contains("移除") || title.Contains("注销"))) ||
                           (message != null && (message.Contains("删除") || message.Contains("清空") || message.Contains("移除") || message.Contains("注销")));

            var result = await _dialogService.ShowMessageBoxAsync(new MessageBoxOptions
            {
                Title = string.IsNullOrWhiteSpace(title) ? (isDanger ? "删除确认" : "操作确认") : title,
                Message = message,
                Icon = isDanger 
                    ? new Icons.Filled.Size24.Warning() 
                    : new Icons.Regular.Size24.QuestionCircle(),
                IconColor = isDanger ? Color.Warning : Color.Primary,
                PrimaryButton = "确定",
                SecondaryButton = "取消"
            });
            return !result.Cancelled;
        }

        public async Task ShowMessageAsync(string message, string title = "Information")
        {
            if (_dialogService != null)
            {
                await _dialogService.ShowInfoAsync(message, title);
            }
        }

        public async Task ShowMessageBoxAsync(string message, string title, string intent = "info")
        {
            if (_dialogService == null) return;
            switch (intent.ToLower())
            {
                case "success":
                    await _dialogService.ShowSuccessAsync(message, title);
                    break;
                case "error":
                    await _dialogService.ShowErrorAsync(message, title);
                    break;
                case "warning":
                    await _dialogService.ShowWarningAsync(message, title);
                    break;
                default:
                    await _dialogService.ShowInfoAsync(message, title);
                    break;
            }
        }

        public void ShowMessageBar(string message, string intent = "info")
        {
            if (_notificationService == null) return;
            var messageIntent = intent.ToLower() switch
            {
                "success" => MessageBarIntent.Success,
                "error" => MessageBarIntent.Error,
                "warning" => MessageBarIntent.Warning,
                _ => MessageBarIntent.Info
            };
            _ = _notificationService.ShowMessageBarAsync(options =>
            {
                options.Intent = messageIntent;
                options.Title = message;
                options.Lifetime = TimeSpan.FromSeconds(5);
            });
        }
    }
}
