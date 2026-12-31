using System.Windows;
using PakistanRouteOptimization.UI.Models;
using PakistanRouteOptimization.UI.Views.Dialogs;

namespace PakistanRouteOptimization.UI.Services;

public sealed class DialogService : IDialogService
{
    public event EventHandler<ToastNotificationArgs>? ToastRequested;

    public void ShowToast(string title, string message, NotificationKind kind = NotificationKind.Info)
    {
        ToastRequested?.Invoke(this, new ToastNotificationArgs
        {
            Title = title,
            Message = message,
            Kind = kind
        });
    }

    public bool Confirm(string title, string message, string confirmText = "Confirm", string cancelText = "Cancel")
    {
        var dlg = new ConfirmDialog(title, message, confirmText, cancelText)
        {
            Owner = Application.Current?.MainWindow
        };
        return dlg.ShowDialog() == true;
    }

    public void ShowInfoModal(string title, string message)
    {
        var dlg = new ConfirmDialog(title, message, "OK", string.Empty, infoOnly: true)
        {
            Owner = Application.Current?.MainWindow
        };
        dlg.ShowDialog();
    }
}
