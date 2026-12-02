# GlideZones

GlideZones is a free, open-source, portable app for arranging windows on Windows 10 and 11. Donations through GitHub Sponsors and Ko-fi are optional.

Drag a window into a custom zone or use a grid to choose its position and size. Save layouts for reuse and assign a default layout to each monitor.

![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=flat-square&logo=windows11&logoColor=white)
![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Portable, no installer](https://img.shields.io/badge/Portable-no%20installer-7647C7?style=flat-square)
![Languages: English, German and Slovak](https://img.shields.io/badge/Languages-EN%20%7C%20DE%20%7C%20SK-7C480D?style=flat-square)
[![License: GPL-3.0-or-later](https://img.shields.io/badge/License-GPL--3.0--or--later-24654D?style=flat-square)](LICENSE)

[![GitHub Sponsors](https://img.shields.io/badge/GitHub-Sponsors-EA4AAA?style=flat-square&logo=githubsponsors&logoColor=white)](https://github.com/sponsors/Vaso73)
[![Ko-fi](https://img.shields.io/badge/Ko--fi-Buy%20me%20a%20coffee-FF5E5B?style=flat-square&logo=kofi&logoColor=white)](https://ko-fi.com/vaio73)

<p align="center">
  <img src="docs/images/glidezones-hero.png" alt="GlideZones illustration showing a window being dragged into a highlighted zone across two displays" width="960">
</p>

## 🚀 Get started

Download `GlideZones-Portable.zip` from the latest stable release or build the executable from source. [Build instructions](BUILD-PORTABLE.md) · [GitHub Releases](https://github.com/Vaso73/GlideZones/releases)

Run the executable from a writable folder. Click the GlideZones icon in the Windows notification area to open Settings.

## ✨ Features

| Feature | What you can do |
| --- | --- |
| ▦ **Free grid** | Select the cells a window should fill. Set grid density and spacing per monitor. |
| 🗂 **Saved layouts** | Start with a template, split or merge zones, and assign a default layout to a monitor. In a two-monitor setup, preview the target zone on either display. |
| 🪟 **Window picker** | Select a thumbnail of another open window to fill an available zone or the remaining rectangle beside a grid placement. |
| ↶ **Undo** | Restore the previous position and size with **Undo last window move** in the tray menu. |
| ⊞ **Windows Snap** | Keep the built-in Windows Snap feature enabled. When Windows snaps a window, that placement takes precedence. |

## ⌨️ Quick start

- **Use the grid.** Drag a window by its title bar. Hold **Space** to choose the starting cell, release **Space**, then drag across the cells and release the mouse.
- **Use a saved layout.** Open **Window layouts**, choose or edit a template, assign a monitor, select **Apply**, then **Save**. While dragging, press **Z** or pause briefly to open the gallery. On two monitors, hover over the destination monitor name before dropping the window into a zone.
- **Fill a free area.** When the window picker appears, select a thumbnail. Press **Esc** to dismiss the picker.

## 🖼️ Screenshots

### Layout gallery while dragging

<p align="center">
  <img src="docs/screenshots/layout-gallery.png" alt="GlideZones layout gallery during a drag, with the selected zone highlighted on the desktop" width="960">
</p>

Pause during a drag to open the gallery near the pointer. Hover over a zone in a layout to preview where the window will land.

### Window picker

<p align="center">
  <img src="docs/screenshots/window-picker.png" alt="GlideZones window picker showing thumbnails of open windows beside a window already placed in the left zone" width="960">
</p>

After placing a window, select a thumbnail to fill the free zone or press **Esc** to dismiss the picker.

### Grid settings

<p align="center">
  <img src="docs/screenshots/grid-settings.png" alt="GlideZones grid settings in Slovak, showing 12 columns, 8 rows, and a per-monitor grid option" width="760">
</p>

*Grid settings. Set the number of rows and columns, adjust the gap between windows, or configure a separate grid for a monitor.*

## ⚙️ Settings and updates

GlideZones stores settings in the `GlideZones-Portable` folder next to the executable. Under **General**, you can exclude apps, select the interface language, or enable **Start with Windows**. The language can follow the Windows display language or be set to English, German, or Slovak.

GlideZones checks for a stable update shortly after startup and offers to install it. You can also select **About → Check now**. Updates are free and available without an account. If you prefer a manual update, close GlideZones and replace the executable with the one from the release. Keep the adjacent `GlideZones-Portable` folder to preserve your settings. Open **About → Guide** for the in-app help.

## 📜 Origin and license

GlideZones is a modified version of WindowGrid, originally © 2026 Günther Schoder. The GlideZones fork was prepared on 2 December 2026 and is available under GPL-3.0-or-later. [Original WindowGrid project](https://github.com/WestMc002/WindowGrid) · [License](LICENSE) · [Build instructions](BUILD-PORTABLE.md)

## ❤️ Support

If GlideZones helps you organize your windows, you can support its development through GitHub Sponsors or Ko-fi.

[![GitHub Sponsors](https://img.shields.io/badge/GitHub-Sponsors-EA4AAA?style=flat-square&logo=githubsponsors&logoColor=white)](https://github.com/sponsors/Vaso73)
[![Ko-fi](https://img.shields.io/badge/Ko--fi-Buy%20me%20a%20coffee-FF5E5B?style=flat-square&logo=kofi&logoColor=white)](https://ko-fi.com/vaio73)
