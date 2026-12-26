# NitroPowerGuard

Lightweight (~30 KB), zero-service Windows tray daemon for **Acer Nitro** laptops (`ANV15-51` tested) that talks directly to Acer's `ROOT\WMI` Embedded Controller (`AcerGamingFunction` & `BatteryControl`).

Replaces heavy OEM/third-party control centers with instant, event-driven **AC vs. Battery** switching, a calibrated AC smart fan curve, 80%/100% battery charge limiting, automatic display refresh-rate switching, OBS GPU pinning, and optional MSI Afterburner profile switching.

## Features

- **Zero background bloat:** Single ~45 KB compiled `.NET Framework 4.x` executable (no WebView2/Electron, no Windows service, no third-party drivers).
- **Acer Nitro V 15 Dashboard UI:** Click/double-click the angular Nitro **N** tray icon to open a matte-obsidian (`#0B0D12`) dashboard with diagonal lid etching, Nitro crimson (`#E61E2A`) & electric cyan (`#00D8FF`) accents, chamfered buttons, live circular CPU/GPU thermal gauges, and a live dual fan-curve plot. When hidden to tray on battery, the UI timer stops completely (`0%` idle wakeups).
- **Event-driven AC / Battery switching** (`SystemEvents.PowerModeChanged`):
  - **Plugged in (AC):** Acer EC `Turbo` (`0x050B` with automatic fallback to `0x040B` when firmware rejects `0x050B`), calibrated Smart Fan Curve, `144 Hz` (configurable), OBS pinned to dGPU (`GpuPreference=2;`), optional MSI Afterburner `-profile1` (applied & exited cleanly so zero tray polling remains).
  - **On battery (DC):** Acer EC `Quiet` (`0x000B` with fallback to `0x010B`), EC `Auto` fans (**polling timer stops completely** for `0%` CPU wakeups on battery), `60 Hz` (configurable), OBS pinned to iGPU (`GpuPreference=1;`), optional MSI Afterburner `-profile3`.
- **Battery Health Limit (`BatteryControl` WMI):** 80% / 100% toggle using the 5-byte `uReservedIn` buffer required by newer Acer Nitro BIOS/MOF revisions.
- **Safety first:** Fail-safe restores EC `Auto` fan control immediately on sensor read error, write error, app exit, or Windows logoff/shutdown.
- **Dark Nitro-themed Tray Menu:** Live hover tooltip & status line (temps, RPMs, mode), **Open Nitro Dashboard**, manual **Power Mode** (`Auto`, `Turbo`, `Balanced`, `Quiet`), **Fan Control** (`Smart`, `EC Auto`, `Max`), **Battery Limit** (`80%`, `100%`), **Re-sync Now**, and **Open Log**.

## Default AC Smart Fan Curve

Linear interpolation with a `3%` deadband and `30 s` EC latch heartbeat (`0x00C30009`):

| CPU Temp | CPU Fan | | GPU Temp | GPU Fan |
|---:|---:|---|---:|---:|
| `45°C` | `15%` | | `45°C` | `15%` |
| `58°C` | `30%` | | `56°C` | `30%` |
| `70°C` | `52%` | | `66°C` | `50%` |
| `80°C` | `72%` | | `75°C` | `70%` |
| `88°C` | `88%` | | `82°C` | `88%` |
| `93°C` | `98%` | | `87°C` | `98%` |

*(On battery, the polling timer stops and the laptop's EC manages fans natively.)*

## Measured Results (`ANV15-51`, i7-13620H + RTX 4050 6 GB)

- **AC — FurMark 2 `furmark-vk` 1080p (60s):**
  - Stock / Balanced (`70 W` EC cap): `6,318` (`105 FPS`, `1,804 MHz`, CPU fan `5,644 RPM` / GPU fan `5,390 RPM`)
  - **NitroPowerGuard Turbo (`75 W` EC cap):** **`6,529` (+3.3%, `108 FPS`, `1,855 MHz`, CPU fan `4,045 RPM` / GPU fan `7,284 RPM`)**
- **AC — FurMark 2 `furmark-knot-vk` 1080p (45s):**
  - Stock / Balanced: `1,542` frames (`34 FPS`, hit `0x20` thermal slowdown)
  - **NitroPowerGuard Turbo:** **`1,597` frames (+3.6%, `35 FPS`, `2,415 MHz`, zero `0x20` thermal slowdown)**
- **DC — Battery Goldilocks (`2.4 GHz E / 3.2 GHz P`, `Boost = 3 Efficient Enabled`, `EPP = 60`):**
  - Settled idle drain: **`9.83 W`** (`~4.27 h @ 80%` / `~5.34 h @ 100%` on a `52.5 Wh` battery, RTX 4050 in `D3` sleep) — only `+0.20 W` above Turbo Off (`9.63 W`)
  - Compute efficiency: **`+79%` single-core** (`9.11` vs `5.09 MOPS`) and **`+82.5%` multi-core** (`116.47` vs `63.82 MOPS`, **`4.16 MOPS/W`**) vs Turbo Off

## Build & Install

No SDK or Visual Studio required — uses Windows' built-in `.NET Framework 4.x` compiler (`csc.exe`).

```powershell
# 1. Build dist\NitroPowerGuard.exe
.\scripts\build.ps1

# 2. Install as an elevated logon task (run PowerShell as Administrator)
.\scripts\install.ps1

# Optional: also apply the AC Max + DC Goldilocks Windows power plan split
.\scripts\install.ps1 -ApplyPowerPlan

# Uninstall and restore EC Auto fans (run as Administrator)
.\scripts\uninstall.ps1
```

## Configuration (`NitroPowerGuard.cfg`)

Created automatically next to `NitroPowerGuard.exe` on first launch (all keys optional):

```ini
PowerPolicy=Auto          # Auto | Turbo | Balanced | Quiet
FanPolicy=Smart           # Smart | Auto | Max
ChargeLimit=80            # 80 | 100
AcRefreshHz=144           # 0 to disable
DcRefreshHz=60            # 0 to disable
AfterburnerAcProfile=-profile1
AfterburnerDcProfile=-profile3
ObsAutoGpuSwitch=true
ObsPath=C:\Program Files\obs-studio\bin\64bit\obs64.exe
AfterburnerPath=C:\Program Files (x86)\MSI Afterburner\MSIAfterburner.exe
```

## License

MIT — see [LICENSE](LICENSE).
