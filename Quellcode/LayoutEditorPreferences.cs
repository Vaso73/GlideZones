// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;

namespace WindowGrid
{
    internal sealed class LayoutEditorPreferences
    {
        public Rectangle Bounds;
        public int SnapDivisions;
        public string CustomSnapFraction = "";

        public static string FilePath
        {
            get { return Path.Combine(Settings.DataDirectory, "LayoutEditor.ini"); }
        }

        public static LayoutEditorPreferences Read(string path)
        {
            var preferences = new LayoutEditorPreferences();
            if (!File.Exists(path)) return preferences;
            try
            {
                string[] lines = SafeIo.ReadLines(path, 4096);
                if (lines == null) return preferences;
                foreach (string line in lines)
                {
                    if (line.StartsWith("Bounds=", StringComparison.Ordinal))
                        preferences.Bounds = ReadBounds(line.Substring("Bounds=".Length));
                    else if (line.StartsWith("SnapDivisions=", StringComparison.Ordinal))
                    {
                        int divisions;
                        if (int.TryParse(line.Substring("SnapDivisions=".Length), NumberStyles.Integer,
                            CultureInfo.InvariantCulture, out divisions))
                            preferences.SnapDivisions = ZoneLayout.ValidateSnapDivisions(divisions);
                    }
                    else if (line.StartsWith("CustomSnapFraction=", StringComparison.Ordinal))
                    {
                        string fraction;
                        int position;
                        if (ZoneLayout.TryCustomSnapFraction(line.Substring("CustomSnapFraction=".Length), out fraction, out position))
                            preferences.CustomSnapFraction = fraction;
                    }
                }
            }
            catch (Exception ex) { Log.Write("Layout editor preferences", ex); }
            if (preferences.SnapDivisions == ZoneLayout.CustomSnapDivisions && preferences.CustomSnapFraction.Length == 0)
                preferences.SnapDivisions = ZoneLayout.CommonSnapDivisions;
            return preferences;
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string text = string.Format(CultureInfo.InvariantCulture, "Bounds={0},{1},{2},{3}{4}SnapDivisions={5}{4}CustomSnapFraction={6}{4}",
                Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height, Environment.NewLine, SnapDivisions, CustomSnapFraction);
            SafeIo.WriteText(path, text);
        }

        private static Rectangle ReadBounds(string value)
        {
            string[] parts = value.Split(',');
            if (parts.Length != 4) return Rectangle.Empty;
            var bounds = new int[4];
            for (int i = 0; i < bounds.Length; i++)
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out bounds[i]))
                    return Rectangle.Empty;
            if (bounds[2] <= 0 || bounds[3] <= 0 ||
                (long)bounds[0] + bounds[2] > int.MaxValue || (long)bounds[1] + bounds[3] > int.MaxValue)
                return Rectangle.Empty;
            return new Rectangle(bounds[0], bounds[1], bounds[2], bounds[3]);
        }

        public static Rectangle WorkingArea(Rectangle saved, Rectangle fallback, IEnumerable<Rectangle> areas)
        {
            Rectangle best = fallback;
            long largest = 0;
            foreach (Rectangle area in areas)
            {
                Rectangle overlap = Rectangle.Intersect(saved, area);
                long size = (long)overlap.Width * overlap.Height;
                if (size <= largest) continue;
                best = area;
                largest = size;
            }
            return best;
        }

        public static Rectangle FitWindow(Rectangle saved, Rectangle initial, Rectangle work, Size minimum)
        {
            Rectangle target = saved.IsEmpty ? initial : saved;
            Size size = new Size(Math.Min(work.Width, Math.Max(minimum.Width, target.Width)),
                Math.Min(work.Height, Math.Max(minimum.Height, target.Height)));
            if (!saved.IsEmpty && !work.IntersectsWith(saved))
                return new Rectangle(work.Left + (work.Width - size.Width) / 2, work.Top + (work.Height - size.Height) / 2,
                    size.Width, size.Height);
            return new Rectangle(Math.Max(work.Left, Math.Min(target.Left, work.Right - size.Width)),
                Math.Max(work.Top, Math.Min(target.Top, work.Bottom - size.Height)), size.Width, size.Height);
        }
    }
}
