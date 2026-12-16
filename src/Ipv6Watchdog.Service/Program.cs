using Ipv6Watchdog.Core.Services;
using Ipv6Watchdog.Service;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "Ipv6WatchdogService";
});

builder.Services.AddSingleton<ConfigStore>();
builder.Services.AddSingleton<Ipv6ProbeService>();
builder.Services.AddSingleton<HuaweiModemClient>();
builder.Services.AddSingleton<NetworkAdapterResetter>();
builder.Services.AddHostedService<WatchdogWorker>();

var host = builder.Build();
host.Run();
