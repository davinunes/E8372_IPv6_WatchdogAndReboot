using System.Diagnostics;
using Ipv6Watchdog.Core.Models;

namespace Ipv6Watchdog.Tray;

internal sealed class LogViewerForm : Form
{
    private readonly TextBox _txtLogs = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        Font = new Font("Consolas", 9.5f),
        BackColor = Color.FromArgb(24, 24, 24),
        ForeColor = Color.Gainsboro
    };

    public LogViewerForm(IEnumerable<string> initialLogs)
    {
        Text = "Logs — IPv6 DDNS Watchdog";
        Width = 820;
        Height = 480;
        StartPosition = FormStartPosition.CenterScreen;

        var topBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            Padding = new Padding(8, 5, 8, 4)
        };

        var btnOpenFolder = new Button { Text = "Abrir pasta de logs", AutoSize = true };
        btnOpenFolder.Click += (_, _) =>
        {
            if (Directory.Exists(IpcConstants.LogsDirectory))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", IpcConstants.LogsDirectory) { UseShellExecute = true });
            }
        };

        topBar.Controls.Add(btnOpenFolder);
        Controls.Add(_txtLogs);
        Controls.Add(topBar);

        UpdateLogs(initialLogs);
    }

    public void UpdateLogs(IEnumerable<string> logs)
    {
        if (IsDisposed) return;
        _txtLogs.Text = string.Join(Environment.NewLine, logs);
        _txtLogs.SelectionStart = _txtLogs.TextLength;
        _txtLogs.ScrollToCaret();
    }
}
