// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Drawing;
using System.Globalization;

namespace WindowGrid
{
    // Immutable. Bounds are also the fallback if a referenced zone was removed.
    internal sealed class ShortcutTarget
    {
        public readonly Guid LayoutId, ZoneId;
        public readonly Rectangle Bounds;

        public ShortcutTarget(Guid layoutId, Guid zoneId, Rectangle bounds)
        {
            LayoutId = layoutId;
            ZoneId = zoneId;
            Bounds = bounds;
        }

        public bool IsLinked { get { return LayoutId != Guid.Empty; } }

        public ShortcutTarget Refresh(LayoutOptions options)
        {
            if (!IsLinked) return this;
            ZoneLayout layout = options.Find(LayoutId);
            LayoutZone zone = layout == null ? null : layout.Zones.Find(item => item.Id == ZoneId);
            return zone == null ? Standalone(Bounds)
                : zone.Bounds == Bounds ? this : new ShortcutTarget(LayoutId, ZoneId, zone.Bounds);
        }

        public static ShortcutTarget Standalone(Rectangle area)
        {
            return new ShortcutTarget(Guid.Empty, Guid.Empty, area);
        }

        public bool SameAs(ShortcutTarget other)
        {
            return other != null && LayoutId == other.LayoutId && ZoneId == other.ZoneId && Bounds == other.Bounds;
        }

        public string ToIni()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:N}|{1:N}|{2}|{3}|{4}|{5}",
                LayoutId, ZoneId, Bounds.Left, Bounds.Top, Bounds.Right, Bounds.Bottom);
        }

        public static ShortcutTarget Parse(string text)
        {
            string[] parts = text.Split('|');
            Guid layout, zone;
            if (parts.Length != 6 || !Guid.TryParseExact(parts[0], "N", out layout) ||
                !Guid.TryParseExact(parts[1], "N", out zone) || (layout == Guid.Empty) != (zone == Guid.Empty)) return null;
            int[] edges = new int[4];
            for (int i = 0; i < edges.Length; i++)
            {
                if (!int.TryParse(parts[i + 2], NumberStyles.None, CultureInfo.InvariantCulture, out edges[i]) ||
                    edges[i] > ZoneLayout.Units) return null;
            }
            if (edges[0] >= edges[2] || edges[1] >= edges[3]) return null;
            return new ShortcutTarget(layout, zone, Rectangle.FromLTRB(edges[0], edges[1], edges[2], edges[3]));
        }
    }

    internal static class ShortcutEdits
    {
        public static bool UseLiveValue(QuickZone baseline, QuickZone draft, QuickZone live, bool replaceAll)
        {
            return !replaceAll && draft.SameAs(baseline) && !live.SameAs(baseline);
        }

        public static bool HasConflict(QuickZone baseline, QuickZone draft, QuickZone live, bool replaceAll)
        {
            return !live.SameAs(baseline) && !live.SameAs(draft) && (replaceAll || !draft.SameAs(baseline));
        }
    }
}
