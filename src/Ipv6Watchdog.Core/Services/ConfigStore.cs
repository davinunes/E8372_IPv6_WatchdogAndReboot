using System.Text.Json;
using Ipv6Watchdog.Core.Models;

namespace Ipv6Watchdog.Core.Services;

/// <summary>
/// Gerencia leitura e escrita thread-safe do arquivo config.json em ProgramData.
/// </summary>
public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly object _lock = new();
    private readonly string _path;

    public ConfigStore(string? path = null)
    {
        _path = path ?? IpcConstants.ConfigFilePath;
    }

    public WatchdogConfig Load()
    {
        lock (_lock)
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            if (!File.Exists(_path))
            {
                var defaultConfig = new WatchdogConfig();
                SaveInternal(defaultConfig);
                return defaultConfig;
            }

            try
            {
                var json = File.ReadAllText(_path);
                return JsonSerializer.Deserialize<WatchdogConfig>(json, JsonOptions) ?? new WatchdogConfig();
            }
            catch
            {
                return new WatchdogConfig();
            }
        }
    }

    public void Save(WatchdogConfig config)
    {
        lock (_lock)
        {
            SaveInternal(config);
        }
    }

    private void SaveInternal(WatchdogConfig config)
    {
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(_path, json);
    }
}
