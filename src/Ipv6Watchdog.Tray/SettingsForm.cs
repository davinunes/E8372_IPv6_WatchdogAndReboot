using System.Net;
using Ipv6Watchdog.Core.Models;

namespace Ipv6Watchdog.Tray;

internal sealed class SettingsForm : Form
{
    private readonly TextBox _txtTargetIpv6 = new();
    private readonly NumericUpDown _numTargetPort = new() { Minimum = 1, Maximum = 65535 };
    private readonly NumericUpDown _numInterval = new() { Minimum = 10, Maximum = 3600 };
    private readonly TextBox _txtLocalPrefix = new();
    private readonly NumericUpDown _numMaxFailures = new() { Minimum = 1, Maximum = 100 };
    private readonly NumericUpDown _numCooldown = new() { Minimum = 30, Maximum = 900 };

    private readonly CheckBox _chkGooglePing = new() { Text = "Verificar internet via Ping IPv6 (Google DNS) antes de reiniciar modem", AutoSize = true };
    private readonly TextBox _txtGoogleDns = new();

    private readonly TextBox _txtModemUrl = new();
    private readonly TextBox _txtModemUser = new();
    private readonly TextBox _txtModemPass = new() { UseSystemPasswordChar = true };

    private readonly CheckBox _chkAdapterFallback = new() { Text = "Fallback: reiniciar adaptador de rede se HTTP falhar", AutoSize = true };
    private readonly TextBox _txtAdapterName = new();

    private readonly Func<Task<(bool Success, string Message)>>? _onTestRebootAsync;

    public WatchdogConfig UpdatedConfig { get; private set; }

