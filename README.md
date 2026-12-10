<p align="center"><img src="docs/readme-hero.png" width="800" alt="Ghost Drivers"></p>

<p align="center"><a href="../../releases/latest"><img src="https://img.shields.io/badge/Download-latest%20release-0067C0?style=for-the-badge&logo=windows&logoColor=white" alt="Download the latest release"></a></p>

# Ghost Drivers

**Pull over, ghost drivers.**
A Windows tool that rounds up **ghost devices, leftover apps and unused driver packages**, and removes them from one window.

## Why this exists

I'm an industrial designer, not a developer. By day I shape things you can hold in your hand.
By night I build PCs. I swap graphics cards, try three mice in a week, and reinstall chipset drivers because a forum post said it would shave 2 ms off DPC latency.

Every part I ever plugged in left something behind. Open Device Manager, choose **View › Show hidden devices**, and it turns into a graveyard: old GPUs, a dozen USB headsets, a Bluetooth dongle from 2019. Windows remembers every one of them and keeps their drivers around, just in case.

Right-clicking them away one by one got old, so I sat down with an AI and built the tool I wanted. Ghost Drivers finds the ghosts, shows you what each one left behind, and clears them out. Nothing is removed until you say so.

So this one's a gift for everyone who can't stand the sight of those greyed-out hidden devices.

## Features

- **Devices**: lists devices that aren't connected anymore, grouped by type
- **Apps**: cleans up apps whose uninstall failed or left traces behind
- **Driver packages**: deletes third-party driver packages (oem*.inf) that no device uses, including old versions replaced by newer ones
- **Numbered names**: cleans up the numbers Windows adds, like "#2" on a device or "Network 2"
- **Traces**: removes leftover device filters that can stop a device from working, and frees COM ports that stay reserved without a device
- Shows when each device was **last connected**, and how much **disk space** each driver package takes
- Can **back up drivers** before deleting them, and restore them later
- Devices and their drivers go together: delete a driver package and the ghost devices that use it go with it. A driver still used by a connected device is never touched
- Can create a **system restore point** before removing (off by default, turn it on in Settings)
- **Updates itself** when you press Update. It only installs versions signed by the author. The check on GitHub when the app starts can be turned off in Settings
- Writes a removal log to the `log` folder next to the app
- `GhostDrivers.ini` lets you keep device types or names out of **Select all** (e.g. Bluetooth)
- Windows 11 Fluent design, light and dark mode
- 10 languages: English, Deutsch, Español, Français, Português (Brasil), Русский, 日本語, 한국어, 简体中文, 繁體中文. The first run follows your Windows display language

## Usage

1. Download `GhostDrivers.exe` and `GhostDrivers.ini` from the [latest release](../../releases/latest) and put them in the same folder.
2. Run it. It asks for administrator rights (needed to remove devices and drivers).
3. Press **Scan**. Pick what to remove on each tab and press **Remove**. Nothing is selected at start, and the confirm dialog lists everything that goes with your selection.

> Removing devices can't be undone. Turning on **Create a restore point first** in Settings is recommended.
> When you reconnect hardware, Windows Update usually reinstalls its driver.

### Command line

For cleaning up several PCs. Run it from an elevated prompt; it opens no window.

```
GhostDrivers.exe /report [file]
GhostDrivers.exe /remove devices|drivers|all [/olderthan days] [/restorepoint] [/backup]
```

`/report` saves what was found and removes nothing. `/remove` removes **without asking**, except what `GhostDrivers.ini` excludes. Use `start /wait` to wait for it and get the exit code: 0 done, 1 some items failed, 2 wrong command, 3 no restore point, 4 scan failed.

## Build

Builds with the C# compiler that ships with Windows (.NET Framework 4.x). Nothing to install.

```
build.cmd
```

| Path | Contents |
|---|---|
| `src/` | C# source, window layout (`MainWindow.xaml`), themes, `Strings.<language>.xaml` text |
| `assets/` | App icon sources (glass / flat / 16px pixel art) |
| `tools/build-icon.ps1` | Icon sources → `src/app.ico` |
| `tools/check-strings.ps1` | Checks every language for missing text |
| `tools/make-key.ps1`, `tools/sign.ps1` | Make the update key, sign a release |

After editing the icon, run `tools\build-icon.ps1` and then `build.cmd`.

## Support

Ghost Drivers is free. If it saved you an evening of right-clicking, a coffee keeps the next update coming.

<a href="https://ko-fi.com/donghyunlim86/?hidefeed=true&widget=true&embed=true"><img src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?style=for-the-badge&logo=kofi&logoColor=white" alt="Support on Ko-fi"></a>

## Credits

The ghost device detection approach is based on Trentent Tye's post [remove ghost devices natively with powershell](https://trentent.github.io/2017/06/28/remove-ghost-devices-natively-with-powershell).

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

[MIT](LICENSE)
