using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Ipv6Watchdog.Core.Models;
using Ipv6Watchdog.Core.Services;

namespace Ipv6Watchdog.Service;

public sealed class WatchdogWorker : BackgroundService
{
    private readonly ConfigStore _configStore;
    private readonly Ipv6ProbeService _probeService;
    private readonly HuaweiModemClient _modemClient;
    private readonly NetworkAdapterResetter _adapterResetter;
    private readonly ILogger<WatchdogWorker> _logger;

    private readonly object _stateLock = new();
    private readonly Queue<string> _recentLogs = new();
    private readonly Queue<SignalSample> _signalHistory = new();
    private readonly SemaphoreSlim _triggerNowSignal = new(0, 1);

    private WatchdogConfig _config = new();
    private WatchdogHealthState _state = WatchdogHealthState.Starting;
    private string? _currentLocalIpv6;
    private int _consecutiveFailures;
    private DateTimeOffset? _lastCheckAt;
    private DateTimeOffset? _lastSuccessAt;
    private DateTimeOffset? _lastRebootAt;
    private DateTimeOffset? _cooldownUntil;
    private string _lastMessage = "Inicializando serviço...";
    private bool? _googleDnsPingOk;
    private ModemSignalInfo? _modemSignal;
    private List<WifiHostInfo> _wifiHosts = new();
    private bool _paused;

    public WatchdogWorker(
        ConfigStore configStore,
        Ipv6ProbeService probeService,
        HuaweiModemClient modemClient,
        NetworkAdapterResetter adapterResetter,
        ILogger<WatchdogWorker> logger)
    {
        _configStore = configStore;
        _probeService = probeService;
        _modemClient = modemClient;
        _adapterResetter = adapterResetter;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _config = _configStore.Load();
        AppendLog("Serviço IPv6 Watchdog iniciado.");

        var pipeTask = RunPipeServerAsync(stoppingToken);
        var monitorTask = RunMonitorLoopAsync(stoppingToken);

        await Task.WhenAll(pipeTask, monitorTask);
    }

    private async Task RunMonitorLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            WatchdogConfig cfg;
            bool isPaused;
            DateTimeOffset? cooldownUntil;

            lock (_stateLock)
            {
                cfg = _config.Clone();
                isPaused = _paused;
                cooldownUntil = _cooldownUntil;
            }

            if (isPaused)
            {
                SetState(WatchdogHealthState.Paused, "Monitoramento pausado pelo usuário.");
            }
            else if (cooldownUntil.HasValue && DateTimeOffset.UtcNow < cooldownUntil.Value)
            {
                var remaining = (int)Math.Ceiling((cooldownUntil.Value - DateTimeOffset.UtcNow).TotalSeconds);
                SetState(WatchdogHealthState.Cooldown, $"Aguardando modem reiniciar ({remaining}s restantes)...");
            }
            else
            {
                if (cooldownUntil.HasValue)
                {
                    lock (_stateLock) { _cooldownUntil = null; }
                }

                await ExecuteProbeCycleAsync(cfg, ct);
            }

