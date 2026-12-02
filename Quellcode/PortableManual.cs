// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Drawing;
using System.Windows.Forms;

namespace WindowGrid
{
    internal sealed class PortableManual : Form
    {
        private readonly Palette _palette;
        private readonly Font _heading, _copy;
        private readonly float _scale;
        private readonly FlowLayoutPanel _sections;
        private readonly Panel _viewport;
        private readonly ScrollTrack _scrollBar;
        private int _offset;
        private int _wheelDelta;

        public static void ShowFor(IWin32Window owner)
        {
            using (var form = new PortableManual(owner)) form.ShowDialog(owner);
        }

        private PortableManual(IWin32Window owner)
        {
            _palette = Theme.Current;
            using (Graphics graphics = Graphics.FromHwnd(owner.Handle)) _scale = graphics.DpiX / 96f;
            _heading = Theme.UiFont(17 * _scale, FontStyle.Bold);
            _copy = Theme.UiFont(14 * _scale, FontStyle.Regular);
            Text = Ui.Get(TextId.Manual) + " – " + AppInfo.Name;
            BackColor = _palette.Back;
            ForeColor = _palette.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            var bounds = Screen.FromHandle(owner.Handle).WorkingArea;
            ClientSize = new Size(Math.Min(S(660), bounds.Width - S(24)), Math.Min(S(560), bounds.Height - S(54)));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (ArgumentException) { }

            _viewport = new Panel { Dock = DockStyle.Fill, BackColor = _palette.Card };
            _sections = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown, WrapContents = false,
                BackColor = _palette.Card, Padding = new Padding(S(18), S(10), S(18), S(16))
            };
            _viewport.Controls.Add(_sections);
            _scrollBar = new ScrollTrack(this) { Dock = DockStyle.Right, Width = S(15) };
            var footer = new Panel { Dock = DockStyle.Bottom, Height = S(56), BackColor = _palette.Back };
            var close = new ModernButton
            {
                Text = Ui.Get(TextId.Close), Primary = true, BackColor = _palette.Back,
                Bounds = new Rectangle(ClientSize.Width - S(130), S(10), S(112), S(34))
            };
            close.Click += delegate { Close(); };
            footer.Controls.Add(close);
            var body = new Panel { Dock = DockStyle.Fill, BackColor = _palette.Card };
            body.Controls.Add(_viewport);
            body.Controls.Add(_scrollBar);
            Controls.Add(body);
            Controls.Add(footer);
            _viewport.SizeChanged += delegate { LayoutSections(); };

            AddSection(TextId.ManualGridHeading, TextId.ManualGridBody);
            AddSection(TextId.ManualGridKeysHeading, TextId.ManualGridKeysBody);
            AddSection(TextId.ManualShortcutsHeading, TextId.ManualShortcutsBody);
            AddSection(TextId.ManualLayoutsHeading, TextId.ManualLayoutsBody);
            AddSection(TextId.ManualSnapHeading, TextId.ManualSnapBody);
            AddSection(TextId.ManualSettingsHeading, TextId.ManualSettingsBody);
            if (AppInfo.IsPortable)
                AddSection(TextId.ManualPortableHeading, AppInfo.IsPreview ? TextId.ManualPreviewBody : TextId.ManualPortableBody);
            LayoutSections();
            ActiveControl = close;
        }

        private int S(int value) { return (int)Math.Round(value * _scale); }

        private void AddSection(TextId heading, TextId body)
        {
            AddText(Ui.Get(heading), _heading, _palette.Text, new Padding(0, S(10), 0, S(5)));
            AddText(Ui.Get(body), _copy, _palette.SubText, new Padding(0, 0, 0, S(9)));
        }

        private void AddText(string text, Font font, Color color, Padding margin)
        {
            _sections.Controls.Add(new Label {
                Text = text, AutoSize = true, Margin = margin,
                Font = font, ForeColor = color, BackColor = _palette.Card, UseMnemonic = false
            });
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.UseDarkTitleBar(Handle, _palette.Dark);
            NativeMethods.UseRoundCorners(Handle);
        }

