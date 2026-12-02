// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;

namespace WindowGrid
{
    internal sealed class LayoutGallery
    {
        internal sealed class Card
        {
            public readonly ZoneLayout Layout;
            public readonly Rectangle Bounds;
            public readonly Rectangle Name;
            public readonly Rectangle[] Zones;

            public Card(ZoneLayout layout, Rectangle bounds, int padding, int titleHeight)
            {
                Layout = layout;
                Bounds = bounds;
                Name = new Rectangle(bounds.Left + padding, bounds.Top + padding / 2,
                    bounds.Width - 2 * padding, titleHeight);
                Rectangle preview = Rectangle.FromLTRB(Name.Left, Name.Bottom + padding / 2,
                    bounds.Right - padding, bounds.Bottom - padding);
                Zones = new Rectangle[layout.Zones.Count];
                for (int i = 0; i < Zones.Length; i++)
                {
                    Rectangle part = layout.Zones[i].Bounds;
                    Zones[i] = Rectangle.FromLTRB(
                        ScaleCoordinate(preview.Left, preview.Width, part.Left),
                        ScaleCoordinate(preview.Top, preview.Height, part.Top),
                        ScaleCoordinate(preview.Left, preview.Width, part.Right),
                        ScaleCoordinate(preview.Top, preview.Height, part.Bottom));
                }
            }

            private static int ScaleCoordinate(int origin, int extent, int value)
            {
                return origin + (int)Math.Round(extent * ZoneLayout.Fraction(value));
            }
        }

        public readonly Rectangle Bounds;
        public readonly Rectangle Heading;
        public readonly Rectangle[] MonitorTabs = new Rectangle[0];
        public readonly string[] MonitorNames;
        public int MonitorIndex { get; private set; }
        public ZoneLayout ActiveLayout { get; private set; }
        public Card[] Cards { get; private set; }

        public LayoutGallery(Rectangle work, float scale, IList<ZoneLayout> layouts, ZoneLayout activeLayout)
            : this(work, scale, layouts, activeLayout, Rectangle.Empty) { }

        public LayoutGallery(Rectangle work, float scale, IList<ZoneLayout> layouts, ZoneLayout activeLayout, Rectangle anchor)
            : this(work, scale, layouts, activeLayout, anchor, null, 0) { }

        public LayoutGallery(Rectangle work, float scale, IList<ZoneLayout> layouts, ZoneLayout activeLayout, Rectangle anchor,
            string[] monitorNames, int monitorIndex)
        {
            ActiveLayout = activeLayout;
            MonitorIndex = monitorIndex;
            MonitorNames = monitorNames;
            Cards = new Card[0];
            if (layouts.Count == 0) return;

            int columns = Math.Min(3, layouts.Count);
            int rows = (layouts.Count + columns - 1) / columns;
            int padding = Math.Max(5, Scale(12, scale));
            int titleHeight = Math.Max(12, Scale(20, scale));
            int margin = Math.Min(Scale(18, scale), Math.Min(work.Width, work.Height) / 16);
            int top = Math.Min(Scale(52, scale), work.Height / 12);
            bool nearPointer = !anchor.IsEmpty;
            int roomX = work.Width - 2 * (margin + padding);
            int chromeHeight = titleHeight + 3 * padding;
            int roomY = work.Height - (nearPointer ? 2 * margin : top + margin) - chromeHeight;
            int tabHeight = Scale(28, scale);
            int tabGap = Scale(9, scale);
            int tabRowHeight = 0;
            if (monitorNames != null && monitorNames.Length == 2 && roomY >= tabHeight + tabGap + Scale(55, scale))
            {
                tabRowHeight = tabHeight + tabGap;
                chromeHeight += tabRowHeight;
                roomY -= tabRowHeight;
            }
            if (roomX < Scale(80, scale) || roomY < Scale(55, scale)) return;

            int gap = Math.Min(tabGap, Math.Max(1, roomY / rows - Scale(32, scale)));
            int cardWidth = Math.Min(Scale(148, scale), (roomX - (columns - 1) * gap) / columns);
            int cardHeight = Math.Min(Scale(95, scale), (roomY - (rows - 1) * gap) / rows);
            int cardsWidth = columns * cardWidth + (columns - 1) * gap;
            int contentsWidth = tabRowHeight == 0 ? cardsWidth : Math.Max(cardsWidth, Math.Min(roomX, Scale(290, scale)));
            int width = contentsWidth + 2 * padding;
            int anchorGap = Scale(8, scale);
            Rectangle area = Rectangle.Inflate(work, -margin, -margin);
            if (nearPointer)
            {
                int sideRoom = Math.Max(anchor.Left - area.Left, area.Right - anchor.Right) - anchorGap;
                int verticalRoom = Math.Max(anchor.Top - area.Top, area.Bottom - anchor.Bottom) - anchorGap;
                int heightByAnchor = (verticalRoom - chromeHeight - (rows - 1) * gap) / rows;
                if (sideRoom < width && heightByAnchor >= Scale(55, scale))
                    cardHeight = Math.Min(cardHeight, heightByAnchor);
            }
            int height = rows * cardHeight + (rows - 1) * gap + chromeHeight;
            Bounds = nearPointer ? PanelNearTarget(area, anchor, width, height, anchorGap)
                : new Rectangle(work.Left + (work.Width - width) / 2, work.Top + top, width, height);
            Heading = new Rectangle(Bounds.Left + padding, Bounds.Top + padding / 2,
                Bounds.Width - 2 * padding, titleHeight + padding / 2);
            int contentTop = Bounds.Top + titleHeight + 2 * padding;
            if (tabRowHeight > 0)
            {
                int tabWidth = (contentsWidth - tabGap) / 2;
                MonitorTabs = new[]
                {
                    new Rectangle(Heading.Left, contentTop, tabWidth, tabHeight),
                    new Rectangle(Heading.Left + tabWidth + tabGap, contentTop, contentsWidth - tabWidth - tabGap, tabHeight)
                };
            }
            int cardTitle = cardHeight >= Scale(38, scale) ? Math.Min(titleHeight, cardHeight / 3) : 0;
            int cardPadding = cardHeight >= Scale(25, scale) ? Math.Min(padding / 2, Math.Min(cardWidth, cardHeight) / 10) : 0;
            int left = Bounds.Left + (Bounds.Width - cardsWidth) / 2;
            Cards = new Card[layouts.Count];
            for (int i = 0; i < Cards.Length; i++)
            {
                var cardBounds = new Rectangle(left + i % columns * (cardWidth + gap),
                    contentTop + tabRowHeight + i / columns * (cardHeight + gap), cardWidth, cardHeight);
                Cards[i] = new Card(layouts[i], cardBounds, cardPadding, cardTitle);
            }
        }

