using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Ipv6Watchdog.Core.Models;

namespace Ipv6Watchdog.Core.Services;

public sealed record ProbeResult(
    bool IsSuccess,
    bool HasLocalIpv6,
    string? LocalIpv6,
    string Message,
    bool? GoogleDnsPingOk = null);

/// <summary>
/// Executa o polling TCP IPv6 com bind no endereço público estável e verificação opcional via Ping IPv6.
/// </summary>
public sealed class Ipv6ProbeService
{
    public IPAddress? FindActiveStableIpv6(string prefix)
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
                continue;

            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            var props = nic.GetIPProperties();
            foreach (var uni in props.UnicastAddresses)
            {
                if (uni.Address.AddressFamily != AddressFamily.InterNetworkV6)
                    continue;

                if (uni.Address.IsIPv6LinkLocal || uni.Address.IsIPv6SiteLocal)
                    continue;

                // Equivalente a: SuffixOrigin -ne "Random" e AddressState -eq "Preferred"
                if (uni.SuffixOrigin == SuffixOrigin.Random)
                    continue;

                if (uni.DuplicateAddressDetectionState != DuplicateAddressDetectionState.Preferred)
                    continue;

                var ipStr = uni.Address.ToString();
                if (!string.IsNullOrWhiteSpace(prefix) &&
                    !ipStr.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                return uni.Address;
            }
        }

        return null;
    }

    public async Task<ProbeResult> ProbeAsync(WatchdogConfig config, CancellationToken ct)
    {
        var localIp = FindActiveStableIpv6(config.LocalIpv6Prefix);
        if (localIp is null)
        {
            return new ProbeResult(
                IsSuccess: false,
                HasLocalIpv6: false,
                LocalIpv6: null,
                Message: "ERRO LOCAL: Placa sem IP IPv6 público ativo. Aguardando rede...");
        }

        var localIpStr = localIp.ToString();

        if (!IPAddress.TryParse(config.TargetIpv6, out var targetIp) ||
            targetIp.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return new ProbeResult(
                IsSuccess: false,
                HasLocalIpv6: true,
                LocalIpv6: localIpStr,
                Message: $"CONFIGURAÇÃO INVÁLIDA: IPv6 destino inválido ({config.TargetIpv6}).");
        }

        var localEndPoint = new IPEndPoint(localIp, 0);
        using var tcpClient = new TcpClient(localEndPoint);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(Math.Max(500, config.ConnectTimeoutMs));

        try
        {
            await tcpClient.ConnectAsync(targetIp, config.TargetPort, timeoutCts.Token);
            return new ProbeResult(
                IsSuccess: true,
                HasLocalIpv6: true,
                LocalIpv6: localIpStr,
                Message: $"SUCESSO: Conectado. Origem: [{localIpStr}]");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var googlePing = await CheckGoogleDnsIfEnabledAsync(config, ct);
            var suffix = googlePing switch
            {
                true => " (Google DNS IPv6 respondeu — falha pode ser no destino remoto)",
                false => " (Google DNS IPv6 também falhou — sem conectividade)",
                null => ""
            };

            return new ProbeResult(
                IsSuccess: false,
                HasLocalIpv6: true,
                LocalIpv6: localIpStr,
                Message: $"FALHA: Timeout! O pacote sumiu na rede. Origem: [{localIpStr}]{suffix}",
                GoogleDnsPingOk: googlePing);
        }
        catch (SocketException ex)
        {
            // ConnectionRefused prova que o pacote chegou ao roteador remoto e voltou RST
            if (ex.SocketErrorCode == SocketError.ConnectionRefused ||
                ex.HResult == unchecked((int)0x80004005))
            {
                return new ProbeResult(
                    IsSuccess: true,
                    HasLocalIpv6: true,
                    LocalIpv6: localIpStr,
                    Message: $"SUCESSO: Pacote entregue! Roteador remoto anotou o IP: [{localIpStr}]");
            }

            var googlePing = await CheckGoogleDnsIfEnabledAsync(config, ct);
            return new ProbeResult(
                IsSuccess: false,
                HasLocalIpv6: true,
                LocalIpv6: localIpStr,
                Message: $"ERRO LOCAL: Falha de conexão ({ex.Message}).",
                GoogleDnsPingOk: googlePing);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var googlePing = await CheckGoogleDnsIfEnabledAsync(config, ct);
            return new ProbeResult(
                IsSuccess: false,
                HasLocalIpv6: true,
                LocalIpv6: localIpStr,
                Message: $"ERRO LOCAL: {ex.Message}",
                GoogleDnsPingOk: googlePing);
        }
    }

    public async Task<bool?> CheckGoogleDnsIfEnabledAsync(WatchdogConfig config, CancellationToken ct)
    {
        if (!config.EnableGoogleDnsPingCheck)
            return null;

        if (!IPAddress.TryParse(config.GoogleDnsIpv6, out var dnsIp))
            return false;

        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(dnsIp, Math.Max(500, config.PingTimeoutMs));
            ct.ThrowIfCancellationRequested();
            return reply.Status == IPStatus.Success;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }
}
