// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace WindowGrid
{
    internal sealed class LayoutAddress
    {
        public readonly string Monitor;
        public readonly Guid Layout, Zone;

        public LayoutAddress(string monitor, Guid layout, Guid zone)
        {
            Monitor = monitor;
            Layout = layout;
            Zone = zone;
        }

        public bool SameZone(LayoutAddress other)
        {
            return other != null && Layout == other.Layout && Zone == other.Zone &&
                string.Equals(Monitor, other.Monitor, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal sealed class LayoutHistory
    {
        private const int MaxEntries = 128;
        private const string Header = "WindowGrid layout history 1";
        private readonly List<KeyValuePair<string, LayoutAddress>> _entries = new List<KeyValuePair<string, LayoutAddress>>();

        public LayoutAddress Find(string app)
        {
            foreach (KeyValuePair<string, LayoutAddress> item in _entries)
                if (string.Equals(item.Key, app, StringComparison.OrdinalIgnoreCase)) return item.Value;
            return null;
        }

        public bool Put(string app, LayoutAddress address)
        {
            LayoutAddress previous = Find(app);
            if (address.SameZone(previous) && string.Equals(_entries[0].Key, app, StringComparison.OrdinalIgnoreCase))
                return false;
            _entries.RemoveAll(item => string.Equals(item.Key, app, StringComparison.OrdinalIgnoreCase));
            _entries.Insert(0, new KeyValuePair<string, LayoutAddress>(app, address));
            if (_entries.Count > MaxEntries) _entries.RemoveAt(MaxEntries);
            return true;
        }

        public bool Remove(string app)
        {
            return _entries.RemoveAll(item => string.Equals(item.Key, app, StringComparison.OrdinalIgnoreCase)) > 0;
        }

        public static LayoutHistory Read(string path)
        {
            var history = new LayoutHistory();
            if (!File.Exists(path)) return history;
            try
            {
                string[] lines = SafeIo.ReadLines(path, 1024 * 1024);
                if (lines == null || lines.Length == 0 || lines[0] != Header) return history;
                foreach (string line in lines.Skip(1))
                {
                    if (history._entries.Count >= MaxEntries) break;
                    string[] parts = line.Split('|');
                    string app, monitor;
                    Guid layout, zone;
                    if (parts.Length != 4 || !LayoutOptions.TryDecode(parts[0], 1024, out app) ||
                        !LayoutOptions.TryDecode(parts[1], 1024, out monitor) ||
                        !LayoutOptions.TryId(parts[2], out layout) || !LayoutOptions.TryId(parts[3], out zone) ||
                        history.Find(app) != null) continue;
                    history._entries.Add(new KeyValuePair<string, LayoutAddress>(app, new LayoutAddress(monitor, layout, zone)));
                }
            }
            catch (Exception ex) { Log.Write("Layout history", ex); }
            return history;
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string[] lines = _entries.Select(item =>
                LayoutOptions.Encode(item.Key) + "|" + LayoutOptions.Encode(item.Value.Monitor) + "|" +
                item.Value.Layout.ToString("N") + "|" + item.Value.Zone.ToString("N")).ToArray();
            SafeIo.WriteText(path, Header + Environment.NewLine + string.Join(Environment.NewLine, lines));
        }
    }
}
