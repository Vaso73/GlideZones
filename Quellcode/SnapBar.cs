// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Diagnostics;

namespace WindowGrid
{
    /// <summary>Öffnet die Windows-Einstellungen für Andocklayouts.</summary>
    internal static class SnapBar
    {
        /// <summary>Windows-Einstellungen → System → Multitasking öffnen.</summary>
        public static void OpenWindowsSettings()
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:multitasking") { UseShellExecute = true }); }
            catch { }
        }
    }
}