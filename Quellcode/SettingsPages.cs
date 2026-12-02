// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WindowGrid
{
    /// <summary>Gemeinsame Helfer der Seiten im Einstellungsfenster.</summary>
    internal static class PageUi
    {
        public static Label MakeLabel(string text, float size, bool bold, bool subText, float scale)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.UseMnemonic = false;
            l.Font = Theme.UiFont(size * scale, bold ? FontStyle.Bold : FontStyle.Regular);
            l.Tag = subText ? "sub" : null;
            return l;
        }

        public static Label Head(Card card, string text, int centerX, int y, int width, float scale)
        {
            Label h = MakeLabel(text, 12.5f, false, true, scale);
            h.AutoSize = false;
            h.TextAlign = ContentAlignment.MiddleCenter;
            h.Bounds = new Rectangle(centerX - width / 2, y, width, (int)Math.Round(22 * scale));
            card.Controls.Add(h);
            return h;
        }
    }

    /// <summary>
    /// Eintrag der Navigation links (globale Vorgabe, Vorlage Wake on LAN): Symbol und Text, ausgewählt grau
    /// hinterlegt mit Akzentbalken links; eingeklappt nur das Symbol. IconOnly: kleiner Symbolknopf (Stecknadel).
    /// </summary>
    internal sealed class NavButton : Control
    {
        private readonly float k;
        private bool _hover, _down, _selected;
        public char Glyph;
        public bool IconOnly;

        public NavButton(string text, char glyph, float scale)
        {
            k = scale;
            Text = text;
            Glyph = glyph;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);
            Font = new Font("Segoe UI", 9.5f);
            Cursor = Cursors.Hand;
            Height = (int)(40 * k);
            TabStop = false;
        }

        public bool Selected
        {
            get { return _selected; }
            set { if (_selected != value) { _selected = value; Invalidate(); } }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Current;
            Graphics g = e.Graphics;
            Color back = Parent != null ? Parent.BackColor : p.Back;
            g.Clear(back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color tint = p.Dark ? Color.White : Color.Black;
            Color fill = _selected && !IconOnly ? Theme.Blend(back, tint, 0.07f)
                       : _down ? Theme.Blend(back, tint, 0.10f)
                       : _hover ? Theme.Blend(back, tint, 0.05f) : back;
            if (fill != back)
                using (GraphicsPath path = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 5f * k))
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);

            // Symbolgrößen: Einträge und ☰ 14 pt, Stecknadel 12 pt
            int gs = (int)Math.Round((IconOnly ? 12f : 14f) * 96f / 72f * k);
            if (IconOnly)
            {
                DrawGlyph(g, (Width - gs) / 2, gs, p.Text);
                return;
            }
            if (_selected)
                using (GraphicsPath path = Theme.RoundRect(new RectangleF(0, Height / 2f - 8 * k, 3 * k, 16 * k), 1.5f * k))
                using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillPath(b, path);
            int x = (int)(14 * k);
            if (Glyph != '\0')
            {
                DrawGlyph(g, x + ((int)(20 * k) - gs) / 2, gs, p.Text);
                x += (int)(32 * k);
            }
            // eingeklappt (schmal) nur das Symbol
            if (Text.Length > 0 && Width > x + (int)(40 * k))
                TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Width - x - (int)(6 * k), Height), p.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                    TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        private void DrawGlyph(Graphics g, int x, int size, Color color)
        {
            if (Glyph == '\0') return;
            Image img = MenuHelper.Glyph(Glyph, color, size);
            if (img == null) return;
            g.DrawImage(img, x, (Height - size) / 2, size, size);
            img.Dispose();
        }
    }

    /// <summary>Kleiner Bildschirm mit der Zone in Akzentfarbe.</summary>
    internal sealed class ZonePreview : Control
    {
        public RectangleF Zone;
        public float UiScale = 1f;

        public ZonePreview()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF screen = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundRect(screen, 4f * UiScale))
            {
                using (SolidBrush b = new SolidBrush(p.Input)) g.FillPath(b, path);
                using (Pen pen = new Pen(p.InputBorder, 1f)) g.DrawPath(pen, path);
            }
            if (Zone.Width <= 0 || Zone.Height <= 0) return;
            float pad = 2.5f * UiScale;
            RectangleF inner = RectangleF.Inflate(screen, -pad, -pad);
            RectangleF z = new RectangleF(
                inner.X + inner.Width * Zone.Left / 100f,
                inner.Y + inner.Height * Zone.Top / 100f,
                inner.Width * Zone.Width / 100f,
                inner.Height * Zone.Height / 100f);
            using (GraphicsPath path = Theme.RoundRect(z, 2f * UiScale))
            using (SolidBrush b = new SolidBrush(Theme.ZonePreviewFill(p, Theme.Accent)))
            using (Pen pen = new Pen(Theme.Blend(p.SubText, Theme.Accent, 0.32f)))
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
        }
    }

    internal sealed class LayoutOverviewTile : ModernControl
    {
        private readonly ZoneLayout _layout;
        private readonly Size _monitorSize;
        private readonly string _title, _detail, _monitorInfo;
        private readonly float _scale;
        private Rectangle _dragThreshold;
        private bool _dragStarted;
        private int _dropEdge;
        private bool CanEdit { get { return _monitorInfo == null; } }
        internal Guid LayoutId { get { return _layout.Id; } }

        internal int DropEdge
        {
            get { return _dropEdge; }
            set
            {
                if (_dropEdge == value) return;
                _dropEdge = value;
                Invalidate();
            }
        }

        public LayoutOverviewTile(ZoneLayout layout, float scale, LayoutMonitor monitor = null)
        {
            _layout = layout;
            _scale = scale;
            _monitorSize = monitor == null ? Size.Empty : monitor.Screen.Bounds.Size;
            _title = monitor == null ? layout.Name : monitor.Name;
            _detail = monitor == null ? Ui.Get(TextId.LayoutZoneCount, layout.Zones.Count)
                : layout == null ? Ui.Get(TextId.LayoutNone) : layout.Name;
            if (monitor != null)
                _monitorInfo = monitor.DescribeSizeAndPosition() + (monitor.Screen.Primary ? Ui.Get(TextId.PrimaryMonitor) : "");

            AccessibleRole = CanEdit ? AccessibleRole.PushButton : AccessibleRole.StaticText;
            AccessibleName = CanEdit ? Ui.Get(TextId.LayoutSummary, _title, layout.Zones.Count)
                : _title + " · " + _monitorInfo + " · " + _detail;
            TabStop = CanEdit;
            Cursor = CanEdit ? Cursors.Hand : Cursors.Default;
            SetStyle(ControlStyles.Selectable, CanEdit);
        }

        protected override int BaseHeight { get { return 95; } }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (CanEdit && e.Button == MouseButtons.Left)
            {
                Size dragSize = SystemInformation.DragSize;
                _dragThreshold = new Rectangle(e.X - dragSize.Width / 2, e.Y - dragSize.Height / 2,
                    dragSize.Width, dragSize.Height);
                _dragStarted = false;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var list = Parent as LayoutOrderPanel;
            if (list == null || !Capture || e.Button != MouseButtons.Left || _dragStarted ||
                _dragThreshold.IsEmpty || _dragThreshold.Contains(e.Location)) return;

            _dragStarted = true;
            Pressed = false;
            Invalidate();
            list.DragTile(this);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (CanEdit && (keyData == Keys.Enter || keyData == Keys.Space))
            {
                OnClick(EventArgs.Empty);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnClick(EventArgs e)
        {
            var mouse = e as MouseEventArgs;
            if (CanEdit && (mouse == null || mouse.Button == MouseButtons.Left && !_dragStarted))
                base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = Prepare(e);
            if (Width <= S(24) || Height <= S(52)) return;

            Palette palette = Theme.Current;
            Color tileFill = CanEdit && Pressed ? palette.Back : CanEdit && (Hover || _dropEdge != 0) ? palette.Hover
                : Theme.Blend(palette.Card, palette.Input, 0.5f);
            Color tileBorder = CanEdit && Focused ? palette.Text : CanEdit && Hover ? Theme.Accent : palette.CardBorder;
            using (var tile = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), S(7)))
            using (var background = new SolidBrush(tileFill))
            using (var border = new Pen(tileBorder))
            {
                graphics.FillPath(background, tile);
                graphics.DrawPath(border, tile);
            }

            bool monitor = _monitorInfo != null;
            var preview = monitor ? new Rectangle(S(10), S(10), S(90), Height - S(24))
                : new Rectangle(S(12), S(8), Width - S(24), Height - S(48));
            DrawThumbnail(graphics, preview, palette, monitor);
            if (CanEdit) DrawDragIndicators(graphics, palette);

            int x = monitor ? S(112) : S(12);
            int y = monitor ? (Height - S(58)) / 2 : preview.Bottom + S(4);
            int width = Width - x - S(10);
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
            using (Font title = Theme.UiFont(13f * _scale, FontStyle.Bold))
            using (Font detail = Theme.UiFont(11.5f * _scale, FontStyle.Regular))
            {
                TextRenderer.DrawText(graphics, _title, title, new Rectangle(x, y, width, S(20)), palette.Text, flags);
                TextRenderer.DrawText(graphics, _detail, detail, new Rectangle(x, y + S(20), width, S(18)),
                    monitor && _layout != null ? palette.Text : palette.SubText, flags);
                if (monitor)
                    TextRenderer.DrawText(graphics, _monitorInfo, detail, new Rectangle(x, y + S(38), width, S(18)), palette.SubText, flags);
            }
        }

        private void DrawDragIndicators(Graphics graphics, Palette palette)
        {
            using (var grip = new SolidBrush(palette.SubText))
                for (int row = 0; row < 3; row++)
                    for (int column = 0; column < 2; column++)
                        graphics.FillEllipse(grip, S(8) + column * S(4), S(10) + row * S(4), S(2), S(2));

            if (_dropEdge == 0) return;
            int x = _dropEdge < 0 ? S(2) : Width - S(2);
            using (var marker = new Pen(Theme.Accent, Math.Max(2, S(3))))
            {
                marker.StartCap = marker.EndCap = LineCap.Round;
                graphics.DrawLine(marker, x, S(8), x, Height - S(8));
            }
        }

        private void DrawThumbnail(Graphics graphics, Rectangle frame, Palette palette, bool monitor)
        {
            RectangleF screen = FitScreen(frame, monitor ? _monitorSize : new Size(16, 9));
            using (var path = Theme.RoundRect(screen, S(4)))
            using (var screenFill = new SolidBrush(palette.Back))
            using (var outline = new Pen(Theme.Blend(palette.InputBorder, palette.SubText, 0.55f)))
            {
                if (monitor)
                {
                    float center = screen.Left + screen.Width / 2f;
                    graphics.DrawLine(outline, center, screen.Bottom, center, screen.Bottom + S(5));
                    graphics.DrawLine(outline, center - S(8), screen.Bottom + S(5), center + S(8), screen.Bottom + S(5));
                }
                graphics.FillPath(screenFill, path);
                graphics.DrawPath(outline, path);
            }

            if (_layout == null) return;
            RectangleF inside = RectangleF.Inflate(screen, -2f * _scale, -2f * _scale);
            if (inside.Width <= 0 || inside.Height <= 0) return;
            using (var fill = new SolidBrush(Theme.ZonePreviewFill(palette, Theme.Accent)))
            using (var stroke = new Pen(Theme.Blend(palette.SubText, Theme.Accent, 0.32f)))
            {
                foreach (LayoutZone zone in _layout.Zones)
                {
                    RectangleF part = ZoneLayout.InPercent(zone.Bounds);
                    RectangleF rect = RectangleF.FromLTRB(
                        inside.Left + inside.Width * part.Left / 100f,
                        inside.Top + inside.Height * part.Top / 100f,
                        inside.Left + inside.Width * part.Right / 100f,
                        inside.Top + inside.Height * part.Bottom / 100f);
                    float inset = Math.Min(1f * _scale, Math.Min(rect.Width, rect.Height) * 0.15f);
                    rect.Inflate(-inset, -inset);
                    using (var path = Theme.RoundRect(rect, 2f * _scale))
                    {
                        graphics.FillPath(fill, path);
                        graphics.DrawPath(stroke, path);
                    }
                }
            }
        }

        private static RectangleF FitScreen(Rectangle frame, Size display)
        {
            float scale = Math.Min(frame.Width / (float)display.Width, frame.Height / (float)display.Height);
            float width = display.Width * scale, height = display.Height * scale;
            return new RectangleF(frame.Left + (frame.Width - width) / 2f, frame.Top + (frame.Height - height) / 2f, width, height);
        }

        private int S(int value) { return (int)Math.Round(value * _scale); }
    }

    internal sealed class LayoutOrderPanel : Panel
    {
        internal const int Columns = 4;
        private const string DragFormat = "WindowGrid.LayoutOrder";
        private readonly int _edgeSize, _scrollStep, _halfGap;
        private readonly Timer _scrollTimer;
        private LayoutOverviewTile _dragSource, _markedTile;
        private int _dropIndex;

        internal event Action<Guid, int> LayoutMoved;

        internal LayoutOrderPanel(float scale, int gap)
        {
            AutoScroll = true;
            AllowDrop = true;
            _edgeSize = (int)Math.Round(24 * scale);
            _scrollStep = Math.Max(1, (int)Math.Round(12 * scale));
            _halfGap = gap / 2;
            _scrollTimer = new Timer { Interval = 40 };
            _scrollTimer.Tick += delegate { ScrollDuringDrag(); };
        }

        internal void DragTile(LayoutOverviewTile tile)
        {
            if (Controls.Count < 2 || _dragSource != null) return;

            var data = new DataObject();
            data.SetData(DragFormat, false, "");
            _dragSource = tile;
            _dropIndex = -1;
            DragDropEffects result;
            try { result = tile.DoDragDrop(data, DragDropEffects.Move); }
            finally
            {
                _dragSource = null;
                ClearFeedback();
            }
            if (!IsDisposed && result == DragDropEffects.Move && _dropIndex >= 0 && LayoutMoved != null)
                LayoutMoved(tile.LayoutId, _dropIndex);
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            UpdateDrag(e);
            if (_dragSource != null) _scrollTimer.Start();
            base.OnDragEnter(e);
        }

        protected override void OnDragOver(DragEventArgs e)
        {
            UpdateDrag(e);
            base.OnDragOver(e);
        }

        protected override void OnDragLeave(EventArgs e)
        {
            ClearFeedback();
            base.OnDragLeave(e);
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            _dropIndex = UpdateDrag(e);
            ClearFeedback();
            base.OnDragDrop(e);
        }

        private int UpdateDrag(DragEventArgs e)
        {
            int index = _dragSource != null && e.Data.GetDataPresent(DragFormat, false)
                ? ShowDropTarget(PointToClient(new Point(e.X, e.Y))) : -1;
            e.Effect = index >= 0 ? DragDropEffects.Move : DragDropEffects.None;
            return index;
        }

        private int ShowDropTarget(Point point)
        {
            if (!ClientRectangle.Contains(point) || _dragSource == null || _dragSource.Parent != this)
            {
                MarkTile(null, 0);
                return -1;
            }

            int source = Controls.GetChildIndex(_dragSource);
            for (int i = 0; i < Controls.Count; i++)
            {
                var tile = (LayoutOverviewTile)Controls[i];
                if (i < Controls.Count - 1)
                {
                    if (point.Y >= tile.Bottom + _halfGap) continue;
                    if (point.X >= tile.Right + _halfGap && (i + 1) % Columns != 0) continue;
                }

                MarkTile(i == source ? null : tile, i < source ? -1 : 1);
                return i == source ? -1 : i;
            }
            return -1;
        }

        private void ScrollDuringDrag()
        {
            Point point = PointToClient(Cursor.Position);
            if (!VerticalScroll.Visible || !ClientRectangle.Contains(point)) return;
            int step = point.Y < _edgeSize ? -_scrollStep
                : point.Y >= ClientSize.Height - _edgeSize ? _scrollStep : 0;
            if (step == 0) return;

            Point scroll = AutoScrollPosition;
            AutoScrollPosition = new Point(-scroll.X, Math.Max(0, -scroll.Y + step));
            ShowDropTarget(point);
        }

        private void MarkTile(LayoutOverviewTile tile, int edge)
        {
            if (_markedTile != tile && _markedTile != null) _markedTile.DropEdge = 0;
            _markedTile = tile;
            if (tile != null) tile.DropEdge = edge;
        }

        private void ClearFeedback()
        {
            _scrollTimer.Stop();
            MarkTile(null, 0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _scrollTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Seite "Schnellzonen": neun Zeilen mit Vorschau, Name und Bereich in Prozent (Karte 712 breit).</summary>
    internal sealed class ZonesEditor
    {
        private readonly float _sc;
        private readonly TextField[] _names = new TextField[9];
        private readonly Stepper[,] _values = new Stepper[9, 4];
        private readonly ZonePreview[] _previews = new ZonePreview[9];
        private readonly Label[] _sources = new Label[9];
        private readonly ModernButton[] _detach = new ModernButton[9];
        private bool _loading;
        public event Action<int> DetachRequested;

        /// <summary>Höhe der Karte in logischen Einheiten.</summary>
        public const int CardHeight = 410;

        public ZonesEditor(Card card, float scale)
        {
            _sc = scale;
            int xNr = S(18), xPrev = S(44), xName = S(116), xVal = S(278);
            int stepW = S(98), stepGap = S(6);
            string[] heads = { Ui.Get(TextId.LeftPercent), Ui.Get(TextId.TopPercent), Ui.Get(TextId.RightPercent), Ui.Get(TextId.BottomPercent) };
            Label hName = PageUi.MakeLabel(Ui.Get(TextId.Name), 12.5f, false, true, _sc);
            hName.Location = new Point(xName, S(16));
            card.Controls.Add(hName);
            for (int k = 0; k < 4; k++)
                PageUi.Head(card, heads[k], xVal + k * (stepW + stepGap) + stepW / 2, S(12), stepW, _sc);

            for (int i = 0; i < 9; i++)
            {
                int y = S(42) + i * S(39);
                int row = i;
                Label nr = PageUi.MakeLabel((i + 1).ToString(), 15f, true, false, _sc);
                nr.Location = new Point(xNr, y + S(6));
                card.Controls.Add(nr);

                ZonePreview pv = new ZonePreview();
                pv.UiScale = _sc;
                pv.Bounds = new Rectangle(xPrev, y + S(2), S(56), S(34));
                card.Controls.Add(pv);
                _previews[i] = pv;

                TextField tb = new TextField();
                tb.Font = Theme.UiFont(13.5f * _sc, FontStyle.Regular);
                tb.Bounds = new Rectangle(xName, y + S(4), S(150), S(30));
                tb.MaxLength = 40;
                card.Controls.Add(tb);
                _names[i] = tb;

                for (int k = 0; k < 4; k++)
                {
                    Stepper st = new Stepper();
                    st.Minimum = 0;
                    st.Maximum = 100;
                    st.Bounds = new Rectangle(xVal + k * (stepW + stepGap), y + S(4), stepW, S(30));
                    st.ValueChanged += delegate { if (!_loading) UpdatePreview(row); };
                    card.Controls.Add(st);
                    _values[i, k] = st;
                }

                var source = PageUi.MakeLabel("", 13f, false, false, _sc);
                source.AutoSize = false;
                source.AutoEllipsis = true;
                source.TextAlign = ContentAlignment.MiddleLeft;
                source.Bounds = new Rectangle(xVal, y + S(4), S(284), S(30));
                card.Controls.Add(source);
                _sources[i] = source;
                var detach = new ModernButton
                {
                    Text = Ui.Get(TextId.ShortcutDetach),
                    Bounds = new Rectangle(S(581), y + S(4), S(108), S(30))
                };
                detach.AccessibleName = Ui.Get(TextId.ShortcutDetach) + " " + (i + 1);
                detach.Click += delegate { if (DetachRequested != null) DetachRequested(row); };
                card.Controls.Add(detach);
                _detach[i] = detach;
            }
        }

        private int S(float v) { return (int)Math.Round(v * _sc); }

        public void Load(QuickZone[] zones, LayoutOptions layouts)
        {
            _loading = true;
            for (int i = 0; i < 9 && i < zones.Length; i++)
            {
                QuickZone zone = zones[i];
                _names[i].Text = zone.DisplayName(i);
                _values[i, 0].Value = zone.Left;
                _values[i, 1].Value = zone.Top;
                _values[i, 2].Value = zone.Right;
                _values[i, 3].Value = zone.Bottom;
                for (int j = 0; j < 4; j++) _values[i, j].Visible = !zone.IsLinked;
                _sources[i].Text = zone.LinkDescription(layouts);
                _sources[i].Visible = _detach[i].Visible = zone.IsLinked;
                _previews[i].Zone = zone.Fraction(layouts);
                _previews[i].Invalidate();
            }
            _loading = false;
        }

        /// <summary>Werte in die Zonen schreiben (vertauschte Werte richtigstellen, Mindestgröße 1 %).</summary>
        public void Read(QuickZone[] zones)
        {
            for (int i = 0; i < 9 && i < zones.Length; i++)
            {
                QuickZone zone = zones[i];
                string name = _names[i].Text.Trim();
                if (name != zone.DisplayName(i)) zone.Name = name;
                if (zone.IsLinked) continue;
                int l = _values[i, 0].Value, t = _values[i, 1].Value, r = _values[i, 2].Value, b = _values[i, 3].Value;
                if (l == zone.Left && t == zone.Top && r == zone.Right && b == zone.Bottom) continue;
                if (r < l) { int x = l; l = r; r = x; }
                if (b < t) { int x = t; t = b; b = x; }
                if (r == l) { if (r < 100) r++; else l--; }
                if (b == t) { if (b < 100) b++; else t--; }
                zones[i] = new QuickZone(zone.Name, l, t, r, b);
            }
        }

        private void UpdatePreview(int i)
        {
            if (_previews[i] == null) return;
            _previews[i].Zone = RectangleF.FromLTRB(_values[i, 0].Value, _values[i, 1].Value, _values[i, 2].Value, _values[i, 3].Value);
            _previews[i].Invalidate();
        }

        public void InvalidatePreviews()
        {
            foreach (ZonePreview pv in _previews) if (pv != null) pv.Invalidate();
        }
    }

    /// <summary>Karte "Raster je Monitor": Schalter und Spalten/Zeilen für jeden angeschlossenen Bildschirm (höchstens fünf).</summary>
    internal sealed class MonitorsEditor
    {
        private readonly float _sc;
        private readonly List<string> _devices = new List<string>();
        private readonly List<ToggleSwitch> _own = new List<ToggleSwitch>();
        private readonly List<Stepper> _cols = new List<Stepper>();
        private readonly List<Stepper> _rows = new List<Stepper>();

        public const int MaxMonitors = 5;

        /// <summary>Höhe der Karte in logischen Einheiten für die angeschlossenen Monitore.</summary>
        public static int CardHeight
        {
            get { return 74 + Math.Min(MaxMonitors, Screen.AllScreens.Length) * 46 + 8; }
        }

        public MonitorsEditor(Card card, float scale)
        {
            _sc = scale;
            int xToggle = S(410), xCols = S(476), xRows = S(590), stepW = S(104);
            PageUi.Head(card, Ui.Get(TextId.CustomGrid), xToggle + S(22), S(46), S(110), _sc);
            PageUi.Head(card, Ui.Get(TextId.Columns), xCols + stepW / 2, S(46), stepW, _sc);
            PageUi.Head(card, Ui.Get(TextId.Rows), xRows + stepW / 2, S(46), stepW, _sc);

            Screen[] screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length && i < MaxMonitors; i++)
            {
                Screen sc = screens[i];
                string device = Settings.DeviceName(sc);
                int y = S(74) + i * S(46);

                Label name = PageUi.MakeLabel(Ui.Get(TextId.MonitorPrefix) + Number(device, i + 1), 13.5f, false, false, _sc);
                name.Location = new Point(S(18), y);
                card.Controls.Add(name);
                Label info = PageUi.MakeLabel(sc.Bounds.Width + " × " + sc.Bounds.Height + (sc.Primary ? Ui.Get(TextId.PrimaryMonitor) : ""), 12f, false, true, _sc);
                info.Location = new Point(S(18), y + S(20));
                card.Controls.Add(info);

                ToggleSwitch t = new ToggleSwitch();
                t.Size = new Size(S(44), S(22));
                t.Location = new Point(xToggle, y + S(8));
                Stepper c = MakeStepper(new Rectangle(xCols, y + S(4), stepW, S(30)));
                Stepper r = MakeStepper(new Rectangle(xRows, y + S(4), stepW, S(30)));
                card.Controls.Add(t);
                card.Controls.Add(c);
                card.Controls.Add(r);
                t.CheckedChanged += delegate { c.Enabled = r.Enabled = t.Checked; };

                _devices.Add(device);
                _own.Add(t);
                _cols.Add(c);
                _rows.Add(r);
            }
        }

        private int S(float v) { return (int)Math.Round(v * _sc); }

        private static Stepper MakeStepper(Rectangle bounds)
        {
            Stepper s = new Stepper();
            s.Minimum = 1;
            s.Maximum = 100;
            s.Bounds = bounds;
            return s;
        }

        /// <summary>Nummer aus dem Gerätenamen (\\.\DISPLAY2 → 2), sonst die laufende Nummer.</summary>
        private static int Number(string device, int fallback)
        {
            int end = device.Length, start = end;
            while (start > 0 && char.IsDigit(device[start - 1])) start--;
            int n;
            return start < end && int.TryParse(device.Substring(start), out n) ? n : fallback;
        }

        public void Load(List<MonitorGrid> list, int defaultColumns, int defaultRows)
        {
            for (int i = 0; i < _devices.Count; i++)
            {
                string device = _devices[i];
                MonitorGrid own = list.Find(m => string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase));
                _cols[i].Value = own != null ? own.Columns : defaultColumns;
                _rows[i].Value = own != null ? own.Rows : defaultRows;
                _own[i].Checked = own != null;
                _cols[i].Enabled = _rows[i].Enabled = own != null;
            }
        }

        /// <summary>Einträge der angezeigten Monitore neu schreiben; Einträge anderer Monitore bleiben erhalten.</summary>
        public void Read(List<MonitorGrid> list)
        {
            for (int i = 0; i < _devices.Count; i++)
            {
                string device = _devices[i];
                list.RemoveAll(m => string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase));
                if (_own[i].Checked) list.Add(new MonitorGrid(device, _cols[i].Value, _rows[i].Value));
            }
        }
    }

    /// <summary>Karte "Ausnahmen": Programme, bei denen WindowGrid kein Raster zeigt.</summary>
    internal sealed class ExcludeEditor
    {
        private readonly float _sc;
        private readonly TextField _text;

        /// <summary>Höhe der Karte in logischen Einheiten (nach dem Aufbau).</summary>
        public int CardHeight;

        public ExcludeEditor(Card card, float scale)
        {
            _sc = scale;
            int cardW = card.Width;
            Label sub = PageUi.MakeLabel(
                Ui.Get(TextId.ExceptionHint), 12.5f, false, true, _sc);
            sub.Location = new Point(S(18), S(44));
            card.Controls.Add(sub);

            _text = new TextField();
            _text.Font = Theme.UiFont(13.5f * _sc, FontStyle.Regular);
            _text.Bounds = new Rectangle(S(18), S(88), cardW - S(36), S(32));
            _text.MaxLength = 2000;
            card.Controls.Add(_text);

            Label running = PageUi.MakeLabel(Ui.Get(TextId.OpenPrograms), 12.5f, false, true, _sc);
            running.Location = new Point(S(18), S(132));
            card.Controls.Add(running);

            // Knöpfe der laufenden Programme, höchstens drei Zeilen
            int x = S(18), y = S(158), rowH = S(36), rows = 1;
            Font f = Theme.UiFont(13.5f * _sc, FontStyle.Regular);
            foreach (string name in RunningPrograms())
            {
                int w = TextRenderer.MeasureText(name, f).Width + S(24);
                if (x + w > cardW - S(18))
                {
                    if (rows == 3) break;
                    rows++;
                    x = S(18);
                    y += rowH;
                }
                ModernButton b = new ModernButton();
                b.Text = name;
                b.Bounds = new Rectangle(x, y, w, S(30));
                string n = name;
                b.Click += delegate { Add(n); };
                card.Controls.Add(b);
                x += w + S(8);
            }
            CardHeight = (int)Math.Ceiling((y + S(30) + S(18)) / _sc);
        }

        private int S(float v) { return (int)Math.Round(v * _sc); }

        public string Text
        {
            get { return Settings.NormalizeExcluded(_text.Text); }
            set { _text.Text = value ?? ""; }
        }

        private void Add(string name)
        {
            string joined = _text.Text.Trim();
            if (joined.Length > 0 && !joined.EndsWith(";")) joined += ";";
            _text.Text = Settings.NormalizeExcluded(joined + name);
        }

        /// <summary>Namen der Programme mit sichtbarem Fenster (ohne WindowGrid), alphabetisch.</summary>
        private static List<string> RunningPrograms()
        {
            List<string> names = new List<string>();
            if (Demo.Active)
            {
                // Screenshots: nur Beispielnamen, nichts vom echten Rechner
                names.AddRange(new[] { Ui.Get(TextId.DemoNotepad), Ui.Get(TextId.DemoExplorer), Ui.Get(TextId.DemoCalculator) });
                return names;
            }
            try
            {
                int own = Process.GetCurrentProcess().Id;
                foreach (Process p in Process.GetProcesses())
                {
                    try
                    {
                        if (p.Id != own && p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrEmpty(p.MainWindowTitle))
                        {
                            string n = p.ProcessName;
                            if (!names.Exists(e => string.Equals(e, n, StringComparison.OrdinalIgnoreCase))) names.Add(n);
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }
    }
}