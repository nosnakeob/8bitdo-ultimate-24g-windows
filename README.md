# BatteryPad for 8BitDo Ultimate 2.4G

[简体中文](README.zh-CN.md) · [Protocol notes](PROTOCOL.md) · [MIT](LICENSE)

Use the **original 8BitDo Ultimate 2.4G** over Bluetooth on Windows x64. BatteryPad shows the battery percentage reported by the pad, forwards input to a virtual Xbox 360 controller and can drive the two rumble motors independently.

| Connection | Input and battery | Rumble |
| --- | --- | --- |
| D mode, classic Bluetooth, `2DC8:3012`, firmware 2.04 | 11-byte report, ID `03` | Optional four-byte output, ID `A5` |
| USB cable, 2.4 GHz receiver, X mode | Outside this project's scope | — |
| Ultimate Bluetooth, Ultimate 2, 2C and other models | Not supported | — |

This is an independent community project. The physical input, battery field and Xbox-to-Bluetooth motor path were tested on Windows 11 with firmware 2.04 and a removable BARROT Bluetooth 5.4 adapter, including in-game rumble in *Arknights: Endfield*. The standalone tray UI and general-purpose setup scripts were added for this release. Other adapters and firmware versions are unverified.

## Build and run

1. Install .NET Framework 4.8 and use the [official ViGEmBus driver](https://github.com/nefarius/ViGEmBus/releases). ViGEmBus is retired and archived. Review that dependency before installing. The build never installs drivers.
2. Switch the controller to D and use Bluetooth. The profile button below the star switches radio modes when held for five seconds. One vibration indicates Bluetooth. Hold the star for three seconds to pair, then choose **8BitDo Ultimate wireless** in Windows. See the [controller manual](https://download.8bitdo.com/Manual/Controller/Ultimate/Ultimate-2.4g-wireless-Controller.pdf).
3. From a source checkout, run the following in Windows PowerShell 5.1 or PowerShell 7.

```powershell
.\build.ps1 -Test
.\build\BatteryPad.exe --probe | Out-String
.\build\BatteryPad.exe
```

The build uses the Windows .NET Framework compiler and downloads the [ViGEm client 1.21.256](https://www.nuget.org/packages/Nefarius.ViGEm.Client/1.21.256) from NuGet with a pinned SHA-256. For offline builds pass `-Package <path-to-nupkg>`. Keep the client DLL beside the EXE. No firmware or drivers are bundled.

The tray number is the Bluetooth battery percentage. Hover for status. Right-click to exit. Start the bridge before launching a game. To run at sign-in, place a shortcut to the built EXE in `shell:startup`. Remove that shortcut to undo it.

| Command | Purpose |
| --- | --- |
| `--probe` | Check Bluetooth presence, free XInput slots and active motor report format. No device writes. |
| `--timing` | Observe report gaps for ten seconds. Move a stick for a meaningful sample. Idle values can be much longer. This does not measure end-to-end latency. |
| `--no-tray` | Forward input and rumble without displaying an icon. |
| `--stop` | Stop the running bridge in this login session. |

Pipe diagnostic output to `Out-String` in PowerShell because BatteryPad is a GUI executable. The bridge waits for exactly one matching controller and all four XInput slots to be free. While running it occupies one slot. It leaves the physical DirectInput device visible. If the game receives double input, turn off overlapping remappers or select only the Xbox pad in the game. No game files are modified.

## Optional rumble setup

**Read before changing anything.** The bridge works for input and charge without a registry edit. If `--probe` reports `Rumble format: True`, skip this section. Otherwise the controller's default Windows descriptor can block the actual motor report. The following procedure changes two bytes in each of two cached HID service records for this device. It does not flash the pad. Windows may regenerate these caches. A wrong descriptor can interrupt input or require re-pairing.

Use this only with a removable Bluetooth adapter and a single paired matching controller. Have a wired or non-Bluetooth keyboard and mouse available. Disconnecting the Bluetooth radio temporarily disconnects **all** its devices. Finish games and automation first. Do not unplug a USB hub or the controller's 2.4 GHz receiver by mistake.

1. With the controller paired, run `.\tools\ControllerCache.ps1 -Mode Check`. The stock layout is ID `05`, payload 4. Unknown or mismatched records cause the tool to stop. Preview changes with `-Mode Apply -WhatIf`.
2. Exit BatteryPad, turn off the pad, then unplug the **PC Bluetooth adapter**. Leave the pairing intact.
3. In an elevated Windows PowerShell opened in the repository, run `.\tools\ControllerCache.ps1 -Mode Apply` and review the prompt. It saves local copies under `%LOCALAPPDATA%\BatteryPad\Backup`, checks each write and attempts rollback on failure. Never upload cache backups.
4. Reinsert the adapter in its original port, turn on the controller, and run `.\build\BatteryPad.exe --probe | Out-String`. Look for `Rumble format: True`. Start BatteryPad normally and test a game with XInput vibration enabled. Reconnect the adapter even if the script failed.
5. **Undo** by repeating the offline procedure with `-Mode Restore`. If the service records have changed or disagree, do not force the edit. Keep your backup and re-pair if necessary. A controller-only reconnect did not reload the descriptor on the tested host.

## Credits

- [Moonlight TCL PR #5 by AntonisKoutsouras](https://github.com/pabragin/moonlight-tcl/pull/5) identified the model-specific motor packet. This project implements that protocol independently for Windows.
- [Ultimate 2.4G protocol research](https://github.com/alexandreafz/8bitdo-ultimate2-linux/blob/pr3-bluetooth/docs/ULTIMATE_24G.md) documents the Bluetooth battery field. [SDL GameControllerDB](https://github.com/mdqinc/SDL_GameControllerDB) helped check button assignments.
- [ViGEm.NET](https://github.com/nefarius/ViGEm.NET) provides the virtual Xbox API under its own license. BatteryPad is independent of 8BitDo and Microsoft.
