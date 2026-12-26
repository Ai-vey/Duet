namespace Duet.App.Services;

/// <summary>Применение темы приложения (system/light/dark).</summary>
public static class ThemeManager
{
    public static void Apply(string theme)
    {
        var requested = theme switch
        {
            "light" => AppTheme.Light,
            "dark" => AppTheme.Dark,
            _ => AppTheme.Unspecified
        };
        // Разрешаем «систему» явно, чтобы MAUI и нативные ресурсы Android
        // всегда использовали одну и ту же тему (в MIUI системный uiMode может расходиться).
        var resolved = requested == AppTheme.Unspecified
            ? (AppInfo.RequestedTheme == AppTheme.Dark ? AppTheme.Dark : AppTheme.Light)
            : requested;

        if (Application.Current is not null)
            Application.Current.UserAppTheme = resolved;

#if ANDROID
        var night = resolved == AppTheme.Dark
            ? AndroidX.AppCompat.App.AppCompatDelegate.ModeNightYes
            : AndroidX.AppCompat.App.AppCompatDelegate.ModeNightNo;
        AndroidX.AppCompat.App.AppCompatDelegate.DefaultNightMode = night;
        try
        {
            var color = resolved == AppTheme.Dark ? "#151118" : "#FFF8FA";
            Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window?
                .SetBackgroundDrawable(new Android.Graphics.Drawables.ColorDrawable(
                    Android.Graphics.Color.ParseColor(color)));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Ошибка фона окна: {ex.Message}");
        }
#endif
    }

    /// <summary>Замена корневой страницы (вход / выход) без устаревшего MainPage.</summary>
    public static void SetRoot(Page page)
    {
        if (Application.Current is null) return;
        if (Application.Current.Windows.Count > 0)
            Application.Current.Windows[0].Page = page;
        else
        {
#pragma warning disable CS0618
            Application.Current.MainPage = page;
#pragma warning restore CS0618
        }
    }
}
