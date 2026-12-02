// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Runtime.InteropServices;
using System.Text;

namespace WindowGrid
{
    /// <summary>Anzeigenamen für Tasten und Vergleich von Tastencodes (Strg/Umschalt/Alt egal ob links oder rechts).</summary>
    internal static class KeyNames
    {
        public const int Escape = 0x1B;

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetKeyNameText(int lParam, StringBuilder lpString, int cchSize);

        public static string Get(int vk)
        {
            switch (vk)
            {
                case 0x20: return Ui.Get(TextId.Space);
                case 0x11: return Ui.Get(TextId.Ctrl);
                case 0x10: return Ui.Get(TextId.Shift);
                case 0x12: return "Alt";
                case 0xA2: return Ui.Get(TextId.LeftCtrl);
                case 0xA3: return Ui.Get(TextId.RightCtrl);
                case 0xA0: return Ui.Get(TextId.LeftShift);
                case 0xA1: return Ui.Get(TextId.RightShift);
                case 0xA4: return Ui.Get(TextId.LeftAlt);
                case 0xA5: return Ui.Get(TextId.AltGr);
                case 0x5B: return Ui.Get(TextId.LeftWindows);
                case 0x5C: return Ui.Get(TextId.RightWindows);
                case 0x5D: return Ui.Get(TextId.MenuKey);
                case 0x14: return Ui.Get(TextId.CapsLock);
                case 0x09: return "Tab";
                case 0x0D: return Ui.Get(TextId.Enter);
                case 0x08: return Ui.Get(TextId.Backspace);
                case 0x2E: return Ui.Get(TextId.DeleteKey);
                case 0x2D: return Ui.Get(TextId.InsertKey);
                case 0x24: return Ui.Get(TextId.Home);
                case 0x23: return Ui.Get(TextId.End);
                case 0x21: return Ui.Get(TextId.PageUp);
                case 0x22: return Ui.Get(TextId.PageDown);
                case 0x25: return Ui.Get(TextId.LeftArrow);
                case 0x26: return Ui.Get(TextId.UpArrow);
                case 0x27: return Ui.Get(TextId.RightArrow);
                case 0x28: return Ui.Get(TextId.DownArrow);
                case 0x13: return Ui.Get(TextId.PauseKey);
                case 0x91: return Ui.Get(TextId.ScrollLock);
                case 0x2C: return Ui.Get(TextId.PrintScreen);
            }
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            try
            {
                uint sc = MapVirtualKey((uint)vk, 0);
                if (sc != 0)
                {
                    StringBuilder sb = new StringBuilder(64);
                    if (GetKeyNameText((int)(sc << 16), sb, sb.Capacity) > 0)
                    {
                        string n = sb.ToString();
                        return n.Length == 1 ? n.ToUpperInvariant() : n;
                    }
                }
            }
            catch { }
            return Ui.Get(TextId.KeyPrefix) + vk;
        }

        /// <summary>Passt der gedrückte Tastencode (aus dem Tastatur-Hook) zur eingestellten Taste?</summary>
        public static bool Matches(int configured, uint vk)
        {
            if (configured == (int)vk) return true;
            switch (configured)
            {
                case 0x11: return vk == 0xA2 || vk == 0xA3;
                case 0x10: return vk == 0xA0 || vk == 0xA1;
                case 0x12: return vk == 0xA4 || vk == 0xA5;
            }
            return false;
        }
    }
}