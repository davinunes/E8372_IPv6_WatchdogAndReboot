namespace Ipv6Watchdog.Core.Models;

/// <summary>
/// Configurações persistidas do monitoramento DDNS IPv6 e recuperação do modem.
/// </summary>
public sealed class WatchdogConfig
{
    public string TargetIpv6 { get; set; } = "2804:6368:c0:8::2";
    public int TargetPort { get; set; } = 3030;
    public int IntervalSeconds { get; set; } = 60;
    public int ConnectTimeoutMs { get; set; } = 3000;
    public string LocalIpv6Prefix { get; set; } = "2804:";

    // Recuperação / Reboot do modem
    public int MaxConsecutiveFailures { get; set; } = 5;
    public int PostRebootCooldownSeconds { get; set; } = 180;

    // Verificação opcional de internet via Ping IPv6 (Google DNS)
    public bool EnableGoogleDnsPingCheck { get; set; } = true;
    public string GoogleDnsIpv6 { get; set; } = "2001:4860:4860::8888";
    public int PingTimeoutMs { get; set; } = 3000;

    // Modem Huawei HiLink (E8372)
    public string ModemBaseUrl { get; set; } = "http://192.168.1.1";
    public string ModemUsername { get; set; } = "admin";
    public string ModemPassword { get; set; } = "";

    // Fallback: reiniciar adaptador de rede no Windows caso HTTP não responda
    public bool EnableAdapterResetFallback { get; set; } = false;
    public string AdapterName { get; set; } = "";
    public int AdapterResetDelaySeconds { get; set; } = 5;

    public WatchdogConfig Clone() => (WatchdogConfig)MemberwiseClone();
}