            var delaySeconds = Math.Clamp(cfg.IntervalSeconds, 10, 3600);
            try
            {
                await _triggerNowSignal.WaitAsync(TimeSpan.FromSeconds(delaySeconds), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task ExecuteProbeCycleAsync(WatchdogConfig cfg, CancellationToken ct)
    {
        var probeTask = _probeService.ProbeAsync(cfg, ct);
        var telemetryTask = _modemClient.GetTelemetryAsync(cfg, ct);

        await Task.WhenAll(probeTask, telemetryTask);

        var result = probeTask.Result;
        var (signal, wifiHosts) = telemetryTask.Result;

        int failuresAfterUpdate = 0;
        bool shouldReboot = false;

        lock (_stateLock)
        {
            _lastCheckAt = DateTimeOffset.Now;
            _currentLocalIpv6 = result.LocalIpv6;
            _googleDnsPingOk = result.GoogleDnsPingOk;
            _modemSignal = signal;
            _wifiHosts = wifiHosts;
            _lastMessage = result.Message;

            if (signal is not null)
            {
                _signalHistory.Enqueue(new SignalSample
                {
                    Timestamp = DateTimeOffset.Now,
                    RssiDbm = signal.RssiDbm,
                    RsrpDbm = signal.RsrpDbm,
                    SinrDb = signal.SinrDb
                });
                while (_signalHistory.Count > 60)
                    _signalHistory.Dequeue();
            }

            if (result.IsSuccess)
            {
                _consecutiveFailures = 0;
                _lastSuccessAt = DateTimeOffset.Now;
                _state = WatchdogHealthState.Healthy;
            }
            else if (result.HasLocalIpv6 && cfg.EnableGoogleDnsPingCheck && result.GoogleDnsPingOk == true)
            {
                // Internet IPv6 está funcionando (Google respondeu); falha é apenas no destino remoto.
                _consecutiveFailures = 0;
                _state = WatchdogHealthState.RemoteUnreachable;
            }
            else
            {
                _consecutiveFailures++;
                failuresAfterUpdate = _consecutiveFailures;
                _state = WatchdogHealthState.Failing;
                shouldReboot = _consecutiveFailures >= Math.Max(1, cfg.MaxConsecutiveFailures);
            }
        }

        AppendLog(result.Message);

        if (shouldReboot)
        {
            await ExecuteRebootSequenceAsync(cfg, failuresAfterUpdate, ct);
        }
    }

    private async Task ExecuteRebootSequenceAsync(WatchdogConfig cfg, int failureCount, CancellationToken ct)
    {
        SetState(WatchdogHealthState.Rebooting, $"Limite de {failureCount} falhas atingido. Reiniciando modem...");
        AppendLog($"ALERTA: {failureCount} falhas consecutivas. Iniciando reboot HTTP no modem ({cfg.ModemBaseUrl})...");

        var (httpOk, httpMsg) = await _modemClient.RebootModemAsync(cfg, ct);
        AppendLog($"MODEM HTTP: {httpMsg}");

        if (!httpOk && cfg.EnableAdapterResetFallback)
        {
            AppendLog($"FALLBACK: Tentando reiniciar adaptador '{cfg.AdapterName}'...");
            var (adapterOk, adapterMsg) = await _adapterResetter.ResetAdapterAsync(
                cfg.AdapterName,
                cfg.AdapterResetDelaySeconds,
                ct);
            AppendLog($"ADAPTADOR: {adapterMsg}");
            httpOk = adapterOk;
        }

        lock (_stateLock)
        {
            _consecutiveFailures = 0;
            _lastRebootAt = DateTimeOffset.Now;
            _cooldownUntil = DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(cfg.PostRebootCooldownSeconds, 30, 900));
            _state = WatchdogHealthState.Cooldown;
            _lastMessage = httpOk
                ? "Reboot enviado. Aguardando modem reconectar..."
                : $"Falha ao reiniciar modem: {httpMsg}";
        }
    }

    private async Task RunPipeServerAsync(CancellationToken ct)
    {
        var pipeSecurity = CreatePipeSecurity();

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var server = NamedPipeServerStreamAcl.Create(
                    IpcConstants.PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    inBufferSize: 4096,
                    outBufferSize: 16384,
                    pipeSecurity);

                await server.WaitForConnectionAsync(ct);

                using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
                await using var writer = new StreamWriter(server, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };

                var line = await reader.ReadLineAsync(ct);
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var request = JsonSerializer.Deserialize<PipeRequest>(line);
                var response = HandlePipeRequest(request, ct);
                await writer.WriteLineAsync(JsonSerializer.Serialize(response));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Erro no servidor Named Pipe.");
                await Task.Delay(500, ct);
            }
        }
    }

    private PipeResponse HandlePipeRequest(PipeRequest? request, CancellationToken ct)
    {
        if (request is null)
            return new PipeResponse { Success = false, Message = "Requisição inválida." };

        switch (request.Command)
        {
            case "GetStatus":
                return new PipeResponse { Success = true, Status = BuildStatusDto() };

            case "GetConfig":
                lock (_stateLock)
                {
                    return new PipeResponse { Success = true, Config = _config.Clone() };
                }

            case "UpdateConfig":
                if (request.Config is null)
                    return new PipeResponse { Success = false, Message = "Configuração ausente." };

                _configStore.Save(request.Config);
                lock (_stateLock)
                {
                    _config = request.Config.Clone();
                }
                AppendLog($"Configuração atualizada pelo Tray. Destino: [{request.Config.TargetIpv6}]:{request.Config.TargetPort}");
                TriggerImmediateCheck();
                return new PipeResponse { Success = true, Message = "Configuração salva e aplicada.", Status = BuildStatusDto() };

            case "TestNow":
                TriggerImmediateCheck();
                return new PipeResponse { Success = true, Message = "Teste imediato disparado.", Status = BuildStatusDto() };

            case "Pause":
                lock (_stateLock) { _paused = true; }
                SetState(WatchdogHealthState.Paused, "Monitoramento pausado pelo usuário.");
                AppendLog("Monitoramento pausado via Tray.");
                return new PipeResponse { Success = true, Message = "Monitoramento pausado.", Status = BuildStatusDto() };

            case "Resume":
                lock (_stateLock) { _paused = false; }
                AppendLog("Monitoramento retomado via Tray.");
                TriggerImmediateCheck();
                return new PipeResponse { Success = true, Message = "Monitoramento retomado.", Status = BuildStatusDto() };

            case "RebootModem":
                WatchdogConfig cfg;
                lock (_stateLock) { cfg = _config.Clone(); }
                _ = Task.Run(() => ExecuteRebootSequenceAsync(cfg, 0, ct), ct);
                return new PipeResponse { Success = true, Message = "Comando de reboot manual iniciado.", Status = BuildStatusDto() };

            default:
                return new PipeResponse { Success = false, Message = $"Comando desconhecido: {request.Command}" };
        }
    }

    private void TriggerImmediateCheck()
    {
        try { _triggerNowSignal.Release(); } catch (SemaphoreFullException) { }
    }

    private void SetState(WatchdogHealthState state, string message)
    {
        lock (_stateLock)
        {
            _state = state;
            _lastMessage = message;
        }
    }

    private WatchdogStatusDto BuildStatusDto()
    {
        lock (_stateLock)
        {
            return new WatchdogStatusDto
            {
                State = _state,
                CurrentLocalIpv6 = _currentLocalIpv6,
                TargetEndpoint = $"[{_config.TargetIpv6}]:{_config.TargetPort}",
                ConsecutiveFailures = _consecutiveFailures,
                MaxConsecutiveFailures = _config.MaxConsecutiveFailures,
                LastCheckAt = _lastCheckAt,
                LastSuccessAt = _lastSuccessAt,
                LastRebootAt = _lastRebootAt,
                LastMessage = _lastMessage,
                GoogleDnsPingOk = _googleDnsPingOk,
                ModemSignal = _modemSignal,
                SignalHistory = _signalHistory.ToList(),
                WifiHosts = _wifiHosts.ToList(),
                RecentLogs = _recentLogs.ToList()
            };
        }
    }

    private void AppendLog(string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}";
        _logger.LogInformation("{LogLine}", line);

        lock (_stateLock)
        {
            _recentLogs.Enqueue(line);
            while (_recentLogs.Count > 200)
                _recentLogs.Dequeue();
        }

        try
        {
            Directory.CreateDirectory(IpcConstants.LogsDirectory);
            var logFile = Path.Combine(IpcConstants.LogsDirectory, $"watchdog-{DateTime.Now:yyyy-MM-dd}.log");
            File.AppendAllText(logFile, line + Environment.NewLine, Encoding.UTF8);
        }
        catch
        {
            // Evita derrubar o serviço se houver contenção temporária no arquivo de log
        }
    }

    private static PipeSecurity CreatePipeSecurity()
    {
        var security = new PipeSecurity();
        var authUsers = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
        var localSystem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

        security.AddAccessRule(new PipeAccessRule(authUsers, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(localSystem, PipeAccessRights.FullControl, AccessControlType.Allow));
        return security;
    }
}
