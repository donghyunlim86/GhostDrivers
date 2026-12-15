# Changelog

## v1.2.2

- The small Windows picture at the top of each tab now shrinks a little instead of disappearing when a long tab title leaves less room, as in German
- **Numbered names** no longer lists devices that are turned off or have a problem in Device Manager. Reinstalling would turn a disabled device back on, and a device with a problem doesn't start again, so the cleanup waited and then failed
- When Ghost Drivers was installed with winget or Scoop, it no longer checks for updates or replaces itself; the settings page says that updates come through winget or Scoop

## v1.2.1

- More room between the ghost, the title, the cards and the buttons on **Home**. In a short window, Home shrinks to fit
- Settings now says that Ghost Drivers is free and comes with no warranty
- **Numbered names**: devices that only come back after a restart, such as Microsoft Wi-Fi Direct Virtual Adapter, are cleaned up without the long wait, and the app asks you to restart. Devices that software creates and that may not come back at all (from the ROOT, SWD and SW enumerators, like VPN adapters) are no longer listed
- **Numbered names** also finds devices whose name doesn't match their Windows description (for example after changing the display language), such as Bluetooth Device (Personal Area Network) #2. A number that is part of the description itself is left alone

## v1.2.0

- **One-click update**: when there's a new version, an **Update** button appears above Settings. Press it, and the app downloads the new version, checks its signature and restarts. The check can be turned off in Settings
- New app icon: a bigger ghost with no background, easier to see at small sizes
- New **Home** tab: scan everything, see the counts and jump to a tab
- Each tab can be scanned on its own. The lists also update by themselves when you plug in or unplug a device, and after a removal. Your selection is kept
- Each tab shows what it cleans up, as a small picture of the Windows screen it comes from: Device Manager, Installed apps or the driver store
- Device class names now match Device Manager's own wording in each language
- New **Numbered names** tab: devices Windows renamed with #2, #3… because an old one was left behind. Pick a device to remove its same-name ghosts and reinstall it, so it gets the lowest free number. Network adapters can also get their connection name back ("Ethernet 2" → "Ethernet"). Nothing is selected for you, and devices Windows needs are never touched
- **Numbered names** also covers network names ("Network 2" → "Network"). Old network records are backed up before they're deleted
- New **Traces** tab: leftover UpperFilters and LowerFilters entries whose driver file is gone, which can stop a device from working (such as code 39 on a DVD drive), and COM port numbers that stay reserved without a device. Filters are always backed up first, and Windows' own filters are never touched
- Devices show when they were last connected. **Select older than 1 year** picks the ones you've likely stopped using
- Driver packages show their size, and Home shows how much space you can free
- Settings: **Back up drivers first** saves each driver to the `DriverBackup` folder next to the app before deleting it. **Restore** puts it back
- More settings: **App theme** (automatic, light or dark), **Scan when the app starts**, what counts as an old device, which devices **Select all** skips, and a button that opens the app's folder. Language and theme can go back to automatic, which follows Windows
- Fixed the switches in Settings going back to their defaults when the app restarts
- The ghost on Home is drawn as vectors, and its eyes and steering wheel follow your mouse. It floats gently, and gets busy while scanning
- Settings: **Add to Start menu**
- Just one file now: `GhostDrivers.ini` is created when you change a setting. Bluetooth devices are kept out of **Select all** from the start
- After a cleanup, a page lists what was removed and what wasn’t
- A coffee link at the bottom of Settings
- Faster: the app opens sooner, and long lists open and resize smoothly however many ghosts there are
- Removal logs are now kept in the `log` folder next to the app. Logs, reports and `GhostDrivers.ini` are easier to read, and follow the app’s language
- **Save report** on Home saves what was found as a text file, without your PC name or device IDs
- Command line: `/report` and `/remove` (see the README)
- Each tab says what it's for under its title
- The scan shows five even steps, and finding apps is about five times faster
- Fixed devices already removed by an app's uninstaller showing as "Not found" failures, and removed rows staying on the Devices tab
- Removed items now leave the list right away, and the counts update. Items that failed stay, with the reason

## v1.1.0

- Devices and driver packages are removed together: deleting a driver package also removes the ghost devices that use it, and removing devices also deletes the driver packages no other device uses. No more "remove it on the Devices tab first"
- Driver packages: no greyed-out rows, a device-class icon on each row, "Newer version installed" instead of "Old version"
- The confirm dialog lists what is removed along with your selection
- Scan progress: a progress bar, the item being checked, and three steps (devices, driver packages, apps) with live counts
- Start screen: the app no longer scans on launch. Press **Scan** to begin; nothing is removed until you confirm
- More breathing room in the navigation pane
- Start screen title is a driving pun in each language ("Pull over, ghost drivers.")
- App icon: a flatter ghost with glass eyes
- 10 languages: English, Deutsch, Español, Français, Português (Brasil), Русский, 日本語, 한국어, 简体中文, 繁體中文. The first run follows the Windows display language (English if it isn't one of these). Pick another in Settings; it's saved to `GhostDrivers.ini`
- Less text on screen: long notes moved into info (ⓘ) tooltips or next to the item they're about
- Settings: new Language option
- Nothing is selected at start (old versions are no longer pre-selected)
- **Remove** only acts on the tab you're looking at; clean up one tab at a time
- A driver used by a ghost device can be deleted only after that device is removed
- `ExcludeClass` / `ExcludeName` in `GhostDrivers.ini` now exclude items from **Select all**
- The 16px pixel-art icon now has white eyes (the palette was mixing up `W` and `w`)

## v1.0.0 — Ghost Drivers

First release.

- Cleans up disconnected devices, leftover apps and unused driver packages from one window
- System restore point before removing, removal log, `GhostDrivers.ini` settings
- Windows 11 Fluent design, light and dark mode
- App icon: a ghost holding a steering wheel
  - 48px and up: Liquid Glass style (thick edge highlights, multi-color gradients, refraction and blur of the layers behind)
  - 20–40px: flat colors
  - 16px: pixel art
- Icon tools: `tools/make-icon.ps1`, `tools/build-icon.ps1`

## v0.9 — RemoveGhosts (preview)

- First build, before the app was named. Same screens and features as v1.0, with a line-art icon
- Download from the [v0.9 release](../../releases/tag/v0.9); the source is at tag `v0.9` (the exe's embedded version reads 2.0.0)