param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'NitroPowerGuard'),
    [switch]$ApplyPowerPlan
)

$ErrorActionPreference = 'Stop'
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Output 'ERROR: Please run install.ps1 from PowerShell as Administrator.'
    exit 1
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$distExe = Join-Path $repoRoot 'dist\NitroPowerGuard.exe'
if (-not (Test-Path $distExe)) {
    & (Join-Path $PSScriptRoot 'build.ps1')
}

Get-Process -Name 'NitroPowerGuard' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 400

if (-not (Test-Path $InstallDir)) {
    New-Item -ItemType Directory -Path $InstallDir | Out-Null
}
$targetExe = Join-Path $InstallDir 'NitroPowerGuard.exe'
Copy-Item -Path $distExe -Destination $targetExe -Force

if ($ApplyPowerPlan) {
    Write-Output 'Applying AC Max + DC Goldilocks (2.4GHz E / 3.2GHz P, Boost=3, EPP=60) power plan...'
    $s = ((powercfg /getactivescheme) -replace '.*:\s*([0-9a-fA-F\-]{36}).*', '$1').Trim()
    $subProc = '54533251-82be-4824-96c1-47b60b740d00'
    # CPU Min/Max: AC 100/100, DC 5/100
    powercfg /setacvalueindex $s $subProc 893dee8e-2bef-41e0-89c6-b55d0929964c 100 | Out-Null
    powercfg /setacvalueindex $s $subProc bc5038f7-23e0-4960-96da-33abaf5935ec 100 | Out-Null
    powercfg /setdcvalueindex $s $subProc 893dee8e-2bef-41e0-89c6-b55d0929964c 5 | Out-Null
    powercfg /setdcvalueindex $s $subProc bc5038f7-23e0-4960-96da-33abaf5935ec 100 | Out-Null
    # Turbo Boost: AC Aggressive (2), DC Efficient Enabled (3)
    powercfg /setacvalueindex $s $subProc be337238-0d82-4146-a960-4f3749d470c7 2 | Out-Null
    powercfg /setdcvalueindex $s $subProc be337238-0d82-4146-a960-4f3749d470c7 3 | Out-Null
    # Core Parking: AC E=100 P=100, DC E=4 P=0
    powercfg /setacvalueindex $s $subProc 0cc5b647-c1df-4637-891a-dec35c318583 100 | Out-Null
    powercfg /setacvalueindex $s $subProc 0cc5b647-c1df-4637-891a-dec35c318584 100 | Out-Null
    powercfg /setdcvalueindex $s $subProc 0cc5b647-c1df-4637-891a-dec35c318583 4 | Out-Null
    powercfg /setdcvalueindex $s $subProc 0cc5b647-c1df-4637-891a-dec35c318584 0 | Out-Null
    # Max Frequency (DC only): E=2400 MHz, P=3200 MHz (AC uncapped=0)
    powercfg /setacvalueindex $s $subProc 75b0ae3f-bce0-45a7-8c89-c9611c25e100 0 | Out-Null
    powercfg /setacvalueindex $s $subProc 75b0ae3f-bce0-45a7-8c89-c9611c25e101 0 | Out-Null
    powercfg /setacvalueindex $s $subProc 75b0ae3f-bce0-45a7-8c89-c9611c25e102 0 | Out-Null
    powercfg /setdcvalueindex $s $subProc 75b0ae3f-bce0-45a7-8c89-c9611c25e100 2400 | Out-Null
    powercfg /setdcvalueindex $s $subProc 75b0ae3f-bce0-45a7-8c89-c9611c25e101 3200 | Out-Null
    powercfg /setdcvalueindex $s $subProc 75b0ae3f-bce0-45a7-8c89-c9611c25e102 3200 | Out-Null
    # Intel HWP PERFEPP: AC=0, DC=60
    foreach ($g in '36687f9e-e3a5-4dbf-b1dc-15eb381c6863','36687f9e-e3a5-4dbf-b1dc-15eb381c6864','36687f9e-e3a5-4dbf-b1dc-15eb381c6865') {
        powercfg /setacvalueindex $s $subProc $g 0 | Out-Null
        powercfg /setdcvalueindex $s $subProc $g 60 | Out-Null
    }
    # Cooling Policy: AC Active (1), DC Passive (0)
    powercfg /setacvalueindex $s $subProc 94d3a615-a899-4ac5-ae2b-e4d8f634367f 1 | Out-Null
    powercfg /setdcvalueindex $s $subProc 94d3a615-a899-4ac5-ae2b-e4d8f634367f 0 | Out-Null
    # USB Suspend, Intel iGPU, PCIe ASPM, Wi-Fi, Energy Saver
    powercfg /setacvalueindex $s 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0 | Out-Null
    powercfg /setdcvalueindex $s 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 1 | Out-Null
    powercfg /setacvalueindex $s 44f3beca-a7c0-460e-9df2-bb8b99e0cba6 3619c3f2-afb2-4afc-b0e9-e7fef372de36 2 | Out-Null
    powercfg /setdcvalueindex $s 44f3beca-a7c0-460e-9df2-bb8b99e0cba6 3619c3f2-afb2-4afc-b0e9-e7fef372de36 1 | Out-Null
    powercfg /setacvalueindex $s 501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 0 | Out-Null
    powercfg /setdcvalueindex $s 501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 2 | Out-Null
    powercfg /setacvalueindex $s 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 12bbebe6-58d6-4636-95bb-3217ef867c1a 0 | Out-Null
    powercfg /setdcvalueindex $s 19cbb8fa-5279-450e-9fac-8a3d5fedd0c1 12bbebe6-58d6-4636-95bb-3217ef867c1a 1 | Out-Null
    powercfg /setdcvalueindex $s de830923-a562-41af-a086-e3a2c6bad2da e69653ca-cf7f-4f05-aa73-cb833fa90ad4 100 | Out-Null
    powercfg /setactive $s | Out-Null
}

$taskName = 'NitroPowerGuard'
if (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) {
    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false
}

$action = New-ScheduledTaskAction -Execute $targetExe
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
$trigger.Delay = 'PT3S'
$principal = New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Seconds 0) -MultipleInstances IgnoreNew -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)

Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings | Out-Null
Start-ScheduledTask -TaskName $taskName

Write-Output "Installed and started NitroPowerGuard from: $targetExe"
