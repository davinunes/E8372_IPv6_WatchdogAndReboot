namespace Ipv6Watchdog.Core.Models;

public enum WatchdogHealthState
{
    Starting,
    Healthy,
    RemoteUnreachable, // Destino falhou, mas Google DNS IPv6 respondeu
    Failing,           // Falha confirmada (internet/modem sem resposta)
    Rebooting,         // Executando reboot do modem
    Cooldown,          // Aguardando modem subir após reboot
    Paused
}

public sealed class WifiHostInfo
{
    public string MacAddress { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public string HostName { get; set; } = "";
    public int AssociatedSeconds { get; set; }
}

public sealed class SignalSample
{
    public DateTimeOffset Timestamp { get; set; }
    public int? RssiDbm { get; set; }
    public int? RsrpDbm { get; set; }
    public int? SinrDb { get; set; }
}

public sealed class ModemSignalInfo
{
    public int SignalBars { get; set; }
    public int MaxSignalBars { get; set; } = 5;
    public string NetworkType { get; set; } = "";
    public string Rsrp { get; set; } = "";
    public string Rsrq { get; set; } = "";
    public string Rssi { get; set; } = "";
    public string Sinr { get; set; } = "";
    public int? RssiDbm { get; set; }
    public int? RsrpDbm { get; set; }
    public int? SinrDb { get; set; }
    public int CurrentWifiUsers { get; set; }
    public bool IsConnected { get; set; }
}

public sealed class WatchdogStatusDto
{
    public WatchdogHealthState State { get; set; } = WatchdogHealthState.Starting;
    public string? CurrentLocalIpv6 { get; set; }
    public string TargetEndpoint { get; set; } = "";
    public int ConsecutiveFailures { get; set; }
    public int MaxConsecutiveFailures { get; set; }
    public DateTimeOffset? LastCheckAt { get; set; }
    public DateTimeOffset? LastSuccessAt { get; set; }
    public DateTimeOffset? LastRebootAt { get; set; }
    public string LastMessage { get; set; } = "Inicializando...";
    public bool? GoogleDnsPingOk { get; set; }
    public ModemSignalInfo? ModemSignal { get; set; }
    public List<SignalSample> SignalHistory { get; set; } = new();
    public List<WifiHostInfo> WifiHosts { get; set; } = new();
    public List<string> RecentLogs { get; set; } = new();
}

public sealed class PipeRequest
{
    public string Command { get; set; } = ""; // GetStatus, TestNow, RebootModem, Pause, Resume, GetConfig, UpdateConfig
    public WatchdogConfig? Config { get; set; }
}

public sealed class PipeResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public WatchdogStatusDto? Status { get; set; }
    public WatchdogConfig? Config { get; set; }
}

public static class IpcConstants
{
    public const string PipeName = "Ipv6WatchdogPipe";
    public const string DataDirectory = @"C:\ProgramData\Ipv6Watchdog";
    public const string ConfigFilePath = @"C:\ProgramData\Ipv6Watchdog\config.json";
    public const string LogsDirectory = @"C:\ProgramData\Ipv6Watchdog\logs";
}
