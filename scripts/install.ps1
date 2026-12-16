#Requires -RunAsAdministrator
param(
    [string]$InstallDir = "C:\Program Files\Ipv6Watchdog"
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot

Write-Host "=== Parando instâncias em execução (se houver) ===" -ForegroundColor Cyan
Get-Process -Name "Ipv6Watchdog.Tray" -ErrorAction SilentlyContinue | Stop-Process -Force
$existing = Get-Service -Name "Ipv6WatchdogService" -ErrorAction SilentlyContinue
if ($existing) {
    Stop-Service -Name "Ipv6WatchdogService" -Force -ErrorAction SilentlyContinue
    sc.exe delete "Ipv6WatchdogService" | Out-Null
    Start-Sleep -Seconds 2
}

Write-Host "=== Publicando IPv6 Watchdog Service e Tray ===" -ForegroundColor Cyan
$ServiceOut = Join-Path $InstallDir "Service"
$TrayOut    = Join-Path $InstallDir "Tray"

dotnet publish "$RepoRoot\src\Ipv6Watchdog.Service\Ipv6Watchdog.Service.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o $ServiceOut
if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar Ipv6Watchdog.Service." }

dotnet publish "$RepoRoot\src\Ipv6Watchdog.Tray\Ipv6Watchdog.Tray.csproj"       -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o $TrayOut
if ($LASTEXITCODE -ne 0) { throw "Falha ao publicar Ipv6Watchdog.Tray." }

$ServiceExe = Join-Path $ServiceOut "Ipv6Watchdog.Service.exe"
$TrayExe    = Join-Path $TrayOut "Ipv6Watchdog.Tray.exe"

# Garante pasta de dados e config inicial
$DataDir = "C:\ProgramData\Ipv6Watchdog"
$ConfigPath = Join-Path $DataDir "config.json"
if (-not (Test-Path $DataDir)) { New-Item -ItemType Directory -Path $DataDir | Out-Null }
if (-not (Test-Path $ConfigPath)) {
    Copy-Item "$RepoRoot\config.example.json" $ConfigPath
    Write-Host "Arquivo criado em $ConfigPath (configure a senha do modem pelo Tray ou editando o JSON)." -ForegroundColor Yellow
}

Write-Host "=== Instalando Serviço do Windows ===" -ForegroundColor Cyan
sc.exe create "Ipv6WatchdogService" binPath= "`"$ServiceExe`"" start= auto DisplayName= "IPv6 DDNS Watchdog Service" | Out-Null
sc.exe description "Ipv6WatchdogService" "Monitora conectividade IPv6 DDNS e reinicia modem Huawei E8372 em caso de travamento." | Out-Null
sc.exe failure "Ipv6WatchdogService" reset= 86400 actions= restart/5000/restart/10000/restart/30000 | Out-Null

Start-Service -Name "Ipv6WatchdogService"

# Cria atalho do Tray na inicialização do usuário atual
$StartupDir = [Environment]::GetFolderPath("Startup")
$ShortcutPath = Join-Path $StartupDir "IPv6 DDNS Watchdog Tray.lnk"
$WshShell = New-Object -ComObject WScript.Shell
$Shortcut = $WshShell.CreateShortcut($ShortcutPath)
$Shortcut.TargetPath = $TrayExe
$Shortcut.WorkingDirectory = $TrayOut
$Shortcut.Save()

# Inicia o Tray agora
Start-Process -FilePath $TrayExe

Write-Host "Instalação concluída! O ícone já deve aparecer na bandeja (System Tray)." -ForegroundColor Green
