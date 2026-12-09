<p align="center"><img src="design/icon-history/05-size-tiers/icon-tiers.png" width="600" alt="Ghost Drivers icon"></p>

# Ghost Drivers

A Windows tool that finds and removes **ghost devices, leftover apps and unused driver packages**.
Clean up disconnected devices that show up greyed out in Device Manager, apps that stay listed after uninstalling, and driver packages nothing uses anymore, all from one window.

## Features

- **Devices**: lists devices that are not currently connected, grouped by type, and removes the ones you pick
- **Apps**: cleans up apps whose uninstall failed or that left traces behind
- **Driver packages**: deletes third-party driver packages (oem*.inf) that no device uses
- Creates a **system restore point** before removing (can be turned off in Settings)
- Writes a removal log to `GhostDrivers_date_time.log`
- `GhostDrivers.ini` lets you exclude device types or names from **Select all** (e.g. Bluetooth)
- Windows 11 Fluent design, light and dark mode
- English and Korean interface (English by default; switch in **Settings › Language**)

## Usage

1. Download `GhostDrivers.exe` and `GhostDrivers.ini` from [Releases](../../releases) and put them in the same folder.
2. Run it. It asks for administrator rights (needed to remove devices and drivers).
3. On each tab, pick what to remove and press **Remove**. Nothing is selected at start.
   The recommended order is **Devices → Apps → Driver packages**. A driver used by a ghost device can only be deleted after that device is removed.

> Removing devices cannot be undone. Keeping the restore point option on is recommended.

## Build

Builds with the C# compiler that ships with Windows (.NET Framework 4.x). Nothing to install.

```
build.cmd
```

| Path | Contents |
|---|---|
| `src/` | C# source, window layout (`MainWindow.xaml`), themes |
| `assets/` | App icon sources (glass / flat / 16px pixel art) |
| `tools/build-icon.ps1` | Icon sources → `src/app.ico` |
| `design/icon-history/` | How the icon was designed |
| `versions/` | Earlier versions |

After editing the icon, run `tools\build-icon.ps1` and then `build.cmd`.

## Credits

The ghost device detection approach is based on Trentent Tye's post [remove ghost devices natively with powershell](https://trentent.github.io/2017/06/28/remove-ghost-devices-natively-with-powershell).

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

[MIT](LICENSE)