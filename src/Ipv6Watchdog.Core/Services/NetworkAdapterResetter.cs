using System.Diagnostics;

namespace Ipv6Watchdog.Core.Services;

/// <summary>
/// Fallback opcional: desabilita e reabilita o adaptador de rede do modem no Windows.
/// Requer que o serviço esteja rodando com privilégios elevados (LocalSystem).
/// </summary>
public sealed class NetworkAdapterResetter
{
    public async Task<(bool Success, string Message)> ResetAdapterAsync(
        string adapterName,
        int delaySeconds,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(adapterName))
            return (false, "Nome do adaptador de rede não configurado para fallback.");

        try
        {
            var disableOk = await RunNetshAsync($"interface set interface name=\"{adapterName}\" admin=disabled", ct);
            if (!disableOk)
                return (false, $"Falha ao desabilitar adaptador '{adapterName}' via netsh.");

            await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(delaySeconds, 1, 30)), ct);

            var enableOk = await RunNetshAsync($"interface set interface name=\"{adapterName}\" admin=enabled", ct);
            if (!enableOk)
                return (false, $"Falha ao reabilitar adaptador '{adapterName}' via netsh.");

            return (true, $"Adaptador '{adapterName}' reiniciado (pausa de {delaySeconds}s).");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return (false, $"Erro ao reiniciar adaptador '{adapterName}': {ex.Message}");
        }
    }

    private static async Task<bool> RunNetshAsync(string arguments, CancellationToken ct)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };

        process.Start();
        await process.WaitForExitAsync(ct);
        return process.ExitCode == 0;
    }
}
