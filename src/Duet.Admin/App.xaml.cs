using System.IO;
using System.Windows;

namespace Duet.Admin;

public partial class App : Application
{
    private static readonly string ThemeFile =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Duet.Admin", "theme.txt");

    public static bool IsDark { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplyDark(File.Exists(ThemeFile) && File.ReadAllText(ThemeFile).Trim() == "dark");
    }

    public static void ToggleTheme() => ApplyDark(!IsDark);

    public static void ApplyDark(bool dark)
    {
        IsDark = dark;
        var dicts = Current.Resources.MergedDictionaries;
        if (dicts.Count > 0) dicts.RemoveAt(0);
        dicts.Insert(0, new ResourceDictionary
        {
            Source = new Uri(dark ? "Themes/Dark.xaml" : "Themes/Light.xaml", UriKind.Relative)
        });
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ThemeFile)!);
            File.WriteAllText(ThemeFile, dark ? "dark" : "light");
        }
        catch (IOException) { }
    }
}
