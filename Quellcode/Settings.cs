// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace WindowGrid
{
    /// <summary>Programmdaten. AppInfo.Version erzeugt die Erstellen.bat in Quellcode\VersionInfo.cs.</summary>
    public static partial class AppInfo
    {
        public const string Name = "GlideZones";
        public const string PortableName = Name + " Portable";
        public const string PortableFolder = Name + "-Portable";
        public const string IconResourceName = Name + ".ico";
#if WINDOWGRID_PREVIEW
        internal static readonly bool IsPreview = true;
#else
        internal static readonly bool IsPreview = false;
#endif

#if WINDOWGRID_PORTABLE
        internal static readonly bool IsPortable = true;
#else
        internal static readonly bool IsPortable = false;
#endif

        public static string ExeDirectory
        {
            get { return Path.GetDirectoryName(typeof(AppInfo).Assembly.Location); }
        }

        /// <summary>
        /// Version für die Anzeige. In den Screenshots (--screenshots) nur Haupt.Neben, damit sich die Bilder
        /// nicht mit jedem Build ändern.
        /// </summary>
        public static string ShownVersion
        {
            get
            {
                if (!Demo.Active) return Version;
                string[] p = Version.Split('.');
                return p.Length >= 2 ? p[0] + "." + p[1] : Version;
            }
        }
    }

    /// <summary>
    /// Einstellungen der portablen Version liegen in GlideZones-Portable neben der Programmdatei.
    /// </summary>
    internal sealed class Settings
    {
        public int Columns = 12;
        public int Rows = 8;
        public int Gap = 8;
        public int Dim = 35;
        public bool UseSystemAccent = false;
        public Color CustomColor = Color.FromArgb(111, 75, 195);
        public bool ShowSize = true;
        public bool ShowMargins = true;
        public bool Animate = true;
        public bool ResizeEnabled = true;
        public int ResizeKey = 0x20;   // Leertaste
        public bool MoveEnabled = true;
        public int MoveKey = 0x11;     // Strg (links oder rechts)
        public bool CenterEnabled = true;
        public bool AskElevated = true;
        public int CenterKey = 0x43;   // C
        public bool KeepOldTask = false;   // alte Aufgabe "WindowGrid" in der Aufgabenplanung behalten (nicht mehr fragen)
        public int SnapBarOriginal = -1;          // historischer INI-Wert für die Kompatibilität
        public QuickZone[] Zones = QuickZone.Defaults();
        public RectangleF LastSelection = RectangleF.Empty; // in % des Arbeitsbereichs
        public bool Paused = false;
        public bool FirstRun = true;
        public UiLanguage Language = UiLanguage.Auto;
        public bool NavPinned = true;   // Navigation im Einstellungsfenster angepinnt (ausgeklappt)
        public bool ZoneHotkeys = true;           // Strg+Win+Alt+1–9 setzt das aktive Fenster auf die Schnellzone
        public string Excluded = "";              // Programme ohne Raster: Prozessnamen ohne .exe, mit Semikolon getrennt
        public List<MonitorGrid> Monitors = new List<MonitorGrid>(); // eigenes Raster je Monitor (sonst Spalten/Zeilen)

        public LayoutOptions Layout = new LayoutOptions();

        private static string _filePath;

        public Color Accent
        {
            get { return UseSystemAccent ? Theme.SystemAccent : CustomColor; }
        }

        public Settings Clone()
        {
            Settings s = new Settings();
            s.CopyFrom(this);
            return s;
        }

        public void CopyFrom(Settings o)
        {
            Columns = o.Columns; Rows = o.Rows; Gap = o.Gap; Dim = o.Dim;
            UseSystemAccent = o.UseSystemAccent; CustomColor = o.CustomColor;
            ShowSize = o.ShowSize; ShowMargins = o.ShowMargins; Animate = o.Animate;
            ResizeEnabled = o.ResizeEnabled; ResizeKey = o.ResizeKey;
            MoveEnabled = o.MoveEnabled; MoveKey = o.MoveKey;
            CenterEnabled = o.CenterEnabled; CenterKey = o.CenterKey;
            AskElevated = o.AskElevated;
            KeepOldTask = o.KeepOldTask;
            SnapBarOriginal = o.SnapBarOriginal;
            Zones = new QuickZone[o.Zones.Length];
            for (int i = 0; i < o.Zones.Length; i++) Zones[i] = o.Zones[i].Clone();
            LastSelection = o.LastSelection;
            Layout = o.Layout.Clone();
            Paused = o.Paused; FirstRun = o.FirstRun;
            ZoneHotkeys = o.ZoneHotkeys;
            NavPinned = o.NavPinned;
            Language = o.Language;
            Excluded = o.Excluded ?? "";
            Monitors = new List<MonitorGrid>();
            foreach (MonitorGrid m in o.Monitors) Monitors.Add(m.Clone());
        }

        // ------------------------------------------------------------------ Ausnahmen und Raster je Monitor

        /// <summary>Liste der Ausnahmen bereinigen: ohne Pfad und ".exe", ohne Doppelte, mit "; " getrennt.</summary>
        public static string NormalizeExcluded(string text)
        {
            List<string> names = new List<string>();
            foreach (string raw in (text ?? "").Split(';', ',', '\n', '\r'))
            {
                string n = raw.Trim().Trim('"');
                int slash = Math.Max(n.LastIndexOf('\\'), n.LastIndexOf('/'));
                if (slash >= 0) n = n.Substring(slash + 1);
                if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                n = n.Trim();
                if (n.Length == 0) continue;
                if (!names.Exists(x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase))) names.Add(n);
            }
            return string.Join("; ", names.ToArray());
        }

        /// <summary>true, wenn das Programm (Prozessname ohne .exe) vom Raster ausgenommen ist.</summary>
        public bool IsExcluded(string processName)
        {
            if (string.IsNullOrEmpty(processName) || string.IsNullOrEmpty(Excluded)) return false;
            foreach (string raw in Excluded.Split(';'))
                if (string.Equals(raw.Trim(), processName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Gerätename eines Bildschirms (z. B. \\.\DISPLAY1), ohne angehängte Nullzeichen.</summary>
        public static string DeviceName(Screen screen)
        {
            string n = screen != null ? screen.DeviceName ?? "" : "";
            int zero = n.IndexOf('\0');
            if (zero >= 0) n = n.Substring(0, zero);
            return n.Trim();
        }

        /// <summary>Eigenes Raster dieses Monitors (null = es gelten Spalten/Zeilen).</summary>
        public MonitorGrid GridFor(string device)
        {
            foreach (MonitorGrid m in Monitors)
                if (string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase)) return m;
            return null;
        }

        /// <summary>Ordner der Laufzeitdaten.</summary>
        public static string DataDirectory
        {
            get
            {
                if (AppInfo.IsPortable) return Path.Combine(AppInfo.ExeDirectory, AppInfo.PortableFolder);
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    AppInfo.IsPreview ? AppInfo.Name + "-Preview" : AppInfo.Name);
            }
        }

        /// <summary>Einstellungsdatei im Laufzeitordner.</summary>
        public static string DataPath
        {
            get { return Path.Combine(DataDirectory, AppInfo.Name + ".ini"); }
        }

        /// <summary>Frühere Orte: neben der EXE (portabel, bis 1.41) und %APPDATA%\WindowGrid (Ersatz bei schreibgeschütztem Ordner).</summary>
        private static string[] OldPaths
        {
            get
            {
                return new[]
                {
                    Path.Combine(AppInfo.ExeDirectory, "WindowGrid.ini"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WindowGrid", "WindowGrid.ini")
                };
            }
        }

        /// <summary>
        /// Übernimmt eine WindowGrid.ini vom früheren Ort nach %LOCALAPPDATA%\WindowGrid und löscht die alte Datei,
        /// damit es nur noch eine gibt. Klappt das Kopieren nicht, wird die alte Datei weiter gelesen.
        /// </summary>
        private static string MigrateOldFile()
        {
            foreach (string old in OldPaths)
            {
                if (!File.Exists(old)) continue;
                try
                {
                    Directory.CreateDirectory(DataDirectory);
                    File.Copy(old, DataPath, false);
                    try { File.Delete(old); } catch { } // z. B. Ordner ohne Schreibrechte: alte Datei bleibt, wird aber nicht mehr gelesen
                    return DataPath;
                }
                catch { return old; }
            }
            return null;
        }

        public static Settings Load()
        {
            string path = File.Exists(DataPath) ? DataPath : (AppInfo.IsPreview || AppInfo.IsPortable ? null : MigrateOldFile());
            if (path == null)
            {
                if (AppInfo.IsPortable)
                {
                    string previousPreview = Path.Combine(AppInfo.ExeDirectory, "ZoneLace-Portable", "ZoneLace.ini");
                    Settings previous = File.Exists(previousPreview) ? LoadFrom(previousPreview) : null;
                    if (previous != null)
                    {
                        // Let the usual first-run save write a copy to the new profile.
                        previous.FirstRun = true;
                        return previous;
                    }
                }
                Settings fresh = new Settings();
                if (!AppInfo.IsPreview && !AppInfo.IsPortable) fresh.ImportOldWindowGrid();
                return fresh;
            }
            _filePath = path;
            Settings s = new Settings();
            try
            {
                string text = ReadLimited(path);
                if (text == null) Log.Write("Einstellungen laden", "Die Einstellungsdatei ist größer als 1 MB und wird nicht gelesen.");
                else s.ParseText(text);
            }
            catch (Exception ex) { Log.Write("Einstellungen laden", ex); }
            return s;
        }

        /// <summary>Einstellungsdatei mit einem einzigen Öffnen und höchstens 1 MB lesen; null, wenn sie größer ist.</summary>
        private static string ReadLimited(string path)
        {
            return SafeIo.ReadText(path, 1024 * 1024);
        }

        /// <summary>Einstellungen aus einer anderen Datei lesen (Import). null, wenn die Datei keine WindowGrid.ini ist.</summary>
        public static Settings LoadFrom(string path)
        {
            try
            {
                // Datei von außen: einmal öffnen, höchstens 1 MB lesen (eine WindowGrid.ini hat nur wenige KB)
                // und genau diesen Text prüfen und einlesen
                string text = ReadLimited(path);
                if (text == null) return null;
                bool hasGrid;
                Dictionary<string, string> values = ReadIniValues(text, out hasGrid);
                if (!hasGrid || !values.ContainsKey("Columns")) return null;
                Settings s = new Settings();
                s.ParseValues(values);
                s.FirstRun = false;
                return s;
            }
            catch (Exception ex)
            {
                Log.Write("Einstellungen importieren", ex);
                return null;
            }
        }

        // English keys are canonical. Keep German aliases for files from earlier builds.
        private static readonly Dictionary<string, string> LegacyIniKeys =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Columns", "Spalten" },
            { "Rows", "Zeilen" },
            { "Gap", "Abstand" },
            { "Dim", "Abdunkelung" },
            { "UseSystemAccent", "WindowsAkzentfarbe" },
            { "CustomColor", "EigeneFarbe" },
            { "ShowSize", "GroesseAnzeigen" },
            { "ShowMargins", "AbstaendeAnzeigen" },
            { "Animate", "Animation" },
            { "ResizeEnabled", "GroesseAktiv" },
            { "ResizeKey", "TasteGroesse" },
            { "MoveEnabled", "VerschiebenAktiv" },
            { "MoveKey", "TasteVerschieben" },
            { "CenterEnabled", "ZentrierenAktiv" },
            { "CenterKey", "TasteZentrieren" },
            { "AskElevated", "AdminRueckfrage" },
            { "KeepOldTask", "AlteAufgabeBehalten" },
            { "OriginalSnapLayouts", "AndocklayoutsVorher" },
            { "LastSelection", "LetzteAuswahl" },
            { "Paused", "Pausiert" },
            { "FirstRun", "ErsterStart" },
            { "NavPinned", "NavigationAngepinnt" },
            { "ZoneHotkeys", "SchnellzonenTasten" },
            { "ExcludedApps", "Ausnahmen" },
        };

        private static Dictionary<string, string> ReadIniValues(string text, out bool hasGrid)
        {
            hasGrid = false;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var reader = new StringReader(text))
            {
                string raw;
                while ((raw = reader.ReadLine()) != null)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == ';') continue;
                    if (line[0] == '[')
                    {
                        if (string.Equals(line, "[Grid]", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(line, "[Raster]", StringComparison.OrdinalIgnoreCase)) hasGrid = true;
                        continue;
                    }
                    int equals = line.IndexOf('=');
                    if (equals > 0) values[line.Substring(0, equals).Trim()] = line.Substring(equals + 1).Trim();
                }
            }
            foreach (var alias in LegacyIniKeys)
            {
                string value;
                if (!values.ContainsKey(alias.Key) && values.TryGetValue(alias.Value, out value)) values[alias.Key] = value;
            }
            return values;
        }

        private void ParseText(string text)
        {
            bool hasGrid;
            ParseValues(ReadIniValues(text, out hasGrid));
        }

        private void ParseValues(Dictionary<string, string> values)
        {
            Settings s = this;
            s.Columns = GetInt(values, "Columns", s.Columns, 1, 100);
            s.Rows = GetInt(values, "Rows", s.Rows, 1, 100);
            s.Gap = GetInt(values, "Gap", s.Gap, 0, 64);
            s.Dim = GetInt(values, "Dim", s.Dim, 0, 80);
            s.UseSystemAccent = GetBool(values, "UseSystemAccent", s.UseSystemAccent);
            s.CustomColor = GetColor(values, "CustomColor", s.CustomColor);
            s.ShowSize = GetBool(values, "ShowSize", s.ShowSize);
            s.ShowMargins = GetBool(values, "ShowMargins", s.ShowMargins);
            s.Animate = GetBool(values, "Animate", s.Animate);
            // ältere Einträge (Leertaste/Strg) werden noch gelesen
            s.ResizeEnabled = GetBool(values, "ResizeEnabled", GetBool(values, "Leertaste", s.ResizeEnabled));
            s.ResizeKey = GetInt(values, "ResizeKey", s.ResizeKey, 7, 254);
            s.MoveEnabled = GetBool(values, "MoveEnabled", GetBool(values, "Strg", s.MoveEnabled));
            s.MoveKey = GetInt(values, "MoveKey", s.MoveKey, 7, 254);
            s.CenterEnabled = GetBool(values, "CenterEnabled", s.CenterEnabled);
            s.CenterKey = GetInt(values, "CenterKey", s.CenterKey, 7, 254);
            s.AskElevated = GetBool(values, "AskElevated", s.AskElevated);
            s.KeepOldTask = GetBool(values, "KeepOldTask", s.KeepOldTask);
            s.SnapBarOriginal = GetInt(values, "OriginalSnapLayouts", s.SnapBarOriginal, -1, 1);
            for (int i = 0; i < s.Zones.Length; i++)
            {
                string z;
                if (values.TryGetValue("Zone" + (i + 1), out z))
                {
                    QuickZone q = QuickZone.Parse(z);
                    if (q != null)
                    {
                        q.NormalizeDefaultName(i);
                        s.Zones[i] = q;
                    }
                }
            }
            string last;
            if (values.TryGetValue("LastSelection", out last)) s.LastSelection = ParseRect(last);
            s.Paused = GetBool(values, "Paused", s.Paused);
            s.FirstRun = GetBool(values, "FirstRun", s.FirstRun);
            s.NavPinned = GetBool(values, "NavPinned", s.NavPinned);
            string language;
            if (values.TryGetValue("Language", out language)) s.Language = Ui.ParseLanguage(language);
            s.ZoneHotkeys = GetBool(values, "ZoneHotkeys", s.ZoneHotkeys);
            string excluded;
            if (values.TryGetValue("ExcludedApps", out excluded)) s.Excluded = NormalizeExcluded(excluded);
            s.Layout = new LayoutOptions();
            s.Layout.Read(values);
            for (int i = 0; i < s.Zones.Length; i++)
            {
                string target;
                if (values.TryGetValue("ShortcutTarget" + (i + 1), out target))
                    s.Zones[i].SetTarget(ShortcutTarget.Parse(target), s.Layout);
            }
            s.Monitors.Clear();
            for (int i = 1; i <= 16; i++)
            {
                string mon;
                if (!values.TryGetValue("Monitor" + i, out mon)) continue;
                MonitorGrid mg = MonitorGrid.Parse(mon);
                if (mg != null && s.GridFor(mg.Device) == null) s.Monitors.Add(mg);
            }
        }

        /// <summary>Übernimmt beim ersten Start die Rasterwerte aus der alten WindowGrid.settings, falls vorhanden.</summary>
        private void ImportOldWindowGrid()
        {
            string[] candidates =
            {
                Path.Combine(AppInfo.ExeDirectory, "WindowGrid.settings")
            };
            foreach (string c in candidates)
            {
                try
                {
                    // automatischer Zugriff auf den Programmordner: nur lokal ohne Umleitung, höchstens 1 MB
                    if (!SafeIo.IsLocalUnredirected(c) || !File.Exists(c)) continue;
                    string json = SafeIo.ReadText(c, 1024 * 1024); // ein Öffnen, Grenze beim Lesen
                    if (json == null) continue;
                    Match mx = Rx.Match(json, "\"GridX\"\\s*:\\s*(\\d+)");
                    Match my = Rx.Match(json, "\"GridY\"\\s*:\\s*(\\d+)");
                    if (mx.Success && my.Success)
                    {
                        Columns = Math.Max(1, Math.Min(100, int.Parse(mx.Groups[1].Value)));
                        Rows = Math.Max(1, Math.Min(100, int.Parse(my.Groups[1].Value)));
                        if (Columns > 24 || Rows > 24) Gap = 0;
                    }
                    Match mc = Rx.Match(json, "\"ColorStart\"\\s*:\\s*\"#([0-9A-Fa-f]{8})\"");
                    if (mc.Success)
                    {
                        int argb = int.Parse(mc.Groups[1].Value, NumberStyles.HexNumber);
                        CustomColor = Color.FromArgb(255, Color.FromArgb(argb));
                    }
                    return;
                }
                catch { }
            }
        }

        public bool Save()
        {
            string text = ToIni();
            string[] targets = _filePath != null && _filePath != DataPath ? new[] { DataPath, _filePath } : new[] { DataPath };
            Exception last = null;
            foreach (string t in targets)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(t));
                    SafeIo.WriteText(t, text);
                    _filePath = t;
                    return true;
                }
                catch (Exception ex) { last = ex; }
            }
            Log.Write("Einstellungen speichern", last);
            return false;
        }

        /// <summary>Einstellungen in eine andere Datei schreiben (Export).</summary>
        public void SaveTo(string path)
        {
            SafeIo.WriteText(path, ToIni());
        }

        /// <summary>Inhalt der WindowGrid.ini.</summary>
        public string ToIni()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; " + AppInfo.Name + " " + AppInfo.Version + " - Settings");
            sb.AppendLine("[Grid]");
            sb.AppendLine("Columns=" + Columns);
            sb.AppendLine("Rows=" + Rows);
            sb.AppendLine("Gap=" + Gap);
            sb.AppendLine("[Controls]");
            sb.AppendLine("; Virtual key codes (32 = Space, 17 = Ctrl, 16 = Shift, 18 = Alt)");
            sb.AppendLine("ResizeEnabled=" + B(ResizeEnabled));
            sb.AppendLine("ResizeKey=" + ResizeKey);
            sb.AppendLine("MoveEnabled=" + B(MoveEnabled));
            sb.AppendLine("MoveKey=" + MoveKey);
            sb.AppendLine("CenterEnabled=" + B(CenterEnabled));
            sb.AppendLine("CenterKey=" + CenterKey);
            sb.AppendLine("AskElevated=" + B(AskElevated));
            sb.AppendLine("[Appearance]");
            sb.AppendLine("Dim=" + Dim);
            sb.AppendLine("UseSystemAccent=" + B(UseSystemAccent));
            sb.AppendLine("CustomColor=#" + CustomColor.R.ToString("X2") + CustomColor.G.ToString("X2") + CustomColor.B.ToString("X2"));
            sb.AppendLine("ShowSize=" + B(ShowSize));
            sb.AppendLine("ShowMargins=" + B(ShowMargins));
            sb.AppendLine("Animate=" + B(Animate));
            sb.AppendLine("[General]");
            sb.AppendLine("Language=" + Language);
            sb.AppendLine("Paused=" + B(Paused));
            sb.AppendLine("KeepOldTask=" + B(KeepOldTask));
            sb.AppendLine("; Previous Windows setting, retained for compatibility");
            sb.AppendLine("OriginalSnapLayouts=" + SnapBarOriginal);
            sb.AppendLine("[QuickZones]");
            sb.AppendLine("; Name|Left|Top|Right|Bottom as percentages of the work area");
            for (int i = 0; i < Zones.Length; i++)
            {
                QuickZone zone = Zones[i];
                if (zone.Target != null)
                {
                    zone = zone.Clone();
                    zone.SetTarget(zone.Target, Layout);
                }
                sb.AppendLine("Zone" + (i + 1) + "=" + zone.ToIni());
                if (zone.Target != null) sb.AppendLine("ShortcutTarget" + (i + 1) + "=" + zone.Target.ToIni());
            }
            sb.AppendLine("LastSelection=" + RectToIni(LastSelection));
            sb.AppendLine("FirstRun=" + B(FirstRun));
            sb.AppendLine("NavPinned=" + B(NavPinned));
            sb.AppendLine("; Ctrl+Win+Alt+1 through 9 places the active window in a quick zone (1 = yes)");
            sb.AppendLine("ZoneHotkeys=" + B(ZoneHotkeys));
            sb.AppendLine("[Exclusions]");
            sb.AppendLine("; Excluded apps: process names without .exe, separated by semicolons");
            sb.AppendLine("ExcludedApps=" + (Excluded ?? ""));
            sb.AppendLine("[Monitors]");
            sb.AppendLine("; Per-monitor grid: DeviceName|Columns|Rows. Unlisted monitors use the main grid.");
            // nach Gerätename sortiert, damit die Reihenfolge der Einträge keine Rolle spielt
            List<MonitorGrid> sorted = new List<MonitorGrid>(Monitors);
            sorted.Sort(delegate (MonitorGrid a, MonitorGrid b) { return string.Compare(a.Device, b.Device, StringComparison.OrdinalIgnoreCase); });
            for (int i = 0; i < sorted.Count; i++) sb.AppendLine("Monitor" + (i + 1) + "=" + sorted[i].ToIni());
            Layout.Write(sb);
            return sb.ToString();
        }

        private static string B(bool b) { return b ? "1" : "0"; }

        private static string RectToIni(RectangleF r)
        {
            if (r.IsEmpty) return "";
            CultureInfo c = CultureInfo.InvariantCulture;
            return r.Left.ToString("0.###", c) + "|" + r.Top.ToString("0.###", c) + "|" + r.Right.ToString("0.###", c) + "|" + r.Bottom.ToString("0.###", c);
        }

        private static RectangleF ParseRect(string s)
        {
            string[] p = (s ?? "").Split('|');
            if (p.Length != 4) return RectangleF.Empty;
            float l, t, r, b;
            CultureInfo c = CultureInfo.InvariantCulture;
            if (!float.TryParse(p[0], NumberStyles.Float, c, out l) || !float.TryParse(p[1], NumberStyles.Float, c, out t) ||
                !float.TryParse(p[2], NumberStyles.Float, c, out r) || !float.TryParse(p[3], NumberStyles.Float, c, out b)) return RectangleF.Empty;
            if (r <= l || b <= t) return RectangleF.Empty;
            return RectangleF.FromLTRB(l, t, r, b);
        }

        private static int GetInt(Dictionary<string, string> v, string key, int def, int min, int max)
        {
            string s;
            int i;
            if (v.TryGetValue(key, out s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out i))
                return Math.Max(min, Math.Min(max, i));
            return def;
        }

        private static bool GetBool(Dictionary<string, string> v, string key, bool def)
        {
            string s;
            if (!v.TryGetValue(key, out s)) return def;
            s = s.ToLowerInvariant();
            return s == "1" || s == "true" || s == "ja";
        }

        private static Color GetColor(Dictionary<string, string> v, string key, Color def)
        {
            string s;
            if (!v.TryGetValue(key, out s)) return def;
            s = s.TrimStart('#');
            int rgb;
            if (s.Length == 6 && int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            return def;
        }
    }

    /// <summary>Eigenes Raster eines Monitors (Gerätename wie \\.\DISPLAY2).</summary>
    internal sealed class MonitorGrid
    {
        public string Device;
        public int Columns, Rows;

        public MonitorGrid(string device, int columns, int rows)
        {
            Device = device;
            Columns = Math.Max(1, Math.Min(100, columns));
            Rows = Math.Max(1, Math.Min(100, rows));
        }

        public MonitorGrid Clone() { return new MonitorGrid(Device, Columns, Rows); }

        public string ToIni() { return Device + "|" + Columns + "|" + Rows; }

        public static MonitorGrid Parse(string s)
        {
            string[] p = (s ?? "").Split('|');
            int c, r;
            if (p.Length != 3 || p[0].Trim().Length == 0 || !int.TryParse(p[1], out c) || !int.TryParse(p[2], out r)) return null;
            return new MonitorGrid(p[0].Trim(), c, r);
        }
    }

    /// <summary>Schnellzone: Bereich in Prozent des Arbeitsbereichs (unabhängig von der Rasterfeinheit).</summary>
    internal sealed class QuickZone
    {
        public string Name;
        public int Left, Top, Right, Bottom;
        public ShortcutTarget Target { get; private set; }
        public bool IsLinked { get { return Target != null && Target.IsLinked; } }

        public QuickZone(string name, int l, int t, int r, int b)
        {
            Name = name; Left = l; Top = t; Right = r; Bottom = b;
        }

        public QuickZone Clone() { return new QuickZone(Name, Left, Top, Right, Bottom) { Target = Target }; }

        public bool SameAs(QuickZone other)
        {
            return Name == other.Name && Left == other.Left && Top == other.Top &&
                Right == other.Right && Bottom == other.Bottom &&
                (Target == null ? other.Target == null : Target.SameAs(other.Target));
        }

        public void SetTarget(ShortcutTarget target, LayoutOptions layouts)
        {
            Target = target == null ? null : target.Refresh(layouts);
            if (Target == null) return;
            RectangleF area = ZoneLayout.InPercent(Target.Bounds);
            Left = (int)Math.Round(area.Left); Top = (int)Math.Round(area.Top);
            Right = (int)Math.Round(area.Right); Bottom = (int)Math.Round(area.Bottom);
        }

        public void Detach(LayoutOptions layouts)
        {
            if (IsLinked) SetTarget(ShortcutTarget.Standalone(Target.Refresh(layouts).Bounds), layouts);
        }

        public RectangleF Fraction(LayoutOptions layouts)
        {
            return Target == null ? RectangleF.FromLTRB(Left, Top, Right, Bottom)
                : ZoneLayout.InPercent(Target.Refresh(layouts).Bounds);
        }

        public string LinkDescription(LayoutOptions options)
        {
            if (!IsLinked) return "";
            ZoneLayout layout = options.Find(Target.LayoutId);
            if (layout == null) return "";
            int index = layout.Zones.FindIndex(zone => zone.Id == Target.ZoneId);
            return index < 0 ? "" : layout.Name + " · " + Ui.Get(TextId.LayoutZoneNumber, index + 1);
        }

        public bool IsValid
        {
            get { return Target == null ? Right > Left && Bottom > Top : Target.Bounds.Width > 0 && Target.Bounds.Height > 0; }
        }

        private static readonly TextId[] DefaultNames =
        {
            TextId.ZoneLeftHalf, TextId.ZoneRightHalf, TextId.ZoneMiddleThird,
            TextId.ZoneLeftThird, TextId.ZoneRightThird, TextId.ZoneLeftTwoThirds,
            TextId.ZoneRightTwoThirds, TextId.ZoneCenter, TextId.ZoneFullScreen
        };

        public string DisplayName(int index)
        {
            TextId id = DefaultNames[index];
            return Name == Ui.English(id) ? Ui.Get(id) : Name;
        }

        public void NormalizeDefaultName(int index)
        {
            TextId id = DefaultNames[index];
            if (Name == Ui.German(id)) Name = Ui.English(id);
        }

        public static QuickZone[] Defaults()
        {
            return new QuickZone[]
            {
                new QuickZone(Ui.English(DefaultNames[0]), 0, 0, 50, 100),
                new QuickZone(Ui.English(DefaultNames[1]), 50, 0, 100, 100),
                new QuickZone(Ui.English(DefaultNames[2]), 33, 0, 67, 100),
                new QuickZone(Ui.English(DefaultNames[3]), 0, 0, 33, 100),
                new QuickZone(Ui.English(DefaultNames[4]), 67, 0, 100, 100),
                new QuickZone(Ui.English(DefaultNames[5]), 0, 0, 67, 100),
                new QuickZone(Ui.English(DefaultNames[6]), 33, 0, 100, 100),
                new QuickZone(Ui.English(DefaultNames[7]), 20, 10, 80, 90),
                new QuickZone(Ui.English(DefaultNames[8]), 0, 0, 100, 100)
            };
        }

        public string ToIni()
        {
            return (Name ?? "").Replace("|", "/") + "|" + Left + "|" + Top + "|" + Right + "|" + Bottom;
        }

        public static QuickZone Parse(string s)
        {
            string[] p = (s ?? "").Split('|');
            if (p.Length != 5) return null;
            int l, t, r, b;
            if (!int.TryParse(p[1], out l) || !int.TryParse(p[2], out t) || !int.TryParse(p[3], out r) || !int.TryParse(p[4], out b)) return null;
            l = Math.Max(0, Math.Min(100, l)); t = Math.Max(0, Math.Min(100, t));
            r = Math.Max(0, Math.Min(100, r)); b = Math.Max(0, Math.Min(100, b));
            return new QuickZone(p[0].Trim(), l, t, r, b);
        }
    }
}