# MKS CAN Control

This app controls `MKS SERVO42D/57D_CAN` motors over a CANable-style `slcan` adapter on Windows.
It now includes:

- a simple WinForms desktop UI for connect, status reads, parameter reads, home, stop, and motion
- the original CLI for scripted control

## Manual Review

The implementation is based on these parts of `MKS SERVO42&57D_CAN User Manual V1.0.6.pdf`:

- CAN frame format: standard 11-bit CAN ID, payload checksum `CRC = (CAN ID + byte1 + ... + byteN) & 0xFF`
- Status reads:
  - `0x30` encoder carry + value
  - `0x31` axis (addition)
  - `0x32` speed
  - `0x34` IO status
  - `0x3A` En state
  - `0x3D` release protection
  - `0x3E` protection state
- Setup:
  - `0x82` set work mode
  - `0x83` set working current
  - `0x8C` set response/active mode
  - `0x90` set home parameters
  - `0x91` go home
  - `0x92` set current axis to zero
  - `0x94` no-limit home parameters
  - `0x9A` power-on zero mode
  - `0x9D` En-triggered zeroing / position protection
- Motion:
  - `0xF7` emergency stop
  - `0xF6` speed mode
  - `0xFD` relative motion by pulses
  - `0xFE` absolute motion by pulses
  - `0xF4` relative motion by axis
  - `0xF5` absolute motion by axis

Important manual note: Part 6 run commands require the motor to be in a serial work mode, so use `SR_OPEN`, `SR_CLOSE`, or `SR_VFOC`.

## Setup

1. Copy `mkscan.example.json` to `mkscan.json`.
2. Edit the COM port, CAN bitrate, and CAN ID.
3. Connect your adapter and motor.
4. Build the app:

```powershell
dotnet build
```

5. Launch the desktop UI:

```powershell
dotnet run
```

## Easy Run From `motor`

If you want to run the app from `C:\Users\SA-SI-GFWP6G3\Documents\omr\motor` without changing into the project folder, use these helper scripts:

Build:

```powershell
.\build-app.ps1
```

Open the desktop UI:

```powershell
.\run-ui.ps1
```

Run a CLI command:

```powershell
.\run-cli.ps1 read-speed
```

Another CLI example:

```powershell
.\run-cli.ps1 speed-run --dir ccw --speed 320 --acc 2
```

You can also run directly with `dotnet` from the `motor` folder:

```powershell
dotnet run --project .\MksCanControl\MksCanControl.csproj
```

CLI with direct `dotnet`:

```powershell
dotnet run --project .\MksCanControl\MksCanControl.csproj -- read-speed
```

## Examples

Read current speed with the CLI:

```powershell
dotnet run -- read-speed
```

Set serial FOC mode:

```powershell
dotnet run -- set-mode --mode sr-vfoc
```

Run in speed mode:

```powershell
dotnet run -- speed-run --dir ccw --speed 320 --acc 2
```

Relative move by axis:

```powershell
dotnet run -- move-rel-axis --speed 600 --acc 2 --axis 0x4000
```

Go home:

```powershell
dotnet run -- home
```

Immediate stop:

```powershell
dotnet run -- estop
```

## Notes

- The transport assumes a CANable-style `slcan` adapter over a serial COM port.
- The built-in bitrate mapping uses standard `slcan` presets for `125`, `250`, `500`, and `1000` kbps.
- Broadcast or group-address commands should be run with `--expect-response false`, because the manual states those addresses do not reply.
- The UI reads friendly decoded values for common parameters such as work mode, work current, response mode, home settings, zero mode, and protection settings.
