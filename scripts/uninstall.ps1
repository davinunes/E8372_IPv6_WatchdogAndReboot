PS D:\dev\bate-papo\Ipv6Watchdog\scripts> .\install.ps1
=== Publicando IPv6 Watchdog Service e Tray ===
  Determinando os projetos a serem restaurados...
  Todos os projetos estão atualizados para restauração.
  Ipv6Watchdog.Core -> D:\dev\bate-papo\Ipv6Watchdog\src\Ipv6Watchdog.Core\bin\Release\net8.0-windows\Ipv6Watchdog.Core
  .dll
  Ipv6Watchdog.Service -> D:\dev\bate-papo\Ipv6Watchdog\src\Ipv6Watchdog.Service\bin\Release\net8.0-windows\win-x64\Ipv
  6Watchdog.Service.dll
C:\Program Files\dotnet\sdk\8.0.428\Sdks\Microsoft.NET.Sdk\targets\Microsoft.NET.Publish.targets(1047,5): error MSB4018
: Falha inesperada da tarefa "GenerateBundle". [D:\dev\bate-papo\Ipv6Watchdog\src\Ipv6Watchdog.Service\Ipv6Watchdog.Ser
vice.csproj]
C:\Program Files\dotnet\sdk\8.0.428\Sdks\Microsoft.NET.Sdk\targets\Microsoft.NET.Publish.targets(1047,5): error MSB4018
: System.IO.IOException: The process cannot access the file 'C:\Program Files\Ipv6Watchdog\Service\Ipv6Watchdog.Service
.exe' because it is being used by another process. [D:\dev\bate-papo\Ipv6Watchdog\src\Ipv6Watchdog.Service\Ipv6Watchdog
.Service.csproj]
C:\Program Files\dotnet\sdk\8.0.428\Sdks\Microsoft.NET.Sdk\targets\Microsoft.NET.Publish.targets(1047,5): error MSB4018
:    at System.IO.FileSystem.CopyFile(String sourceFullPath, String destFullPath, Boolean overwrite) [D:\dev\bate-papo\
Ipv6Watchdog\src\Ipv6Watchdog.Service\Ipv6Watchdog.Service.csproj]
C:\Program Files\dotnet\sdk\8.0.428\Sdks\Microsoft.NET.Sdk\targets\Microsoft.NET.Publish.targets(1047,5): error MSB4018
:    at Microsoft.NET.HostModel.Bundle.Bundler.GenerateBundle(IReadOnlyList`1 fileSpecs) [D:\dev\bate-papo\Ipv6Watchdog
\src\Ipv6Watchdog.Service\Ipv6Watchdog.Service.csproj]
C:\Program Files\dotnet\sdk\8.0.428\Sdks\Microsoft.NET.Sdk\targets\Microsoft.NET.Publish.targets(1047,5): error MSB4018
:    at Microsoft.NET.Build.Tasks.GenerateBundle.ExecuteCore() [D:\dev\bate-papo\Ipv6Watchdog\src\Ipv6Watchdog.Service\
Ipv6Watchdog.Service.csproj]
C:\Program Files\dotnet\sdk\8.0.428\Sdks\Microsoft.NET.Sdk\targets\Microsoft.NET.Publish.targets(1047,5): error MSB4018
:    at Microsoft.NET.Build.Tasks.TaskBase.Execute() [D:\dev\bate-papo\Ipv6Watchdog\src\Ipv6Watchdog.Service\Ipv6Watchd
og.Service.csproj]
C:\Program Files\dotnet\sdk\8.0.428\Sdks\Microsoft.NET.Sdk\targets\Microsoft.NET.Publish.targets(1047,5): error MSB4018
:    at Microsoft.Build.BackEnd.TaskExecutionHost.Execute() [D:\dev\bate-papo\Ipv6Watchdog\src\Ipv6Watchdog.Service\Ipv
6Watchdog.Service.csproj]
C:\Program Files\dotnet\sdk\8.0.428\Sdks\Microsoft.NET.Sdk\targets\Microsoft.NET.Publish.targets(1047,5): error MSB4018
:    at Microsoft.Build.BackEnd.TaskBuilder.ExecuteInstantiatedTask(TaskExecutionHost taskExecutionHost, TaskLoggingCon
text taskLoggingContext, TaskHost taskHost, ItemBucket bucket, TaskExecutionMode howToExecuteTask) [D:\dev\bate-papo\Ip
v6Watchdog\src\Ipv6Watchdog.Service\Ipv6Watchdog.Service.csproj]
Falha ao publicar Ipv6Watchdog.Service.
No D:\dev\bate-papo\Ipv6Watchdog\scripts\install.ps1:14 caractere:28
+ ... STEXITCODE -ne 0) { throw "Falha ao publicar Ipv6Watchdog.Service." }
+                         ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~
    + CategoryInfo          : OperationStopped: (Falha ao publicar Ipv6Watchdog.Service.:String) [], RuntimeException
    + FullyQualifiedErrorId : Falha ao publicar Ipv6Watchdog.Service.

PS D:\dev\bate-papo\Ipv6Watchdog\scripts>#Requires -RunAsAdministrator
$ErrorActionPreference = "SilentlyContinue"

Write-Host "=== Removendo IPv6 DDNS Watchdog ===" -ForegroundColor Cyan
Get-Process -Name "Ipv6Watchdog.Tray" | Stop-Process -Force

Stop-Service -Name "Ipv6WatchdogService" -Force
sc.exe delete "Ipv6WatchdogService" | Out-Null

$StartupDir = [Environment]::GetFolderPath("Startup")
$ShortcutPath = Join-Path $StartupDir "IPv6 DDNS Watchdog Tray.lnk"
if (Test-Path $ShortcutPath) { Remove-Item $ShortcutPath -Force }

Write-Host "Serviço e atalho removidos. Os logs/configurações em C:\ProgramData\Ipv6Watchdog foram preservados." -ForegroundColor Green
