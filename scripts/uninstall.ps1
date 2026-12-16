#Requires -RunAsAdministrator
$ErrorActionPreference = "SilentlyContinue"

Write-Host "=== Removendo IPv6 DDNS Watchdog ===" -ForegroundColor Cyan
Get-Process -Name "Ipv6Watchdog.Tray" | Stop-Process -Force

Stop-Service -Name "Ipv6WatchdogService" -Force
sc.exe delete "Ipv6WatchdogService" | Out-Null

$StartupDir = [Environment]::GetFolderPath("Startup")
$ShortcutPath = Join-Path $StartupDir "IPv6 DDNS Watchdog Tray.lnk"
if (Test-Path $ShortcutPath) { Remove-Item $ShortcutPath -Force }

Write-Host "Serviço e atalho removidos. Os logs/configurações em C:\ProgramData\Ipv6Watchdog foram preservados." -ForegroundColor Green
