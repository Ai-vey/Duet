using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Duet.App.Services;
using Microsoft.Maui.ApplicationModel;

namespace Duet.App;

[Activity(Theme = "@style/Duet.MainTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        var target = intent?.GetStringExtra("duet_target");
        if (target is null) return;
        MainThread.BeginInvokeOnMainThread(() => _ = UiGuard.NavigateAsync(target switch
        {
            "chat" => "//main/chat",
            "calendar" => "//main/calendar",
            "couple" => "couplefeatures",
            _ => "//main/tasks"
        }));
    }
}
