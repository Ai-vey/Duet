namespace Duet.App.Services;

/// <summary>Защита UI-команд от необработанных исключений: падение команды не должно убивать приложение.</summary>
public static class UiGuard
{
    public static async Task RunAsync(Func<Task> action, Action<Exception>? onError = null)
    {
        try { await action(); }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"UI-команда: {ex}");
            onError?.Invoke(ex);
        }
    }

    public static Task NavigateAsync(string route) => RunAsync(() => Shell.Current.GoToAsync(route));

    public static void Execute(Action action, Action<Exception>? onError = null)
    {
        try { action(); }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"UI-действие: {ex}");
            onError?.Invoke(ex);
        }
    }
}
