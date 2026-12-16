using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Ipv6Watchdog.Core.Models;

namespace Ipv6Watchdog.Tray;

internal sealed class PipeClient
{
    public async Task<PipeResponse> SendAsync(PipeRequest request, CancellationToken ct = default)
    {
        try
        {
            await using var client = new NamedPipeClientStream(
                ".",
                IpcConstants.PipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous);

            await client.ConnectAsync(1500, ct);

            using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
            await using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

            await writer.WriteLineAsync(JsonSerializer.Serialize(request));
            var line = await reader.ReadLineAsync(ct);

            if (string.IsNullOrWhiteSpace(line))
                return new PipeResponse { Success = false, Message = "Resposta vazia do serviço." };

            return JsonSerializer.Deserialize<PipeResponse>(line)
                ?? new PipeResponse { Success = false, Message = "Resposta inválida do serviço." };
        }
        catch (TimeoutException)
        {
            return new PipeResponse { Success = false, Message = "Serviço Ipv6WatchdogService não está respondendo." };
        }
        catch (Exception ex)
        {
            return new PipeResponse { Success = false, Message = $"Serviço indisponível: {ex.Message}" };
        }
    }
}
