using CommunityToolkit.Maui;
using Duet.App.Pages;
using Duet.App.Services;
using Duet.App.ViewModels;
using Microsoft.Extensions.Logging;
using SQLitePCL;

namespace Duet.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        Batteries_V2.Init();
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                fonts.AddFont("Manrope-Regular.ttf", "Manrope");
                fonts.AddFont("Manrope-Bold.ttf", "Manrope");
                fonts.AddFont("Manrope-Semibold.ttf", "ManropeSemibold");
                fonts.AddFont("Manrope-Bold.ttf", "ManropeBold");
            });

#if ANDROID
        DuetAndroidStyles.Configure();
#endif

        builder.Services.AddSingleton<SessionStore>();
        builder.Services.AddSingleton<OutboxService>();
        builder.Services.AddSingleton<ApiClient>();
        builder.Services.AddSingleton<DuetApi>();
        builder.Services.AddSingleton<MediaCacheService>();
        builder.Services.AddSingleton<LocalCache>();
        builder.Services.AddSingleton<SyncService>();
        builder.Services.AddSingleton<RealtimeService>();
#if ANDROID
        builder.Services.AddSingleton<INotificationService, Duet.App.Platforms.Android.Services.AndroidNotificationService>();
#else
        builder.Services.AddSingleton<INotificationService, NoOpNotificationService>();
#endif

        builder.Services.AddTransient<LoginViewModel>();
        builder.Services.AddTransient<ChatViewModel>();
        builder.Services.AddTransient<CoupleFeaturesViewModel>();
        builder.Services.AddTransient<TasksViewModel>();
        builder.Services.AddTransient<TaskEditViewModel>();
        builder.Services.AddTransient<CalendarViewModel>();
        builder.Services.AddTransient<EventEditViewModel>();
        builder.Services.AddTransient<SettingsViewModel>();
        builder.Services.AddTransient<BudgetViewModel>();

        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<ChatPage>();
        builder.Services.AddTransient<CoupleFeaturesPage>();
        builder.Services.AddTransient<TasksPage>();
        builder.Services.AddTransient<TaskEditPage>();
        builder.Services.AddTransient<CalendarPage>();
        builder.Services.AddTransient<EventEditPage>();
        builder.Services.AddTransient<SettingsPage>();
        builder.Services.AddTransient<BudgetPage>();
        builder.Services.AddSingleton<AppShell>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