        private int ScrollRange { get { return Math.Max(0, _sections.Height - _viewport.Height); } }

        private void LayoutSections()
        {
            if (_viewport.Width <= _sections.Padding.Horizontal) return;
            _sections.SuspendLayout();
            int width = _viewport.Width - _sections.Padding.Horizontal;
            int height = _sections.Padding.Vertical;
            foreach (Control section in _sections.Controls)
            {
                section.MaximumSize = new Size(width, 0);
                height += section.GetPreferredSize(new Size(width, 0)).Height + section.Margin.Vertical;
            }
            _sections.Size = new Size(_viewport.Width, height);
            _sections.ResumeLayout();
            ScrollTo(_offset);
        }

        private void ScrollTo(int offset)
        {
            _offset = Math.Max(0, Math.Min(offset, ScrollRange));
            _sections.Top = -_offset;
            _scrollBar.Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            _wheelDelta += e.Delta;
            int notches = _wheelDelta / 120;
            _wheelDelta %= 120;
            int lines = SystemInformation.MouseWheelScrollLines;
            int step = lines < 0 ? _viewport.Height : lines * S(16);
            ScrollTo(_offset - notches * step);
            var handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape: Close(); break;
                case Keys.Home: ScrollTo(0); break;
                case Keys.End: ScrollTo(ScrollRange); break;
                case Keys.Up: ScrollTo(_offset - S(24)); break;
                case Keys.Down: ScrollTo(_offset + S(24)); break;
                case Keys.PageUp: ScrollTo(_offset - _viewport.Height); break;
                case Keys.PageDown: ScrollTo(_offset + _viewport.Height); break;
                default: return base.ProcessCmdKey(ref msg, keyData);
            }
            return true;
        }

        private sealed class ScrollTrack : Control
        {
            private readonly PortableManual _manual;
            private int _grab;

            internal ScrollTrack(PortableManual manual)
            {
                _manual = manual;
                BackColor = manual._palette.Card;
                SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            private Rectangle Thumb()
            {
                if (_manual.ScrollRange == 0) return Rectangle.Empty;
                int margin = _manual.S(6);
                int track = Math.Max(1, Height - 2 * margin);
                int height = Math.Min(track, Math.Max(_manual.S(26), (int)((long)track * Height / (Height + _manual.ScrollRange))));
                int top = margin + (int)((long)(track - height) * _manual._offset / _manual.ScrollRange);
                return new Rectangle(_manual.S(4), top, _manual.S(7), height);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                Rectangle thumb = Thumb();
                if (thumb.IsEmpty) return;
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var shape = Theme.RoundRect(thumb, thumb.Width / 2f))
                using (var brush = new SolidBrush(Theme.Blend(_manual._palette.Card, _manual._palette.Text, Capture ? 0.62f : 0.43f)))
                    e.Graphics.FillPath(brush, shape);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                Rectangle thumb = Thumb();
                if (e.Button != MouseButtons.Left || thumb.IsEmpty) return;
                if (e.Y < thumb.Top || e.Y >= thumb.Bottom)
                {
                    _manual.ScrollTo(_manual._offset + (e.Y < thumb.Top ? -Height : Height));
                    return;
                }
                _grab = e.Y - thumb.Top;
                Capture = true;
                Invalidate();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!Capture) return;
                int travel = Height - 2 * _manual.S(6) - Thumb().Height;
                if (travel > 0) _manual.ScrollTo((int)((long)(e.Y - _grab - _manual.S(6)) * _manual.ScrollRange / travel));
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button == MouseButtons.Left) Capture = false;
            }

            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                Invalidate();
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                _heading.Dispose();
                _copy.Dispose();
            }
        }
    }
}
