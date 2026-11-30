# SerialSpy

A tiny Windows tray utility that watches for serial (COM) ports and opens
[SimplySerial](https://github.com/fasteddy516/SimplySerial) on them with one double-click.

## What it does

- Lives in the notification area. The icon shows the current number of COM ports.
- Pops a notification when a port is attached or removed, including the device's own name
  (for example `COM7 — ArduPilot MAVLink (USB Serial Device) [1209:5741]`).
- Left-click the tray icon to open a compact list of ports: port, device name, driver description,
  VID:PID and manufacturer. Ports that appeared in the last two minutes are shown bold.
- Double-click a port (or press Enter) to open SimplySerial at the default baud rate (115200).
- Right-click a port to open it at another rate, or to copy the port name / details.
- Clicking a "port connected" notification opens that port straight away.
- Tray menu: default baud rate, **Start with Windows**, Refresh, About, Exit.

SimplySerial runs in a new Windows Terminal window when `wt.exe` is available, otherwise in a plain console.

## Requirements

- Windows 10/11, .NET 8 Desktop Runtime (or build self-contained, see below).
- SimplySerial (`ss.exe`) on `PATH` or in `%APPDATA%\SimplySerial`.
- Windows Terminal (optional).

## Build

```powershell
dotnet build -c Release
```

Single-file, framework-dependent executable:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

Add `--self-contained true` to bundle the runtime. The exe icon is `app.ico`;
regenerate it with `pwsh -File tools/make-icon.ps1`.

## How it works

- `SerialPortEnumerator` walks the *Ports (COM & LPT)* device class with SetupAPI, reads each
  device's `PortName`, friendly name, hardware IDs and the USB bus-reported product string.
- `DeviceChangeWatcher` is a hidden window that listens for `WM_DEVICECHANGE`; changes are
  debounced (700 ms) and then the port list is re-enumerated and diffed.
- `TerminalLauncher` runs `wt.exe -w new new-tab --title "..." ss.exe -com:N -baud:RATE`.
- Settings live in `%LOCALAPPDATA%\SerialSpy\settings.json`.
- A second launch of the exe just asks the running instance to show its port list.
