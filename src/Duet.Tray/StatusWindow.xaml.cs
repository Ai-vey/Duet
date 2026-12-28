using System.Windows;

namespace Duet.Tray;

public partial class StatusWindow : Window
{
    public StatusWindow()
    {
        InitializeComponent();
        CheckButton.Click += async (_, _) => await CheckAsync();
        CloseButton.Click += (_, _) => Hide();
    }

    public Func<Task<ServerStatus>>? RefreshFunc { get; set; }

    public void Update(ServerStatus status, string healthUrl)
    {
        StateText.Text = status.StateText;
        StateCard.Background = status.State switch
        {
            ServerState.Healthy => (System.Windows.Media.Brush)FindResource("HealthyBrush"),
            ServerState.Degraded => (System.Windows.Media.Brush)FindResource("DegradedBrush"),
            _ => (System.Windows.Media.Brush)FindResource("OfflineBrush")
        };
        ErrorText.Text = status.Error ?? "";
        UrlText.Text = healthUrl;
        LatencyText.Text = $"{status.LatencyMs} мс";
        CpuText.Text = $"{status.CpuPercent:0.0} %";
        MemoryText.Text = $"{status.MemoryMb} МБ";
        UptimeText.Text = status.Uptime > TimeSpan.Zero
            ? $"{(int)status.Uptime.TotalDays}д {(int)status.Uptime.TotalHours % 24}ч {status.Uptime.Minutes:00}м"
            : "—";
        CheckedAtText.Text = status.CheckedAt.ToString("HH:mm:ss");
    }

    private async Task CheckAsync()
    {
        CheckButton.IsEnabled = false;
        try
        {
            if (RefreshFunc is not null)
                Update(await RefreshFunc(), UrlText.Text);
        }
        finally
        {
            CheckButton.IsEnabled = true;
        }
    }
}
