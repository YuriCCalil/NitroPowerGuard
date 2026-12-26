param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'NitroPowerGuard')
)

$ErrorActionPreference = 'Continue'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Output 'ERROR: Please run uninstall.ps1 from PowerShell as Administrator.'
    exit 1
}

$taskName = 'NitroPowerGuard'
if (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) {
    Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false
}

Get-Process -Name 'NitroPowerGuard' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

# Restore Acer EC Auto fan control (0x00410009)
try {
    $wmi = Get-CimInstance -Namespace root/wmi -ClassName AcerGamingFunction -ErrorAction Stop
    Invoke-CimMethod -InputObject $wmi -MethodName SetGamingFanBehavior -Arguments @{ gmInput = [uint64]0x00410009 } -ErrorAction Stop | Out-Null
    Write-Output 'Restored Acer EC Auto fan mode.'
} catch {
    Write-Output "Note: Could not restore EC Auto fan mode via WMI ($($_.Exception.Message))."
}

if (Test-Path $InstallDir) {
    Remove-Item -Path $InstallDir -Recurse -Force -ErrorAction SilentlyContinue
    Write-Output "Removed: $InstallDir"
}

Write-Output 'NitroPowerGuard uninstalled.'
