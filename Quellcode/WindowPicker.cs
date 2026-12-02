// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowGrid
{
    internal sealed class WindowPicker : Form
    {
        internal sealed class Candidate
        {
            public readonly IntPtr Handle;
            public readonly uint ProcessId;
            public readonly string Title;

            public Candidate(IntPtr handle, uint processId, string title)
            {
                Handle = handle;
                ProcessId = processId;
                Title = title;
            }
        }

        private readonly IList<Candidate> _candidates;
        private readonly List<IntPtr> _thumbnails = new List<IntPtr>();
        private readonly ToolTip _tips = new ModernToolTip();
        private readonly Palette _palette;
        private readonly Font _headingFont, _tileFont;
        private readonly float _scale;
        private bool _ready;
        private int _page;

        internal Candidate Selected { get; private set; }

        internal static bool HasRoom(Rectangle area, float scale)
        {
            return area.Width >= Math.Round(190 * scale) && area.Height >= Math.Round(175 * scale);
        }

        internal WindowPicker(Rectangle area, float scale, IList<Candidate> candidates)
        {
            _candidates = candidates;
            _scale = scale;
            _palette = Theme.Current;
            _headingFont = Theme.UiFont(16f * scale, FontStyle.Bold);
            _tileFont = Theme.UiFont(13.5f * scale, FontStyle.Regular);
            Text = Ui.Get(TextId.PickWindow);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = _palette.Card;
            Bounds = area;
        }

        private int S(float value) { return (int)Math.Round(value * _scale); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            NativeMethods.UseRoundCorners(Handle);
            _ready = true;
            BuildPage();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (_ready && !Disposing && !IsDisposed) Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _ready = false;
            base.OnFormClosing(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Close();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData != Keys.Escape) return base.ProcessCmdKey(ref message, keyData);
            Close();
            return true;
        }

        private void BuildPage()
        {
            SuspendLayout();
            ReleaseThumbnails();
            _tips.RemoveAll();
            while (Controls.Count > 0) Controls[0].Dispose();

            int pad = S(12), gap = S(10), button = S(28);
            var heading = new Label
            {
                Text = Text,
                Font = _headingFont,
                ForeColor = _palette.Text,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                UseMnemonic = false,
                Bounds = new Rectangle(pad, pad, ClientSize.Width - 2 * pad - button - gap, button)
            };
            heading.MouseDown += delegate { Close(); };
            Controls.Add(heading);
            AddButton("×", Ui.Get(TextId.Close), new Rectangle(ClientSize.Width - pad - button, pad, button, button), Close);

            int top = pad + button + gap;
            int width = ClientSize.Width - 2 * pad;
            int height = ClientSize.Height - top - pad;
            var grid = new Rectangle(pad, top, width, height);
            int cols = Math.Max(1, Math.Min(3, (width + gap) / (S(176) + gap)));
            int rows = Math.Max(1, Math.Min(2, (height + gap) / (S(125) + gap)));
            bool multiplePages = _candidates.Count > cols * rows;
            if (multiplePages)
            {
                grid.Height -= button + gap;
                rows = Math.Max(1, Math.Min(2, (grid.Height + gap) / (S(125) + gap)));
            }

            int perPage = cols * rows;
            int pageCount = (_candidates.Count + perPage - 1) / perPage;
            _page = Math.Min(_page, pageCount - 1);
            if (multiplePages)
            {
                int y = ClientSize.Height - pad - button;
                int right = ClientSize.Width - pad;
                if (_page > 0)
                    AddButton("‹", Ui.Get(TextId.PreviousPage), new Rectangle(right - 2 * button - gap, y, button, button),
                        delegate { _page--; BuildPage(); });
                if (_page + 1 < pageCount)
                    AddButton("›", Ui.Get(TextId.NextPage), new Rectangle(right - button, y, button, button),
                        delegate { _page++; BuildPage(); });
            }

            int start = _page * perPage;
            int count = Math.Min(perPage, _candidates.Count - start);
            int usedCols = Math.Min(cols, count);
            int usedRows = (count + cols - 1) / cols;
            int cardWidth = Math.Min(S(304), (grid.Width - (usedCols - 1) * gap) / usedCols);
            int cardHeight = Math.Min(S(206), (grid.Height - (usedRows - 1) * gap) / usedRows);
            int x = grid.Left + (grid.Width - (usedCols * cardWidth + (usedCols - 1) * gap)) / 2;
            int y0 = grid.Top + (grid.Height - (usedRows * cardHeight + (usedRows - 1) * gap)) / 2;
            Button first = null;
            for (int i = 0; i < count; i++)
            {
                Candidate candidate = _candidates[start + i];
                var tile = new WindowTile(candidate.Title, _tileFont, _palette, _scale)
                {
                    Bounds = new Rectangle(x + (i % cols) * (cardWidth + gap), y0 + (i / cols) * (cardHeight + gap), cardWidth, cardHeight)
                };
                tile.Click += delegate { Selected = candidate; Close(); };
                Controls.Add(tile);
                _tips.SetToolTip(tile, candidate.Title);
                Rectangle preview = tile.PreviewBounds;
                preview.Offset(tile.Location);
                tile.HasThumbnail = AddThumbnail(candidate.Handle, preview);
                if (first == null) first = tile;
            }

            ResumeLayout(false);
            if (first != null) ActiveControl = first;
        }

        private void AddButton(string label, string description, Rectangle bounds, MethodInvoker click)
        {
            var button = new ModernButton
            {
                Text = label,
                AccessibleName = description,
                BackColor = _palette.Card,
                Bounds = bounds
            };
            button.Click += delegate { click(); };
            Controls.Add(button);
            _tips.SetToolTip(button, description);
        }

        private bool AddThumbnail(IntPtr source, Rectangle area)
        {
            IntPtr thumbnail;
            if (NativeMethods.DwmRegisterThumbnail(Handle, source, out thumbnail) != 0 || thumbnail == IntPtr.Zero) return false;

            NativeMethods.SIZE size;
            if (area.Width > 0 && area.Height > 0 && NativeMethods.DwmQueryThumbnailSourceSize(thumbnail, out size) == 0 &&
                size.CX > 0 && size.CY > 0)
            {
                double scale = Math.Min(area.Width / (double)size.CX, area.Height / (double)size.CY);
                int width = Math.Max(1, (int)Math.Round(size.CX * scale));
                int height = Math.Max(1, (int)Math.Round(size.CY * scale));
                int x = area.X + (area.Width - width) / 2, y = area.Y + (area.Height - height) / 2;
                var properties = new NativeMethods.THUMBNAILPROPERTIES
                {
                    Flags = NativeMethods.DWM_TNP_RECTDESTINATION | NativeMethods.DWM_TNP_VISIBLE,
                    Destination = new NativeMethods.RECT { Left = x, Top = y, Right = x + width, Bottom = y + height },
                    Visible = true
                };
                if (NativeMethods.DwmUpdateThumbnailProperties(thumbnail, ref properties) == 0)
                {
                    _thumbnails.Add(thumbnail);
                    return true;
                }
            }

            NativeMethods.DwmUnregisterThumbnail(thumbnail);
            return false;
        }

        private void ReleaseThumbnails()
        {
            foreach (IntPtr thumbnail in _thumbnails) NativeMethods.DwmUnregisterThumbnail(thumbnail);
            _thumbnails.Clear();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            ReleaseThumbnails();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ReleaseThumbnails();
                _tips.Dispose();
                _headingFont.Dispose();
                _tileFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class WindowTile : Button
        {
            private readonly Palette _palette;
            private readonly float _scale;
            private bool _hover;
            public bool HasThumbnail;

            public WindowTile(string title, Font font, Palette palette, float scale)
            {
                Text = title;
                Font = font;
                UseMnemonic = false;
                FlatStyle = FlatStyle.Flat;
                Cursor = Cursors.Hand;
                _palette = palette;
                _scale = scale;
                SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            }

            private int S(float value) { return (int)Math.Round(value * _scale); }

            public Rectangle PreviewBounds
            {
                get { return Rectangle.FromLTRB(S(6), S(6), Width - S(6), Height - S(28)); }
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(_palette.Card);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var bounds = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
                using (GraphicsPath path = Theme.RoundRect(bounds, S(7)))
                using (var fill = new SolidBrush(_hover ? _palette.Hover : _palette.Input))
                using (var border = new Pen(Focused ? Theme.Accent : _palette.InputBorder, Focused ? S(1.5f) : 1f))
                {
                    e.Graphics.FillPath(fill, path);
                    e.Graphics.DrawPath(border, path);
                }

                Rectangle label = HasThumbnail
                    ? Rectangle.FromLTRB(S(9), PreviewBounds.Bottom, Width - S(9), Height)
                    : Rectangle.Inflate(ClientRectangle, -S(9), -S(6));
                TextRenderer.DrawText(e.Graphics, Text, Font, label, _palette.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }
    }
}
