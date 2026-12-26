using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.App;
using AndroidX.Core.Content;
using Duet.App.Services;
using Duet.Shared.Contracts;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;

namespace Duet.App.Platforms.Android.Services;

/// <summary>
/// Системные уведомления Android: канал Duet, вибрация и звук, переход в приложение по нажатию.
/// Текст уведомления не содержит сообщений, названий событий и заметок объятий.
/// </summary>
public sealed class AndroidNotificationService : INotificationService
{
    private const string ChannelId = "duet_partner";
    private const int BaseNotificationId = 4200;
    private const int PermissionRequestCode = 4202;

    public Task InitializeAsync()
    {
        EnsureChannel();
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            var activity = Platform.CurrentActivity;
            // Активность ещё не готова — повторим при OnResume.
            if (activity is null) return Task.CompletedTask;
            const string postNotifications = "android.permission.POST_NOTIFICATIONS";
            if (ContextCompat.CheckSelfPermission(activity, postNotifications) != Permission.Granted)
                MainThread.BeginInvokeOnMainThread(() =>
                    ActivityCompat.RequestPermissions(activity, [postNotifications], PermissionRequestCode));
        }
        return Task.CompletedTask;
    }

    /// <summary>Канал создаётся заранее, иначе первое уведомление после старта может потеряться.</summary>
    private void EnsureChannel()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;
        try
        {
            var ctx = Platform.AppContext;
            var manager = (NotificationManager?)ctx.GetSystemService(Context.NotificationService);
            if (manager is null) return;
            var channel = new NotificationChannel(ChannelId, "Duet", NotificationImportance.Default)
            {
                Description = "Уведомления от партнёра"
            };
            channel.EnableVibration(true);
            manager.CreateNotificationChannel(channel);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Канал уведомлений: {ex}");
        }
    }

    public Task ShowPartnerAsync(string kind)
    {
        var (text, id, target) = kind switch
        {
            NotificationKinds.Message => ("Новое сообщение от партнёра", BaseNotificationId + 1, "chat"),
            NotificationKinds.Event => ("Новое событие в календаре", BaseNotificationId + 2, "calendar"),
            NotificationKinds.Hug => ("Партнёр отправил объятие", BaseNotificationId + 3, "couple"),
            _ => ("Новое в Duet", BaseNotificationId, "chat")
        };
        EnsureChannel();
        Show("Duet", text, id, target);
        return Task.CompletedTask;
    }

    private void Show(string title, string text, int notificationId, string target)
    {
        try
        {
            var ctx = Platform.AppContext;
            var manager = (NotificationManager?)ctx.GetSystemService(Context.NotificationService);
            if (manager is null) return;

            var intent = new Intent(ctx, typeof(MainActivity));
            intent.SetAction(Intent.ActionMain);
            intent.PutExtra("duet_target", target);
            intent.AddFlags(ActivityFlags.ClearTop | ActivityFlags.SingleTop);
            var flags = OperatingSystem.IsAndroidVersionAtLeast(23)
                ? PendingIntentFlags.UpdateCurrent | (PendingIntentFlags)0x04000000 // FLAG_IMMUTABLE
                : PendingIntentFlags.UpdateCurrent;
            var pending = PendingIntent.GetActivity(ctx, 0, intent, flags);

            var builder = new NotificationCompat.Builder(ctx, ChannelId);
            builder.SetSmallIcon(Resource.Drawable.ic_stat_duet);
            builder.SetContentTitle(title);
            builder.SetContentText(text);
            builder.SetStyle(new NotificationCompat.BigTextStyle().BigText(text));
            builder.SetAutoCancel(true);
            builder.SetPriority(NotificationCompat.PriorityDefault);
            builder.SetCategory(NotificationCompat.CategoryMessage);
            builder.SetContentIntent(pending);
            var notification = builder.Build();
            if (notification is not null) manager.Notify(notificationId, notification);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Уведомление: {ex}");
        }
    }
}
