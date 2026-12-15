<p align="center"><img src="docs/banner.png" width="800" alt="Three little ghosts: one drives, one is low on coffee, one is happy with a full cup"></p>

# Ghost Drivers

A small, free Windows app that finds the devices you unplugged long ago, and the drivers and apps they left behind, and helps you clear them out.

<p align="center"><a href="../../releases/latest"><img src="https://img.shields.io/badge/Download-latest%20release-0067C0?style=for-the-badge&logo=windows&logoColor=white" alt="Download the latest release"></a> <a href="https://donghyunlim86.github.io/GhostDrivers/"><img src="https://img.shields.io/badge/Website-ghost%20drivers-E83A55?style=for-the-badge" alt="Visit the website"></a></p>

<p align="center"><img src="docs/screens/home.webp" width="800" alt="The Home screen of Ghost Drivers"></p>

## Hi there

I'm not a developer. I'm a Korean industrial designer who just loves building PCs.

I swap parts all the time, and Windows remembers every single one. Device Manager fills up with greyed-out devices I don't even own anymore. Removing them one by one took forever, so I made this little app for myself, with a lot of help from AI.

I enjoyed making it so much that I kept going, and here we are. If it's useful to you too, that makes me really happy.

I'm still learning, so there are surely things I got wrong. If you find one, please tell me in [Issues](../../issues). I'd be grateful.

## What it does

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
- Keeps Bluetooth devices out of **Select all**, so they stay paired. You can choose other device types or names in Settings
- Windows 11 Fluent design, light and dark mode
- 10 languages: English, Deutsch, Español, Français, Português (Brasil), Русский, 日本語, 한국어, 简体中文, 繁體中文. The first run follows your Windows display language

## Usage

1. Download `GhostDrivers.exe` from the [latest release](../../releases/latest) and put it in a folder of its own.
   Or with [Scoop](https://scoop.sh): `scoop bucket add ghostdrivers https://github.com/donghyunlim86/GhostDrivers` and then `scoop install ghostdrivers`. Scoop keeps it up to date with `scoop update ghostdrivers`.
2. Run it. It asks for administrator rights (needed to remove devices and drivers).
3. Press **Scan**. Pick what to remove on each tab and press **Remove**. Nothing is selected at start, and the confirm dialog lists everything that goes with your selection.

> The app isn't code-signed yet, so Windows may warn you about an unknown publisher. The source is all here if you'd like to check it or build it yourself.
>
> Removing devices can't be undone. Turning on **Create a restore point first** in Settings is recommended.
> When you reconnect hardware, Windows Update usually reinstalls its driver.

### Command line

For cleaning up several PCs. Run it from an elevated prompt; it opens no window.

```
GhostDrivers.exe /report [file]
GhostDrivers.exe /remove devices|drivers|all [/olderthan days] [/restorepoint] [/backup]
```

`/report` saves what was found and removes nothing. `/remove` removes **without asking**, except what you keep out of **Select all** in Settings. Use `start /wait` to wait for it and get the exit code: 0 done, 1 some items failed, 2 wrong command, 3 no restore point, 4 scan failed.

## Build

Builds with the C# compiler that ships with Windows (.NET Framework 4.x). Nothing to install.

```
build.cmd
```

| Path | Contents |
|---|---|
| `src/` | C# source, window layout (`MainWindow.xaml`), themes, `Strings.<language>.xaml` text |
| `assets/` | App icon sources (glass / flat / 16px pixel art; `icon-glass.svg` is the version with a background, for banners) |
| `tools/build-icon.ps1` | Icon sources → `src/app.ico` |
| `tools/check-strings.ps1` | Checks every language for missing text |
| `tools/make-key.ps1`, `tools/sign.ps1` | Make the update key, sign a release |

After editing the icon, run `tools\build-icon.ps1` and then `build.cmd`.

## Coffee

Ghost Drivers is free. If it helped you and you feel like buying me a coffee, the ghost and I will be very thankful.

<a href="https://ko-fi.com/donghyunlim86/?hidefeed=true&widget=true&embed=true"><img src="docs/coffee.png" width="800" alt="Your coffee keeps this app going. Support me on Ko-fi"></a>

## Credits

I couldn't have done this without people who share what they know. Finding the ghost devices is based on Trentent Tye's post [remove ghost devices natively with powershell](https://trentent.github.io/2017/06/28/remove-ghost-devices-natively-with-powershell).

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

[MIT](LICENSE)

Ghost Drivers is free and comes with no warranty. The developer isn't liable for any problems or damage caused by using it.