    public SettingsForm(WatchdogConfig current, Func<Task<(bool Success, string Message)>>? onTestRebootAsync = null)
    {
        UpdatedConfig = current.Clone();
        _onTestRebootAsync = onTestRebootAsync;

        Text = "Configurações — IPv6 DDNS Watchdog";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Width = 520;
        Height = 560;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            ColumnCount = 2,
            AutoSize = true
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));

        int row = 0;
        AddRow(layout, ref row, "IPv6 de Destino (MikroTik):", _txtTargetIpv6);
        AddRow(layout, ref row, "Porta TCP Destino:", _numTargetPort);
        AddRow(layout, ref row, "Intervalo de Polling (s):", _numInterval);
        AddRow(layout, ref row, "Prefixo IPv6 Local:", _txtLocalPrefix);
        AddRow(layout, ref row, "Falhas antes do Reboot:", _numMaxFailures);
        AddRow(layout, ref row, "Cooldown pós-Reboot (s):", _numCooldown);

        layout.Controls.Add(_chkGooglePing, 0, row);
        layout.SetColumnSpan(_chkGooglePing, 2);
        row++;

        AddRow(layout, ref row, "IPv6 Google DNS (Ping):", _txtGoogleDns);
        AddRow(layout, ref row, "URL Modem Huawei:", _txtModemUrl);
        AddRow(layout, ref row, "Usuário Modem:", _txtModemUser);
        AddRow(layout, ref row, "Senha Modem:", _txtModemPass);

        layout.Controls.Add(_chkAdapterFallback, 0, row);
        layout.SetColumnSpan(_chkAdapterFallback, 2);
        row++;

        AddRow(layout, ref row, "Nome do Adaptador (Fallback):", _txtAdapterName);

        var btnPanel = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            Dock = DockStyle.Bottom,
            Height = 46,
            Padding = new Padding(10, 6, 14, 8)
        };

        var btnSave = new Button { Text = "Salvar", DialogResult = DialogResult.None, Width = 95, Height = 30 };
        var btnCancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, Width = 95, Height = 30 };
        var btnTestReboot = new Button { Text = "Reiniciar Modem (Testar)", Width = 165, Height = 30, Enabled = _onTestRebootAsync is not null };

        btnTestReboot.Click += async (_, _) =>
        {
            if (_onTestRebootAsync is null) return;
            var confirm = MessageBox.Show(
                "Isso irá enviar o comando de reboot HTTP para o modem Huawei agora (usando as configurações já salvas no serviço).\n\nDeseja continuar?",
                "Testar Reboot do Modem",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm != DialogResult.Yes) return;

            btnTestReboot.Enabled = false;
            try
            {
                var (ok, msg) = await _onTestRebootAsync();
                MessageBox.Show(msg, ok ? "Reboot Enviado" : "Falha no Reboot", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Error);
            }
            finally
            {
                btnTestReboot.Enabled = true;
            }
        };

        btnSave.Click += OnSaveClick;
        btnPanel.Controls.Add(btnSave);
        btnPanel.Controls.Add(btnCancel);
        btnPanel.Controls.Add(btnTestReboot);

        Controls.Add(layout);
        Controls.Add(btnPanel);
        AcceptButton = btnSave;
        CancelButton = btnCancel;

        LoadFromConfig(current);
    }

    private static void AddRow(TableLayoutPanel panel, ref int row, string labelText, Control input)
    {
        var lbl = new Label
        {
            Text = labelText,
            Anchor = AnchorStyles.Left,
            AutoSize = true,
            Margin = new Padding(0, 6, 8, 6)
        };
        input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        input.Margin = new Padding(0, 4, 0, 4);

        panel.Controls.Add(lbl, 0, row);
        panel.Controls.Add(input, 1, row);
        row++;
    }

    private void LoadFromConfig(WatchdogConfig cfg)
    {
        _txtTargetIpv6.Text = cfg.TargetIpv6;
        _numTargetPort.Value = Math.Clamp(cfg.TargetPort, 1, 65535);
        _numInterval.Value = Math.Clamp(cfg.IntervalSeconds, 10, 3600);
        _txtLocalPrefix.Text = cfg.LocalIpv6Prefix;
        _numMaxFailures.Value = Math.Clamp(cfg.MaxConsecutiveFailures, 1, 100);
        _numCooldown.Value = Math.Clamp(cfg.PostRebootCooldownSeconds, 30, 900);

        _chkGooglePing.Checked = cfg.EnableGoogleDnsPingCheck;
        _txtGoogleDns.Text = cfg.GoogleDnsIpv6;

        _txtModemUrl.Text = cfg.ModemBaseUrl;
        _txtModemUser.Text = cfg.ModemUsername;
        _txtModemPass.Text = cfg.ModemPassword;

        _chkAdapterFallback.Checked = cfg.EnableAdapterResetFallback;
        _txtAdapterName.Text = cfg.AdapterName;
    }

    private void OnSaveClick(object? sender, EventArgs e)
    {
        var targetIp = _txtTargetIpv6.Text.Trim();
        if (!IPAddress.TryParse(targetIp, out var parsedTarget) ||
            parsedTarget.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6)
        {
            MessageBox.Show("Informe um endereço IPv6 de destino válido.", "Validação", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var googleDns = _txtGoogleDns.Text.Trim();
        if (_chkGooglePing.Checked &&
            (!IPAddress.TryParse(googleDns, out var parsedDns) ||
             parsedDns.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6))
        {
            MessageBox.Show("Informe um endereço IPv6 válido para o Ping DNS.", "Validação", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        UpdatedConfig.TargetIpv6 = targetIp;
        UpdatedConfig.TargetPort = (int)_numTargetPort.Value;
        UpdatedConfig.IntervalSeconds = (int)_numInterval.Value;
        UpdatedConfig.LocalIpv6Prefix = _txtLocalPrefix.Text.Trim();
        UpdatedConfig.MaxConsecutiveFailures = (int)_numMaxFailures.Value;
        UpdatedConfig.PostRebootCooldownSeconds = (int)_numCooldown.Value;

        UpdatedConfig.EnableGoogleDnsPingCheck = _chkGooglePing.Checked;
        UpdatedConfig.GoogleDnsIpv6 = googleDns;

        UpdatedConfig.ModemBaseUrl = _txtModemUrl.Text.Trim();
        UpdatedConfig.ModemUsername = _txtModemUser.Text.Trim();
        UpdatedConfig.ModemPassword = _txtModemPass.Text;

        UpdatedConfig.EnableAdapterResetFallback = _chkAdapterFallback.Checked;
        UpdatedConfig.AdapterName = _txtAdapterName.Text.Trim();

        DialogResult = DialogResult.OK;
        Close();
    }
}
