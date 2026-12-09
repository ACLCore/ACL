using System;
using System.Threading.Tasks;

namespace ACLPlugins.UI.Definition.Services
{
    public interface IAppNotificationService
    {
        void ShowSuccess(string message);
        void ShowError(string message, Exception? ex = null);
        void ShowWarning(string message);
        void ShowInfo(string message);

        Task<bool> ConfirmAsync(string title, string message);
        Task ShowMessageAsync(string message, string title = "Information");
        Task ShowMessageBoxAsync(string message, string title, string intent = "info");
        void ShowMessageBar(string message, string intent = "info");
    }
}