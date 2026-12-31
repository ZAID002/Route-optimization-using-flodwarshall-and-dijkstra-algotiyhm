using PakistanRouteOptimization.UI.Models;

namespace PakistanRouteOptimization.UI.Services;

public sealed class ToastNotificationArgs : EventArgs
{
    public string Title { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public NotificationKind Kind { get; init; } = NotificationKind.Info;
}

/// <summary>
/// Provides UI toast notifications and modal confirmations/info dialogs.
/// </summary>
public interface IDialogService
{
    event EventHandler<ToastNotificationArgs>? ToastRequested;

    void ShowToast(string title, string message, NotificationKind kind = NotificationKind.Info);
    bool Confirm(string title, string message, string confirmText = "Confirm", string cancelText = "Cancel");
    void ShowInfoModal(string title, string message);
}