        public static Rectangle MouseTarget(Rectangle work, float scale)
        {
            if (work.Width < Scale(210, scale) || work.Height < Scale(264, scale)) return Rectangle.Empty;
            int width = Scale(162, scale);
            return new Rectangle(work.Left + (work.Width - width) / 2, work.Top + Scale(18, scale),
                width, Scale(26, scale));
        }

        public static Rectangle MouseTargetNearPointer(Rectangle work, float scale, Point pointer)
        {
            Rectangle target = MouseTarget(work, scale);
            if (target.IsEmpty) return target;
            Rectangle area = Rectangle.Inflate(work, -Scale(8, scale), -Scale(8, scale));
            int gap = Scale(32, scale);
            int right = pointer.X + gap;
            int left = pointer.X - gap - target.Width;
            int x, y;
            if (right + target.Width <= area.Right || left >= area.Left)
            {
                x = right + target.Width <= area.Right ? right : left;
                y = pointer.Y - target.Height / 2;
            }
            else
            {
                x = pointer.X - target.Width / 2;
                int below = pointer.Y + gap;
                y = below + target.Height <= area.Bottom ? below : pointer.Y - gap - target.Height;
            }
            target.Location = new Point(Clamp(x, area.Left, area.Right - target.Width),
                Clamp(y, area.Top, area.Bottom - target.Height));
            return target;
        }

        public static bool IsMousePause(Point start, Point cursor, float scale)
        {
            int tolerance = Scale(4, scale);
            return Math.Abs(cursor.X - start.X) <= tolerance && Math.Abs(cursor.Y - start.Y) <= tolerance;
        }

        public bool IsWithinMouseReach(Point origin, Point cursor, float scale)
        {
            int panelMargin = Scale(8, scale);
            if (Rectangle.Inflate(Bounds, panelMargin, panelMargin).Contains(cursor)) return true;

            // Give the pointer a short path from the pause point to the nearest edge of the gallery.
            int entryX = Clamp(origin.X, Bounds.Left, Bounds.Right - 1);
            int entryY = Clamp(origin.Y, Bounds.Top, Bounds.Bottom - 1);
            Rectangle approach = Rectangle.FromLTRB(Math.Min(origin.X, entryX), Math.Min(origin.Y, entryY),
                Math.Max(origin.X, entryX) + 1, Math.Max(origin.Y, entryY) + 1);
            int pathMargin = Scale(24, scale);
            return Rectangle.Inflate(approach, pathMargin, pathMargin).Contains(cursor);
        }

        private static Rectangle PanelNearTarget(Rectangle area, Rectangle anchor, int width, int height, int gap)
        {
            int below = anchor.Bottom + gap, above = anchor.Top - gap - height;
            int x = Clamp(anchor.Left + (anchor.Width - width) / 2, area.Left, area.Right - width);
            if (below <= area.Bottom - height) return new Rectangle(x, below, width, height);
            if (above >= area.Top) return new Rectangle(x, above, width, height);

            int y = Clamp(anchor.Top, area.Top, area.Bottom - height);
            if (anchor.Right + gap <= area.Right - width) return new Rectangle(anchor.Right + gap, y, width, height);
            if (anchor.Left - gap - width >= area.Left) return new Rectangle(anchor.Left - gap - width, y, width, height);
            y = area.Bottom - below >= anchor.Top - gap - area.Top ? area.Bottom - height : area.Top;
            return new Rectangle(x, y, width, height);
        }

        private static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(value, max));
        }

        public bool SelectMonitor(int index, ZoneLayout activeLayout)
        {
            if (index < 0 || index >= MonitorTabs.Length || index == MonitorIndex) return false;
            MonitorIndex = index;
            ActiveLayout = activeLayout;
            return true;
        }

        private static int Scale(float value, float scale)
        {
            return Math.Max(1, (int)Math.Round(value * scale));
        }

        public Card HitTest(Point point, out int zone)
        {
            foreach (Card card in Cards)
            {
                if (!card.Bounds.Contains(point)) continue;
                zone = Array.FindIndex(card.Zones, bounds => bounds.Contains(point));
                if (zone >= 0) return card;
                break;
            }
            zone = -1;
            return null;
        }
    }
}
