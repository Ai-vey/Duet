using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Duet.Tray;

internal sealed class TrayService : IDisposable
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "Duet.Tray";

    private readonly Uri _healthUri;
    private readonly HttpClient _http;
    private readonly NotifyIcon _icon;
    private readonly Dictionary<ServerState, System.Drawing.Icon> _icons;
    private readonly DispatcherTimer _timer;
    private readonly ToolStripMenuItem _autostartItem;
    private readonly StatusWindow _window = new();

    private bool _busy;
    private long _lastCpuTicks;
    private DateTime _lastCpuSample = DateTime.UtcNow;
    private ServerStatus _lastStatus;

    public TrayService(Uri healthUri)
    {
        _healthUri = healthUri;
        var handler = new HttpClientHandler();
        if (ServerConfig.IsLoopback(healthUri))
            handler.ServerCertificateCustomValidationCallback =
                (request, _, _, _) => request.RequestUri is not null && ServerConfig.IsLoopback(request.RequestUri);
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) };

        _icons = new Dictionary<ServerState, System.Drawing.Icon>
        {
            [ServerState.Healthy] = LoadIcon("tray-ok.ico"),
            [ServerState.Degraded] = LoadIcon("tray-warn.ico"),
            [ServerState.Offline] = LoadIcon("tray-error.ico"),
        };

        _lastStatus = new ServerStatus(ServerState.Offline, 0, 0, 0, TimeSpan.Zero, DateTimeOffset.UtcNow, "Ожидание проверки");
        _window.RefreshFunc = RefreshAsync;

        _autostartItem = new ToolStripMenuItem("Автозапуск с Windows")
        {
            CheckOnClick = true,
            Checked = IsAutostartEnabled()
        };
        _autostartItem.CheckedChanged += (_, _) => SetAutostart(_autostartItem.Checked);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Открыть статус", null, (_, _) => ShowStatus());
        menu.Items.Add("Проверить сейчас", null, async (_, _) => await RefreshAsync());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Открыть /health в браузере", null, (_, _) => OpenUrl(_healthUri.ToString()));
        var adminItem = new ToolStripMenuItem("Панель администратора") { Enabled = ServerConfig.FindAdminExe() is not null };
        adminItem.Click += (_, _) =>
        {
            var exe = ServerConfig.FindAdminExe();
            if (exe is not null) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        };
        menu.Items.Add(adminItem);
        menu.Items.Add(_autostartItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => System.Windows.Application.Current.Shutdown());

        _icon = new NotifyIcon
        {
            Icon = _icons[ServerState.Offline],
            Text = "Duet — проверка сервера...",
            Visible = true,
            ContextMenuStrip = menu
        };
        _icon.DoubleClick += (_, _) => ShowStatus();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _timer.Tick += async (_, _) => await RefreshAsync();
        _timer.Start();
        _ = RefreshAsync();
        if (Environment.GetCommandLineArgs().Any(a => a.Equals("--status", StringComparison.OrdinalIgnoreCase)))
            ShowStatus();
    }

    public async Task<ServerStatus> RefreshAsync()
    {
        if (_busy) return _lastStatus;
        _busy = true;
        try
        {
            var sw = Stopwatch.StartNew();
            ServerState state;
            string? error = null;
            try
            {
                using var response = await _http.GetAsync(_healthUri);
                sw.Stop();
                if (response.StatusCode == HttpStatusCode.OK)
                    state = sw.ElapsedMilliseconds > 1500 ? ServerState.Degraded : ServerState.Healthy;
                else
                {
                    state = ServerState.Degraded;
                    error = $"HTTP {(int)response.StatusCode}";
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                state = ServerState.Offline;
                error = ex is TaskCanceledException ? "Таймаут" : ex.GetType().Name;
            }

            var (cpu, memoryMb, uptime) = ServerConfig.ReadProcessMetrics(_lastCpuTicks, _lastCpuSample);
            var proc = Process.GetProcessesByName("Duet.Server").FirstOrDefault();
            if (proc is not null)
            {
                _lastCpuTicks = proc.TotalProcessorTime.Ticks;
                _lastCpuSample = DateTime.UtcNow;
                proc.Dispose();
            }

            _lastStatus = new ServerStatus(state, sw.ElapsedMilliseconds, cpu, memoryMb, uptime,
                DateTimeOffset.Now, error);
            ApplyStatus(_lastStatus);
            return _lastStatus;
        }
        finally
        {
            _busy = false;
        }
    }

    private void ApplyStatus(ServerStatus status)
    {
        _icon.Icon = _icons[status.State];
        var uptime = status.Uptime > TimeSpan.Zero
            ? $" · {(int)status.Uptime.TotalHours}ч {status.Uptime.Minutes:00}м"
            : "";
        _icon.Text = Truncate($"Duet: {status.StateText} · {status.LatencyMs} мс · CPU {status.CpuPercent:0}% · {status.MemoryMb} МБ{uptime}", 127);
        if (_window.IsVisible) _window.Update(status, _healthUri.ToString());
    }

    private void ShowStatus()
    {
        _window.Update(_lastStatus, _healthUri.ToString());
        if (!_window.IsVisible) _window.Show();
        _window.Activate();
    }

    public void OpenStatus() => ShowStatus();

    private static System.Drawing.Icon LoadIcon(string name)
    {
        var uri = new Uri($"pack://application:,,,/Resources/{name}");
        using var stream = System.Windows.Application.GetResourceStream(uri)!.Stream;
        return new System.Drawing.Icon(stream);
    }

    private static void OpenUrl(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    private static bool IsAutostartEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunValue) is string;
    }

    private static void SetAutostart(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, true)
            ?? Registry.CurrentUser.CreateSubKey(RunKey);
        if (key is null) return;
        if (enabled)
        {
            var exe = Environment.ProcessPath;
            if (exe is not null && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                key.SetValue(RunValue, $"\"{exe}\"");
        }
        else
        {
            key.DeleteValue(RunValue, false);
        }
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..(max - 1)] + "…";

    public void Dispose()
    {
        _timer.Stop();
        _icon.Visible = false;
        _icon.Dispose();
        _http.Dispose();
        foreach (var icon in _icons.Values) icon.Dispose();
    }
}
