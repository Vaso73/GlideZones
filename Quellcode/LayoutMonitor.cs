// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowGrid
{
    internal sealed class LayoutMonitor
    {
        public readonly Screen Screen;
        public readonly string Id;
        public readonly bool Stable;
        private readonly string _name;

        private LayoutMonitor(Screen screen, string id, string name, bool stable)
        {
            Screen = screen;
            Id = id;
            _name = name;
            Stable = stable;
        }

        public string Name { get { return _name; } }

        public string DescribeSizeAndPosition()
        {
            Rectangle bounds = Screen.Bounds;
            return bounds.Width + " × " + bounds.Height + "  (" + bounds.X + ", " + bounds.Y + ")";
        }

        public override string ToString()
        {
            return Name + "  ·  " + DescribeSizeAndPosition();
        }

        public static LayoutMonitor FromScreen(Screen screen)
        {
            string adapter = Settings.DeviceName(screen);
            string id = null, name = null;
            bool ambiguous = false;
            for (uint index = 0; index < 32; index++)
            {
                var device = new DisplayDevice { Size = Marshal.SizeOf(typeof(DisplayDevice)) };
                if (!EnumDisplayDevices(adapter, index, ref device, GetMonitorInterface)) break;
                if ((device.Flags & Active) == 0 || string.IsNullOrEmpty(device.Id)) continue;
                if (id != null && !string.Equals(id, device.Id, StringComparison.OrdinalIgnoreCase))
                    ambiguous = true;
                id = device.Id;
                name = device.Description;
            }
            return !ambiguous && id != null
                ? new LayoutMonitor(screen, id, string.IsNullOrEmpty(name) ? adapter : name, true)
                : new LayoutMonitor(screen, "display:" + Environment.MachineName + ":" + adapter, adapter, false);
        }

        public static Dictionary<string, LayoutMonitor> Attached()
        {
            var monitors = new Dictionary<string, LayoutMonitor>(StringComparer.OrdinalIgnoreCase);
            var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Screen screen in Screen.AllScreens)
            {
                LayoutMonitor monitor = FromScreen(screen);
                if (duplicates.Contains(monitor.Id)) continue;
                if (monitors.ContainsKey(monitor.Id))
                {
                    monitors.Remove(monitor.Id);
                    duplicates.Add(monitor.Id);
                }
                else monitors.Add(monitor.Id, monitor);
            }
            return monitors;
        }

        private const uint GetMonitorInterface = 1;
        private const uint Active = 1;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayDevice
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string RegistryKey;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayDevices(string adapter, uint index, ref DisplayDevice device, uint flags);
    }
}
