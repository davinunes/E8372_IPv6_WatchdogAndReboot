using System.Drawing.Drawing2D;
using Ipv6Watchdog.Core.Models;

namespace Ipv6Watchdog.Tray;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly PipeClient _pipeClient = new();
    private readonly NotifyIcon _notifyIcon;
    private readonly System.Windows.Forms.Timer _pollTimer;
    private readonly Dictionary<Color, Icon> _iconCache = new();

    private readonly ToolStripMenuItem _statusItem = new("Status: Conectando ao serviço...") { Enabled = false };
    private readonly ToolStripMenuItem _localIpItem = new("IPv6 Local: -") { Enabled = false };
    private readonly ToolStripMenuItem _signalItem = new("Sinal 4G: -") { Enabled = false };
    private readonly ToolStripMenuItem _wifiUsersItem = new("Clientes Wi-Fi: -") { Enabled = false };
    private readonly ToolStripMenuItem _pauseResumeItem = new("Pausar Monitoramento");

    private WatchdogStatusDto? _lastStatus;
    private WatchdogHealthState? _lastNotifiedState;
    private bool _serviceOfflineNotified;
    private LogViewerForm? _logViewerForm;

    public TrayApplicationContext()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusItem);
        menu.Items.Add(_localIpItem);
        menu.Items.Add(_signalItem);
        menu.Items.Add(_wifiUsersItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Testar Agora", null, async (_, _) => await SendCommandAsync("TestNow"));
        menu.Items.Add("Reiniciar Modem Agora", null, async (_, _) => await ConfirmAndRebootAsync());
        menu.Items.Add(_pauseResumeItem);
        _pauseResumeItem.Click += async (_, _) => await TogglePauseAsync();
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Configurações...", null, async (_, _) => await OpenSettingsAsync());
        menu.Items.Add("Sinal, Wi-Fi & Logs...", null, (_, _) => OpenLogs());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sair do Tray", null, (_, _) => ExitApplication());

        _notifyIcon = new NotifyIcon
        {
            Icon = GetOrCreateIcon(Color.Gray),
            Text = "IPv6 DDNS Watchdog",
            ContextMenuStrip = menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => OpenLogs();

        _pollTimer = new System.Windows.Forms.Timer { Interval = 4000 };
        _pollTimer.Tick += async (_, _) => await RefreshStatusAsync();
        _pollTimer.Start();

        _ = RefreshStatusAsync();
    }

    private async Task RefreshStatusAsync()
    {
        var resp = await _pipeClient.SendAsync(new PipeRequest { Command = "GetStatus" });
        if (!resp.Success || resp.Status is null)
        {
            _notifyIcon.Icon = GetOrCreateIcon(Color.DarkRed);
            _notifyIcon.Text = "IPv6 Watchdog — Serviço parado";
            _statusItem.Text = "Status: Serviço offline";
            _localIpItem.Text = "IPv6 Local: -";
            _signalItem.Text = "Sinal 4G: -";
            _wifiUsersItem.Text = "Clientes Wi-Fi: -";

            if (!_serviceOfflineNotified)
            {
                _serviceOfflineNotified = true;
                _notifyIcon.ShowBalloonTip(4000, "IPv6 Watchdog", "O serviço em segundo plano não está respondendo.", ToolTipIcon.Warning);
            }
            return;
        }

        _serviceOfflineNotified = false;
        _lastStatus = resp.Status;
        UpdateUiFromStatus(resp.Status);
    }

    private void UpdateUiFromStatus(WatchdogStatusDto status)
    {
        var (color, stateLabel, tipIcon) = status.State switch
        {
            WatchdogHealthState.Healthy => (Color.LimeGreen, "Online (OK)", ToolTipIcon.Info),
            WatchdogHealthState.RemoteUnreachable => (Color.Orange, "Destino remoto inacessível (Net OK)", ToolTipIcon.Warning),
            WatchdogHealthState.Failing => (Color.Red, $"Falhando ({status.ConsecutiveFailures}/{status.MaxConsecutiveFailures})", ToolTipIcon.Warning),
            WatchdogHealthState.Rebooting => (Color.Red, "Reiniciando modem...", ToolTipIcon.Warning),
            WatchdogHealthState.Cooldown => (Color.Goldenrod, "Aguardando modem subir...", ToolTipIcon.Info),
            WatchdogHealthState.Paused => (Color.Gray, "Pausado", ToolTipIcon.Info),
            _ => (Color.Gray, "Inicializando...", ToolTipIcon.Info)
        };

        _notifyIcon.Icon = GetOrCreateIcon(color);
        var signalSummary = status.ModemSignal is { } sig
            ? $" | {sig.NetworkType} {sig.SignalBars}/{sig.MaxSignalBars}"
            : "";
        var tooltipText = $"IPv6 Watchdog: {stateLabel}{signalSummary}";
        _notifyIcon.Text = tooltipText.Length > 63 ? tooltipText[..63] : tooltipText;

        _statusItem.Text = $"Status: {stateLabel}";
        _localIpItem.Text = $"IPv6 Local: {status.CurrentLocalIpv6 ?? "Nenhum"}";
        _signalItem.Text = status.ModemSignal is { } s
            ? $"Sinal {s.NetworkType}: {s.SignalBars}/{s.MaxSignalBars} | RSSI {s.Rssi} | SINR {s.Sinr}"
            : "Sinal 4G: Indisponível";
        _wifiUsersItem.Text = status.ModemSignal is { } ws
            ? $"Clientes Wi-Fi: {ws.CurrentWifiUsers}"
            : "Clientes Wi-Fi: -";
        _pauseResumeItem.Text = status.State == WatchdogHealthState.Paused
            ? "Retomar Monitoramento"
            : "Pausar Monitoramento";

        if (_logViewerForm is { IsDisposed: false })
        {
            _logViewerForm.UpdateStatus(status);
        }

        if (_lastNotifiedState != status.State)
        {
            var previous = _lastNotifiedState;
            _lastNotifiedState = status.State;

            // Notifica apenas transições relevantes
            if (previous is not null)
            {
                if (status.State == WatchdogHealthState.Rebooting ||
                    status.State == WatchdogHealthState.RemoteUnreachable ||
                    (status.State == WatchdogHealthState.Healthy && previous != WatchdogHealthState.Starting))
                {
                    _notifyIcon.ShowBalloonTip(5000, "IPv6 DDNS Watchdog", status.LastMessage, tipIcon);
                }
            }
        }
    }

    private async Task SendCommandAsync(string command)
    {
        var resp = await _pipeClient.SendAsync(new PipeRequest { Command = command });
        if (!resp.Success)
        {
            _notifyIcon.ShowBalloonTip(4000, "IPv6 Watchdog", resp.Message, ToolTipIcon.Error);
            return;
        }
        await RefreshStatusAsync();
    }

    private async Task TogglePauseAsync()
    {
        var cmd = _lastStatus?.State == WatchdogHealthState.Paused ? "Resume" : "Pause";
        await SendCommandAsync(cmd);
    }

    private async Task ConfirmAndRebootAsync()
    {
        var confirm = MessageBox.Show(
            "Deseja enviar o comando de reinicialização para o modem Huawei agora?",
            "Reiniciar Modem",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm == DialogResult.Yes)
        {
            await SendCommandAsync("RebootModem");
        }
    }

    private async Task OpenSettingsAsync()
    {
        var resp = await _pipeClient.SendAsync(new PipeRequest { Command = "GetConfig" });
        if (!resp.Success || resp.Config is null)
        {
            MessageBox.Show(
                "Não foi possível carregar as configurações do serviço.\nVerifique se o Ipv6WatchdogService está em execução.",
                "Erro",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return;
        }

        using var form = new SettingsForm(resp.Config, async () =>
        {
            var r = await _pipeClient.SendAsync(new PipeRequest { Command = "RebootModem" });
            return (r.Success, r.Message);
        });
        if (form.ShowDialog() == DialogResult.OK)
        {
            var updateResp = await _pipeClient.SendAsync(new PipeRequest
            {
                Command = "UpdateConfig",
                Config = form.UpdatedConfig
            });

            _notifyIcon.ShowBalloonTip(
                4000,
                "Configurações",
                updateResp.Success ? "Configurações salvas e aplicadas." : updateResp.Message,
                updateResp.Success ? ToolTipIcon.Info : ToolTipIcon.Error);

            await RefreshStatusAsync();
        }
    }

    private void OpenLogs()
    {
        if (_logViewerForm is { IsDisposed: false })
        {
            _logViewerForm.BringToFront();
            _logViewerForm.Activate();
            return;
        }

        _logViewerForm = new LogViewerForm(_lastStatus);
        _logViewerForm.Show();
    }

    private Icon GetOrCreateIcon(Color color)
    {
        if (_iconCache.TryGetValue(color, out var cached))
            return cached;

        using var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var brush = new SolidBrush(color);
        using var pen = new Pen(Color.White, 1.5f);
        g.FillEllipse(brush, 2, 2, 12, 12);
        g.DrawEllipse(pen, 2, 2, 12, 12);

        var icon = Icon.FromHandle(bmp.GetHicon());
        _iconCache[color] = icon;
        return icon;
    }

    private void ExitApplication()
    {
        _pollTimer.Stop();
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        ExitThread();
    }
}
