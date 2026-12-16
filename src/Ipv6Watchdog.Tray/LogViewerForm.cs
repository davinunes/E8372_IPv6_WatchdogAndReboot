using System.Diagnostics;
using System.Drawing.Drawing2D;
using Ipv6Watchdog.Core.Models;

namespace Ipv6Watchdog.Tray;

internal sealed class LogViewerForm : Form
{
    private readonly RssiChartPanel _chartPanel = new() { Dock = DockStyle.Fill };
    private readonly Label _lblSignalSummary = new()
    {
        AutoSize = false,
        Dock = DockStyle.Top,
        Height = 26,
        TextAlign = ContentAlignment.MiddleLeft,
        Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
        ForeColor = Color.Gainsboro,
        Padding = new Padding(8, 0, 8, 0)
    };
    private readonly Label _lblWifiClients = new()
    {
        AutoSize = false,
        Dock = DockStyle.Bottom,
        Height = 44,
        TextAlign = ContentAlignment.MiddleLeft,
        Font = new Font("Consolas", 8.5f),
        ForeColor = Color.LightSkyBlue,
        Padding = new Padding(8, 2, 8, 2)
    };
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

    public LogViewerForm(WatchdogStatusDto? initialStatus)
    {
        Text = "Status, Sinal 4G & Logs — IPv6 DDNS Watchdog";
        Width = 860;
        Height = 600;
        StartPosition = FormStartPosition.CenterScreen;

        var topBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            Padding = new Padding(8, 4, 8, 4)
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

        var signalContainer = new Panel
        {
            Dock = DockStyle.Top,
            Height = 195,
            BackColor = Color.FromArgb(30, 32, 36),
            Padding = new Padding(6, 4, 6, 4)
        };
        signalContainer.Controls.Add(_chartPanel);
        signalContainer.Controls.Add(_lblSignalSummary);
        signalContainer.Controls.Add(_lblWifiClients);

        Controls.Add(_txtLogs);
        Controls.Add(signalContainer);
        Controls.Add(topBar);

        UpdateStatus(initialStatus);
    }

    public void UpdateStatus(WatchdogStatusDto? status)
    {
        if (IsDisposed || status is null) return;

        if (status.ModemSignal is { } sig)
        {
            _lblSignalSummary.Text =
                $"Sinal {sig.NetworkType}: {sig.SignalBars}/{sig.MaxSignalBars}  |  RSSI: {sig.Rssi}  |  RSRP: {sig.Rsrp}  |  SINR: {sig.Sinr}";
        }
        else
        {
            _lblSignalSummary.Text = "Sinal 4G: Indisponível";
        }

        if (status.WifiHosts.Count > 0)
        {
            var list = status.WifiHosts.Select(h =>
                $"{(string.IsNullOrWhiteSpace(h.HostName) ? h.MacAddress : h.HostName)} ({h.IpAddress})");
            _lblWifiClients.Text = $"Clientes Wi-Fi ({status.WifiHosts.Count}): " + string.Join("  |  ", list);
        }
        else
        {
            var count = status.ModemSignal?.CurrentWifiUsers ?? 0;
            _lblWifiClients.Text = $"Clientes Wi-Fi conectados: {count}";
        }

        _chartPanel.SetSamples(status.SignalHistory);

        _txtLogs.Text = string.Join(Environment.NewLine, status.RecentLogs);
        _txtLogs.SelectionStart = _txtLogs.TextLength;
        _txtLogs.ScrollToCaret();
    }

    private sealed class RssiChartPanel : Panel
    {
        private List<SignalSample> _samples = new();

        public RssiChartPanel()
        {
            DoubleBuffered = true;
            BackColor = Color.FromArgb(20, 22, 26);
        }

        public void SetSamples(List<SignalSample> samples)
        {
            _samples = samples;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(42, 8, Width - 54, Height - 24);
            if (rect.Width <= 20 || rect.Height <= 20) return;

            const int minDbm = -110;
            const int maxDbm = -50;

            using var gridPen = new Pen(Color.FromArgb(50, 255, 255, 255)) { DashStyle = DashStyle.Dot };
            using var labelBrush = new SolidBrush(Color.Silver);
            using var axisFont = new Font("Consolas", 7.5f);

            // Linhas de grade (-50, -70, -90, -110 dBm)
            foreach (var dbm in new[] { -50, -70, -90, -110 })
            {
                var y = MapY(dbm, minDbm, maxDbm, rect);
                g.DrawLine(gridPen, rect.Left, y, rect.Right, y);
                g.DrawString($"{dbm}", axisFont, labelBrush, 4, y - 6);
            }

            var valid = _samples.Where(s => s.RssiDbm.HasValue).ToList();
            if (valid.Count < 2)
            {
                g.DrawString("Aguardando amostras de RSSI...", axisFont, labelBrush, rect.Left + 10, rect.Top + rect.Height / 2 - 6);
                return;
            }

            var points = new PointF[valid.Count];
            for (int i = 0; i < valid.Count; i++)
            {
                float x = rect.Left + (i * (float)rect.Width / (valid.Count - 1));
                float y = MapY(valid[i].RssiDbm!.Value, minDbm, maxDbm, rect);
                points[i] = new PointF(x, y);
            }

            // Área preenchida
            var areaPoints = new List<PointF>(points.Length + 2)
            {
                new(points[0].X, rect.Bottom)
            };
            areaPoints.AddRange(points);
            areaPoints.Add(new PointF(points[^1].X, rect.Bottom));

            using var fillBrush = new SolidBrush(Color.FromArgb(55, 50, 205, 50));
            g.FillPolygon(fillBrush, areaPoints.ToArray());

            using var linePen = new Pen(Color.LimeGreen, 2f);
            g.DrawLines(linePen, points);

            // Último ponto em destaque
            var last = points[^1];
            using var dotBrush = new SolidBrush(Color.White);
            g.FillEllipse(dotBrush, last.X - 3, last.Y - 3, 6, 6);
        }

        private static float MapY(int dbm, int minDbm, int maxDbm, Rectangle rect)
        {
            var clamped = Math.Clamp(dbm, minDbm, maxDbm);
            var ratio = (clamped - minDbm) / (float)(maxDbm - minDbm);
            return rect.Bottom - ratio * rect.Height;
        }
    }
}
