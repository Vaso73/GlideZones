// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace WindowGrid
{
    internal sealed class LayoutZone
    {
        public readonly Guid Id;
        public Rectangle Bounds;

        public LayoutZone(Guid id, Rectangle bounds)
        {
            Id = id;
            Bounds = bounds;
        }
    }

    internal sealed class ZoneLayout
    {
        public const int Units = 1000;
        public const int OneThird = 333;
        public const int Half = 500;
        public const int TwoThirds = 667;
        public const int Minimum = 70;
        public const int MaxZones = 12;
        public const int MaxSnapDivisions = 12;
        public const int CommonSnapDivisions = 0;
        public const int NoSnapDivisions = -1;
        public const int CustomSnapDivisions = -2;
        public const int MaxNameLength = 48;
        private const string FractionDigits = "0123456789-";
        private const string NumeratorDigits = "⁰¹²³⁴⁵⁶⁷⁸⁹⁻";
        private const string DenominatorDigits = "₀₁₂₃₄₅₆₇₈₉₋";
        private static readonly Regex FractionInteger = new Regex(@"\A-?[0-9]+\z", RegexOptions.CultureInvariant);
        private static readonly Rectangle Whole = new Rectangle(0, 0, Units, Units);
        private static readonly Dictionary<string, string> FractionSymbols = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "1/2", "½" },
            { "1/3", "⅓" }, { "2/3", "⅔" },
            { "1/4", "¼" }, { "3/4", "¾" },
            { "1/5", "⅕" }, { "2/5", "⅖" }, { "3/5", "⅗" }, { "4/5", "⅘" },
            { "1/6", "⅙" }, { "5/6", "⅚" },
            { "1/7", "⅐" },
            { "1/8", "⅛" }, { "3/8", "⅜" }, { "5/8", "⅝" }, { "7/8", "⅞" },
            { "1/9", "⅑" }, { "1/10", "⅒" },
        };
        private static readonly SortedDictionary<int, string> CommonMarks = SnapMarks(CommonSnapDivisions);
        public static readonly IList<int> DividerStops = new List<int>(CommonMarks.Keys).AsReadOnly();

        public readonly Guid Id;
        public string Name;
        public readonly List<LayoutZone> Zones;

        public ZoneLayout(Guid id, string name, IEnumerable<LayoutZone> zones)
        {
            Id = id;
            Name = NormalizeName(name);
            Zones = zones.Select(zone => new LayoutZone(zone.Id, zone.Bounds)).ToList();
        }

        internal static string NormalizeName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Any(char.IsControl)) return name;
            string[] terms = name.Split('+');
            for (int i = 0; i < terms.Length; i++)
            {
                terms[i] = FormatFraction(terms[i].Trim());
                if (terms[i] == null) return name;
            }

            string normalized = string.Join(" + ", terms);
            return normalized.Length <= MaxNameLength ? normalized : string.Join("+", terms);
        }

        private static string FormatFraction(string term)
        {
            if (FractionSymbols.ContainsValue(term)) return term;
            string[] parts = term.Split('/', '⁄');
            if (parts.Length != 2) return null;

            string numerator = TranslateFractionDigits(parts[0].Trim().Replace('−', '-'), NumeratorDigits, FractionDigits);
            string denominator = TranslateFractionDigits(parts[1].Trim().Replace('−', '-'), DenominatorDigits, FractionDigits);
            if (!FractionInteger.IsMatch(numerator) || !FractionInteger.IsMatch(denominator) ||
                !denominator.Any(digit => digit >= '1' && digit <= '9')) return null;

            string symbol;
            if (FractionSymbols.TryGetValue(numerator + "/" + denominator, out symbol)) return symbol;
            return TranslateFractionDigits(numerator, FractionDigits, NumeratorDigits) + '⁄' +
                TranslateFractionDigits(denominator, FractionDigits, DenominatorDigits);
        }

        private static string TranslateFractionDigits(string value, string source, string destination)
        {
            var characters = value.ToCharArray();
            for (int i = 0; i < characters.Length; i++)
            {
                int index = source.IndexOf(characters[i]);
                if (index >= 0) characters[i] = destination[index];
            }
            return new string(characters);
        }

        public ZoneLayout Clone()
        {
            return new ZoneLayout(Id, Name, Zones);
        }

        public static ZoneLayout[] Defaults()
        {
            return new[]
            {
                Template(1, "50 / 50", Half),
                Template(2, "⅔ + ⅓", TwoThirds),
                Template(3, "⅓ + ⅓ + ⅓", OneThird, TwoThirds)
            };
        }

        // The INI keeps its original integer coordinates. The two third markers
        // use exact fractions when projected onto a monitor or preview.
        public static double Fraction(int position)
        {
            if (position == OneThird) return 1.0 / 3;
            if (position == TwoThirds) return 2.0 / 3;
            return position / (double)Units;
        }

        public static RectangleF InPercent(Rectangle area)
        {
            return RectangleF.FromLTRB(
                (float)(100 * Fraction(area.Left)), (float)(100 * Fraction(area.Top)),
                (float)(100 * Fraction(area.Right)), (float)(100 * Fraction(area.Bottom)));
        }

        public static ZoneLayout SingleZone(string name)
        {
            return new ZoneLayout(Guid.NewGuid(), name, new[] { new LayoutZone(Guid.NewGuid(), Whole) });
        }

        public static string DividerMark(int position)
        {
            string label;
            return CommonMarks.TryGetValue(position, out label) ? label : "";
        }

        public static int ValidateSnapDivisions(int divisions)
        {
            return divisions == NoSnapDivisions || divisions == CustomSnapDivisions ||
                (divisions >= 2 && divisions <= MaxSnapDivisions) ? divisions : CommonSnapDivisions;
        }

        public static bool TryCustomSnapFraction(string text, out string fraction, out int position)
        {
            fraction = "";
            position = 0;
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaxNameLength ||
                text.Any(c => char.IsSurrogate(c) || char.IsControl(c))) return false;

            string[] parts = text.Normalize(NormalizationForm.FormKC).Split('/', '⁄');
            uint numerator, denominator;
            if (parts.Length != 2 ||
                !uint.TryParse(parts[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out numerator) ||
                !uint.TryParse(parts[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out denominator) ||
                numerator == 0 || numerator >= denominator) return false;

            long scaled = (long)numerator * Units;
            if (scaled < (long)Minimum * denominator || scaled > (long)(Units - Minimum) * denominator)
                return false;

            position = (int)((scaled + denominator / 2) / denominator);
            fraction = numerator.ToString(CultureInfo.InvariantCulture) + "/" + denominator.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        public static SortedDictionary<int, string> SnapMarks(int divisions, string customFraction = null)
        {
            var marks = new SortedDictionary<int, string>();
            if (divisions == CommonSnapDivisions)
            {
                AddSnapMarks(marks, 3);
                AddSnapMarks(marks, 4);
            }
            else if (divisions >= 2 && divisions <= MaxSnapDivisions)
                AddSnapMarks(marks, divisions);
            else if (divisions == CustomSnapDivisions)
            {
                string fraction;
                int position;
                if (TryCustomSnapFraction(customFraction, out fraction, out position))
                    marks[position] = FormatFraction(fraction);
            }
            return marks;
        }

        private static void AddSnapMarks(IDictionary<int, string> marks, int divisions)
        {
            for (int part = 1; part < divisions; part++)
            {
                int a = divisions, b = part;
                while (b != 0)
                {
                    int remainder = a % b;
                    a = b;
                    b = remainder;
                }
                // Keep persisted zone coordinates in the existing 0–1000 format.
                int position = (part * Units + divisions / 2) / divisions;
                marks[position] = FormatFraction((part / a).ToString(CultureInfo.InvariantCulture) + "/" +
                    (divisions / a).ToString(CultureInfo.InvariantCulture));
            }
        }

        private static ZoneLayout Template(int slot, string name, params int[] stops)
        {
            var zones = new List<LayoutZone>();
            int left = 0;
            foreach (int right in stops.Concat(new[] { Units }))
            {
                zones.Add(new LayoutZone(new Guid(slot, 1, (short)zones.Count, new byte[8]),
                    Rectangle.FromLTRB(left, 0, right, Units)));
                left = right;
            }
            return new ZoneLayout(new Guid(slot, 0, 0, new byte[8]), name, zones);
        }

        public bool Split(int index, bool vertical)
        {
            if (index < 0 || index >= Zones.Count || Zones.Count >= MaxZones) return false;
            Rectangle area = Zones[index].Bounds;
            int size = vertical ? area.Width : area.Height;
            if (size < Minimum * 2) return false;
            int cut = (vertical ? area.Left : area.Top) + size / 2;
            Zones[index].Bounds = WithEdge(area, vertical, true, cut);
            Zones.Insert(index + 1, new LayoutZone(Guid.NewGuid(), WithEdge(area, vertical, false, cut)));
            return true;
        }

        public bool CanMerge(int keep, int remove)
        {
            if (keep < 0 || remove < 0 || keep >= Zones.Count || remove >= Zones.Count || keep == remove) return false;
            Rectangle a = Zones[keep].Bounds, b = Zones[remove].Bounds;
            Rectangle joined = Rectangle.Union(a, b);
            return joined.Width * joined.Height == a.Width * a.Height + b.Width * b.Height;
        }

        public bool Merge(int keep, int remove)
        {
            if (!CanMerge(keep, remove)) return false;
            Zones[keep].Bounds = Rectangle.Union(Zones[keep].Bounds, Zones[remove].Bounds);
            Zones.RemoveAt(remove);
            return true;
        }

        // Find both sides of the connected divider segment. A T junction can move
        // only with the rectangles on both sides that share its continuous edge.
        public LayoutDivider FindDivider(Point point, int toleranceX, int toleranceY)
        {
            DividerCandidate best = null;
            foreach (LayoutZone zone in Zones)
            {
                Rectangle area = zone.Bounds;
                TestDivider(ref best, true, point.X, point.Y, area.Right, area.Top, area.Bottom, toleranceX);
                TestDivider(ref best, false, point.Y, point.X, area.Bottom, area.Left, area.Right, toleranceY);
            }
            if (best == null) return null;

            var edges = new List<DividerEdge>();
            int start = best.Start, end = best.End;
            int before;
            do
            {
                before = edges.Count;
                foreach (LayoutZone zone in Zones)
                {
                    if (edges.Exists(edge => edge.Zone == zone)) continue;
                    Rectangle area = zone.Bounds;
                    int first = best.Vertical ? area.Left : area.Top;
                    int last = best.Vertical ? area.Right : area.Bottom;
                    if (first != best.Line && last != best.Line) continue;
                    int from = best.Vertical ? area.Top : area.Left;
                    int to = best.Vertical ? area.Bottom : area.Right;
                    if (from >= end || to <= start) continue;
                    edges.Add(new DividerEdge(zone, last == best.Line));
                    start = Math.Min(start, from);
                    end = Math.Max(end, to);
                }
            } while (edges.Count != before);

            if (!edges.Any(edge => edge.End) || !edges.Any(edge => !edge.End)) return null;
            return new LayoutDivider(best.Vertical, best.Line, edges);
        }

        private static void TestDivider(ref DividerCandidate best, bool vertical, int value, int along,
            int line, int start, int end, int tolerance)
        {
            if (line == Units || along < start || along > end) return;
            int distance = Math.Abs(value - line);
            if (distance > tolerance) return;
            float relative = distance / (float)Math.Max(1, tolerance);
            if (best == null || relative < best.Distance)
                best = new DividerCandidate { Vertical = vertical, Line = line, Start = start, End = end, Distance = relative };
        }

        private sealed class DividerCandidate
        {
            public bool Vertical;
            public int Line, Start, End;
            public float Distance;
        }

        internal static Rectangle WithEdge(Rectangle area, bool vertical, bool end, int value)
        {
            if (vertical)
                return Rectangle.FromLTRB(end ? area.Left : value, area.Top, end ? value : area.Right, area.Bottom);
            return Rectangle.FromLTRB(area.Left, end ? area.Top : value, area.Right, end ? value : area.Bottom);
        }

        public static int Neighbor(IList<Rectangle> zones, Rectangle origin, int direction, int exclude)
        {
            int best = -1;
            double bestScore = double.MaxValue;
            Point center = Center(origin);
            bool horizontal = direction == 0 || direction == 2;
            for (int i = 0; i < zones.Count; i++)
            {
                if (i == exclude || zones[i].IsEmpty) continue;
                Point target = Center(zones[i]);
                int dx = target.X - center.X, dy = target.Y - center.Y;
                int primary = horizontal ? dx : dy;
                if (direction == 0 || direction == 1) primary = -primary;
                if (primary <= 0) continue;
                int lateral = Math.Abs(horizontal ? dy : dx);
                double score = (double)primary * primary + 4.0 * lateral * lateral;
                if (score >= bestScore) continue;
                best = i;
                bestScore = score;
            }
            return best;
        }

        public static Point Center(Rectangle area)
        {
            return new Point(area.Left + area.Width / 2, area.Top + area.Height / 2);
        }

        public static int NextEmpty(bool[] occupied, Predicate<int> canOffer)
        {
            for (int index = 0; index < occupied.Length; index++)
                if (!occupied[index] && canOffer(index)) return index;
            return -1;
        }

        public static bool Occupies(Rectangle zone, Rectangle window)
        {
            Rectangle overlap = Rectangle.Intersect(zone, window);
            return !overlap.IsEmpty && (long)overlap.Width * overlap.Height * 2 >= (long)zone.Width * zone.Height;
        }

        public string ToIni()
        {
            return Id.ToString("N") + "|" + LayoutOptions.Encode(Name) + "|" +
                string.Join("|", Zones.Select(zone => zone.Id.ToString("N") + "," +
                    string.Join(",", new[] { zone.Bounds.Left, zone.Bounds.Top, zone.Bounds.Right, zone.Bounds.Bottom }
                    .Select(x => x.ToString(CultureInfo.InvariantCulture)).ToArray())).ToArray());
        }

        public static ZoneLayout Parse(string line)
        {
            string[] parts = line.Split('|');
            Guid id;
            string name;
            if (parts.Length < 3 || parts.Length > MaxZones + 2 || !LayoutOptions.TryId(parts[0], out id) ||
                !LayoutOptions.TryDecode(parts[1], MaxNameLength, out name)) return null;

            var zones = new List<LayoutZone>();
            foreach (string part in parts.Skip(2))
            {
                string[] fields = part.Split(',');
                Guid zoneId;
                int[] edges = new int[4];
                if (fields.Length != 5 || !LayoutOptions.TryId(fields[0], out zoneId) ||
                    zones.Exists(zone => zone.Id == zoneId)) return null;
                for (int i = 0; i < edges.Length; i++)
                    if (!int.TryParse(fields[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out edges[i]) ||
                        edges[i] > Units) return null;
                Rectangle area = Rectangle.FromLTRB(edges[0], edges[1], edges[2], edges[3]);
                if (!Whole.Contains(area) || area.Width < Minimum || area.Height < Minimum ||
                    zones.Exists(zone => zone.Bounds.IntersectsWith(area))) return null;
                zones.Add(new LayoutZone(zoneId, area));
            }
            // Only complete rectangular partitions are supported by the divider editor.
            if (zones.Sum(zone => zone.Bounds.Width * zone.Bounds.Height) != Units * Units) return null;
            return new ZoneLayout(id, name, zones);
        }
    }

    internal sealed class DividerEdge
    {
        public readonly LayoutZone Zone;
        public readonly bool End;
        public DividerEdge(LayoutZone zone, bool end) { Zone = zone; End = end; }
    }

    internal sealed class LayoutDivider
    {
        public readonly bool Vertical;
        public int Line { get; private set; }
        private readonly IList<DividerEdge> _edges;
        public IEnumerable<int> SnapStops { private get; set; }

        public LayoutDivider(bool vertical, int line, IList<DividerEdge> edges)
        {
            Vertical = vertical;
            Line = line;
            _edges = edges;
            SnapStops = ZoneLayout.DividerStops;
        }

        public void GetRange(out int lower, out int upper)
        {
            lower = 0;
            upper = ZoneLayout.Units;
            foreach (DividerEdge edge in _edges)
            {
                Rectangle area = edge.Zone.Bounds;
                if (edge.End) lower = Math.Max(lower, (Vertical ? area.Left : area.Top) + ZoneLayout.Minimum);
                else upper = Math.Min(upper, (Vertical ? area.Right : area.Bottom) - ZoneLayout.Minimum);
            }
        }

        public int Move(int value, int snapTolerance)
        {
            int lower, upper;
            GetRange(out lower, out upper);
            int target = Math.Max(lower, Math.Min(upper, value));
            long closest = snapTolerance;
            foreach (int stop in SnapStops)
            {
                if (stop < lower || stop > upper) continue;
                long distance = Math.Abs((long)value - stop);
                if (distance > closest) continue;
                target = stop;
                closest = distance;
            }
            if (Line != target)
            {
                foreach (DividerEdge edge in _edges)
                    edge.Zone.Bounds = ZoneLayout.WithEdge(edge.Zone.Bounds, Vertical, edge.End, target);
                Line = target;
            }
            return Line;
        }
    }

    internal sealed class LayoutOptions
    {
        public const int MaxLayouts = 24;
        public const int MaxMonitors = 32;
        public List<ZoneLayout> Layouts = new List<ZoneLayout>(ZoneLayout.Defaults());
        public Dictionary<string, Guid> Monitors = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        public int Key = 0x5A; // Z
        public bool Remember;
        public bool NeighborKeys;
        public bool OfferWindows = true;
        public bool OpenGalleryWithMouse = true;
        public bool MouseGalleryNearCursor = true;

        public ZoneLayout Active(string monitor)
        {
            Guid id;
            return Monitors.TryGetValue(monitor, out id) ? Find(id) : null;
        }

        public ZoneLayout Find(Guid id) { return Layouts.Find(layout => layout.Id == id); }

        public bool MoveLayout(Guid id, int index)
        {
            if (index < 0 || index >= Layouts.Count) return false;
            int current = Layouts.FindIndex(item => item.Id == id);
            if (current < 0 || current == index) return false;

            ZoneLayout layout = Layouts[current];
            Layouts.RemoveAt(current);
            Layouts.Insert(index, layout);
            return true;
        }

        public ZoneLayout Resolve(string monitor, Guid layoutId, bool fromGallery)
        {
            ZoneLayout layout = fromGallery ? Find(layoutId) : Active(monitor);
            return layout != null && layout.Id == layoutId ? layout : null;
        }

        public LayoutOptions Clone()
        {
            return new LayoutOptions
            {
                Layouts = Layouts.Select(layout => layout.Clone()).ToList(),
                Monitors = new Dictionary<string, Guid>(Monitors, StringComparer.OrdinalIgnoreCase),
                Key = Key, Remember = Remember, NeighborKeys = NeighborKeys, OfferWindows = OfferWindows,
                OpenGalleryWithMouse = OpenGalleryWithMouse, MouseGalleryNearCursor = MouseGalleryNearCursor
            };
        }

        public void Read(Dictionary<string, string> values)
        {
            string format;
            if (!values.TryGetValue("LayoutsVersion", out format) || format != "1") return;
            var layouts = new List<ZoneLayout>();
            for (int i = 1; i <= MaxLayouts; i++)
            {
                string line;
                if (!values.TryGetValue("LayoutDefinition" + i, out line)) continue;
                ZoneLayout layout = ZoneLayout.Parse(line);
                if (layout != null && !layouts.Exists(prior => prior.Id == layout.Id)) layouts.Add(layout);
            }
            if (layouts.Count != 0) Layouts = layouts;

            for (int i = 1; i <= MaxMonitors; i++)
            {
                string line, monitor;
                Guid layout;
                if (!values.TryGetValue("LayoutMonitor" + i, out line)) continue;
                string[] parts = line.Split('|');
                if (parts.Length == 2 && TryDecode(parts[0], 1024, out monitor) &&
                    TryId(parts[1], out layout) && Find(layout) != null)
                    Monitors[monitor] = layout;
            }
            string option;
            int key;
            if (values.TryGetValue("LayoutDragKey", out option) &&
                int.TryParse(option, out key) && key >= 7 && key <= 254 && key != 27) Key = key;
            Remember = values.TryGetValue("RememberLayoutWindows", out option) && option == "1";
            NeighborKeys = values.TryGetValue("LayoutNeighborKeys", out option) && option == "1";
            OfferWindows = !values.TryGetValue("LayoutWindowPicker", out option) || option != "0";
            OpenGalleryWithMouse = !values.TryGetValue("LayoutMouseGallery", out option) || option != "0";
            MouseGalleryNearCursor = !values.TryGetValue("LayoutMouseGalleryNearCursor", out option) || option != "0";
        }

        public void Write(StringBuilder text)
        {
            text.AppendLine("[Layouts]");
            text.AppendLine("LayoutsVersion=1");
            text.AppendLine("LayoutDragKey=" + Key);
            text.AppendLine("RememberLayoutWindows=" + (Remember ? "1" : "0"));
            text.AppendLine("LayoutNeighborKeys=" + (NeighborKeys ? "1" : "0"));
            text.AppendLine("LayoutWindowPicker=" + (OfferWindows ? "1" : "0"));
            text.AppendLine("LayoutMouseGallery=" + (OpenGalleryWithMouse ? "1" : "0"));
            text.AppendLine("LayoutMouseGalleryNearCursor=" + (MouseGalleryNearCursor ? "1" : "0"));
            for (int i = 0; i < Layouts.Count; i++)
                text.AppendLine("LayoutDefinition" + (i + 1) + "=" + Layouts[i].ToIni());
            int monitor = 0;
            foreach (KeyValuePair<string, Guid> item in Monitors.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
                text.AppendLine("LayoutMonitor" + (++monitor) + "=" + Encode(item.Key) + "|" + item.Value.ToString("N"));
        }

        internal static bool TryId(string value, out Guid id) { return Guid.TryParseExact(value, "N", out id) && id != Guid.Empty; }

        internal static string Encode(string value) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(value)); }

        internal static bool TryDecode(string value, int maxLength, out string decoded)
        {
            decoded = null;
            if (value.Length > maxLength * 6) return false;
            try { decoded = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(value)); }
            catch (FormatException) { return false; }
            catch (DecoderFallbackException) { return false; }
            return decoded.Length > 0 && decoded.Length <= maxLength && !decoded.Any(char.IsControl);
        }
    }
}
