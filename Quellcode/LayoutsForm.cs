// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WindowGrid
{
    internal sealed class LayoutsForm : Form
    {
        private readonly ModernButton _monitors = ChoiceButton(TextId.LayoutMonitor);
        private readonly ModernButton _layouts = ChoiceButton(TextId.LayoutToEdit);
        private readonly ModernButton _defaultLayout = ChoiceButton(TextId.LayoutDefaultForMonitor);
        private readonly ModernButton _dividerSnap = ChoiceButton(TextId.LayoutDividerSnap);
        private readonly TextField _name = new TextField { MaxLength = ZoneLayout.MaxNameLength, Dock = DockStyle.Fill };
        private readonly HotkeyBox _key = new HotkeyBox { Size = new Size(108, 30) };
        private readonly ModernButton _mouseGallery = ChoiceButton(TextId.LayoutMouseGallery);
        private readonly ToggleSwitch _offer = new ToggleSwitch();
        private readonly ToggleSwitch _remember = new ToggleSwitch();
        private readonly ToggleSwitch _neighbors = new ToggleSwitch();
        private readonly LayoutPreview _preview = new LayoutPreview { Dock = DockStyle.Fill };
        private readonly ModernButton _new, _duplicate, _delete, _splitVertical, _splitHorizontal, _merge, _bind;
        private readonly LayoutMonitor[] _connectedMonitors;
        private readonly Font _editorFont;
        private readonly bool _startWithNewLayout;
        private readonly LayoutEditorPreferences _preferences;
        private int _snapDivisions;
        private string _customSnapFraction;
        private LayoutMonitor _monitor;
        private ZoneLayout _editingLayout;
        private ContextMenuStrip _choices;
        private bool _refreshing;

        public LayoutOptions Result { get; private set; }
        public QuickZone[] Shortcuts { get; private set; }

        public LayoutsForm(LayoutOptions options, QuickZone[] shortcuts, Point preferredMonitor, Icon icon, Guid? preferredLayout, bool createNew)
        {
            _preferences = Demo.Active ? new LayoutEditorPreferences() : LayoutEditorPreferences.Read(LayoutEditorPreferences.FilePath);
            Result = options.Clone();
            Shortcuts = shortcuts.Select(zone => zone.Clone()).ToArray();
            Text = Ui.Get(TextId.WindowLayouts);
            Icon = icon;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            KeyPreview = true;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            _editorFont = new Font(Theme.FontFamilyName, 10f);
            Font = _editorFont;
            ClientSize = new Size(780, 650);
            MinimumSize = new Size(655, 570);
            if (!_preferences.Bounds.IsEmpty)
            {
                Rectangle work = LayoutEditorPreferences.WorkingArea(_preferences.Bounds, Screen.FromPoint(preferredMonitor).WorkingArea,
                    Screen.AllScreens.Select(screen => screen.WorkingArea));
                StartPosition = FormStartPosition.Manual;
                Location = LayoutEditorPreferences.FitWindow(_preferences.Bounds, Bounds, work, MinimumSize).Location;
            }

            var content = new TableLayoutPanel { ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill, Padding = new Padding(18) };
            content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 164));
            content.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            Controls.Add(content);

            var editor = new TableLayoutPanel { ColumnCount = 1, RowCount = 4, Dock = DockStyle.Fill, Margin = Padding.Empty };
            const int toolRowHeight = 39;
            editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 148));
            editor.RowStyles.Add(new RowStyle(SizeType.Absolute, toolRowHeight));
            editor.RowStyles.Add(new RowStyle(SizeType.Absolute, toolRowHeight));
            editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            AddCard(content, editor, 0);

            var fields = new TableLayoutPanel { ColumnCount = 5, RowCount = 4, Dock = DockStyle.Fill, Margin = Padding.Empty };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 142));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            for (int i = 0; i < fields.RowCount; i++) fields.RowStyles.Add(new RowStyle(SizeType.Percent, 25));
            fields.Controls.Add(Label(TextId.LayoutToEdit), 0, 0);
            fields.Controls.Add(_layouts, 1, 0);
            fields.SetColumnSpan(_layouts, 4);
            fields.Controls.Add(Label(TextId.Name), 0, 1);
            fields.Controls.Add(_name, 1, 1);
            _new = MakeButton(TextId.LayoutNew, NewLayout);
            _duplicate = MakeButton(TextId.LayoutDuplicateShort, Duplicate);
            _delete = MakeButton(TextId.LayoutDeleteShort, Delete);
            fields.Controls.Add(_new, 2, 1);
            fields.Controls.Add(_duplicate, 3, 1);
            fields.Controls.Add(_delete, 4, 1);
            fields.Controls.Add(Label(TextId.LayoutMonitor), 0, 2);
            fields.Controls.Add(_monitors, 1, 2);
            fields.SetColumnSpan(_monitors, 4);
            fields.Controls.Add(Label(TextId.LayoutDefaultForMonitor), 0, 3);
            fields.Controls.Add(_defaultLayout, 1, 3);
            fields.SetColumnSpan(_defaultLayout, 4);
            editor.Controls.Add(fields, 0, 0);
            var dividerOptions = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
            dividerOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            dividerOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 252));
            _dividerSnap.AccentOutline = true;
            dividerOptions.Controls.Add(Label(TextId.LayoutDividerHint, true), 0, 0);
            dividerOptions.Controls.Add(_dividerSnap, 1, 0);
            editor.Controls.Add(dividerOptions, 0, 1);
            _customSnapFraction = _preferences.CustomSnapFraction;
            SetSnapDivisions(_preferences.SnapDivisions);
            _dividerSnap.Click += delegate
            {
                var choices = new[] { ZoneLayout.CommonSnapDivisions, ZoneLayout.CustomSnapDivisions }
                    .Concat(Enumerable.Range(2, ZoneLayout.MaxSnapDivisions - 1)).Concat(new[] { ZoneLayout.NoSnapDivisions });
                ShowChoices(_dividerSnap, choices, _snapDivisions, SnapLabel, divisions =>
                {
                    if (divisions == ZoneLayout.CustomSnapDivisions) EditCustomSnapFraction();
                    else SetSnapDivisions(divisions);
                });
            };

            var tools = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
            for (int i = 0; i < 4; i++) tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            tools.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _splitVertical = MakeButton(TextId.LayoutSplitVertical, delegate { Split(true); });
            _splitHorizontal = MakeButton(TextId.LayoutSplitHorizontal, delegate { Split(false); });
            _merge = MakeButton(TextId.LayoutMerge, delegate { _preview.MergeMode = !_preview.MergeMode; UpdateButtons(); });
            _bind = MakeButton(TextId.ShortcutAssign, AssignShortcut);
            tools.Controls.Add(_splitVertical, 0, 0);
            tools.Controls.Add(_splitHorizontal, 1, 0);
            tools.Controls.Add(_merge, 2, 0);
            tools.Controls.Add(_bind, 3, 0);
            editor.Controls.Add(tools, 0, 2);
            editor.Controls.Add(_preview, 0, 3);

            var optionsTable = new TableLayoutPanel { ColumnCount = 2, RowCount = 5, Dock = DockStyle.Fill, Margin = Padding.Empty };
            optionsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            optionsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
            optionsTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            optionsTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            for (int row = 2; row < optionsTable.RowCount; row++) optionsTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / 3));
            AddCard(content, optionsTable, 1);
            optionsTable.Controls.Add(Label(TextId.LayoutDragKey), 0, 0);
            _key.Anchor = AnchorStyles.Right;
            optionsTable.Controls.Add(_key, 1, 0);
            optionsTable.Controls.Add(Label(TextId.LayoutMouseGallery), 0, 1);
            optionsTable.Controls.Add(_mouseGallery, 1, 1);
            _mouseGallery.Click += delegate { ChooseMouseGalleryPosition(); };
            AddToggle(optionsTable, TextId.LayoutOfferWindows, _offer, 2);
            AddToggle(optionsTable, TextId.LayoutRememberWindows, _remember, 3);
            AddToggle(optionsTable, TextId.LayoutNeighborKeys, _neighbors, 4);

            var actions = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0) };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            actions.Controls.Add(Label(TextId.LayoutSaveHint, true), 0, 0);
            actions.Controls.Add(MakeButton(TextId.Cancel, delegate { DialogResult = DialogResult.Cancel; }), 1, 0);
            var apply = MakeButton(TextId.LayoutUse, Apply);
            apply.Primary = true;
            actions.Controls.Add(apply, 2, 0);
            content.Controls.Add(actions, 0, 2);

            _name.AccessibleName = Ui.Get(TextId.Name);
            _key.AccessibleName = Ui.Get(TextId.LayoutDragKey);
            _preview.AccessibleName = Ui.Get(TextId.WindowLayouts);
            _name.TextChanged += delegate
            {
                if (_refreshing || _editingLayout == null) return;
                _editingLayout.Name = _name.Text.Trim();
                SetChoiceLabel(_layouts, TextId.LayoutToEdit, LayoutLabel(_editingLayout));
                LoadMonitorAssignment();
            };
            _preview.SelectionChanged += delegate { UpdateButtons(); };
            _preview.MergeZones = MergeZones;
            _key.Key = Result.Key;
            SetChoiceLabel(_mouseGallery, TextId.LayoutMouseGallery, Ui.Get(MouseGalleryChoice));
            _offer.Checked = Result.OfferWindows;
            _remember.Checked = Result.Remember;
            _neighbors.Checked = Result.NeighborKeys;

            _connectedMonitors = LayoutMonitor.Attached().Values.OrderByDescending(item => item.Screen.Primary)
                .ThenBy(item => item.Screen.Bounds.Left).ThenBy(item => item.Screen.Bounds.Top).ToArray();
            _monitor = _connectedMonitors.FirstOrDefault(item => item.Screen.Bounds.Contains(preferredMonitor))
                ?? _connectedMonitors.FirstOrDefault();
            _editingLayout = (preferredLayout.HasValue ? Result.Find(preferredLayout.Value) : null)
                ?? ActiveLayout ?? Result.Layouts.FirstOrDefault();
            _monitors.Enabled = _connectedMonitors.Length > 0;
            _monitors.Click += delegate
            {
                ShowChoices(_monitors, _connectedMonitors, _monitor, item => item.ToString(), item =>
                {
                    _monitor = item;
                    LoadLayout();
                });
            };
            _layouts.Click += delegate
            {
                ShowChoices(_layouts, Result.Layouts, _editingLayout, LayoutLabel, item =>
                {
                    _editingLayout = item;
                    LoadLayout();
                });
            };
            _defaultLayout.Click += delegate
            {
                ShowChoices(_defaultLayout, new[] { (ZoneLayout)null }.Concat(Result.Layouts), ActiveLayout, LayoutLabel, AssignLayout);
            };
            _startWithNewLayout = createNew && Result.Layouts.Count < LayoutOptions.MaxLayouts;
            if (_startWithNewLayout) NewLayout();
            else LoadLayout();
            ApplyTheme();
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.UseDarkTitleBar(Handle, Theme.IsDark);
            NativeMethods.UseRoundCorners(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Rectangle work = LayoutEditorPreferences.WorkingArea(_preferences.Bounds, Screen.FromControl(this).WorkingArea,
                Screen.AllScreens.Select(screen => screen.WorkingArea));
            Rectangle restored = LayoutEditorPreferences.FitWindow(_preferences.Bounds, Bounds, work, MinimumSize);
            MinimumSize = new Size(Math.Min(MinimumSize.Width, work.Width), Math.Min(MinimumSize.Height, work.Height));
            Bounds = restored;
            if (_startWithNewLayout) _name.FocusAndSelectAll();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            if (!Demo.Active && bounds.Width > 0 && bounds.Height > 0 &&
                (bounds != _preferences.Bounds || _snapDivisions != _preferences.SnapDivisions ||
                    _customSnapFraction != _preferences.CustomSnapFraction))
            {
                _preferences.Bounds = bounds;
                _preferences.SnapDivisions = _snapDivisions;
                _preferences.CustomSnapFraction = _customSnapFraction;
                try { _preferences.Save(LayoutEditorPreferences.FilePath); }
                catch (Exception ex) { Log.Write("Layout editor preferences", ex); }
            }
            base.OnFormClosed(e);
        }

        private static string SnapLabel(int divisions)
        {
            if (divisions == ZoneLayout.NoSnapDivisions) return Ui.Get(TextId.LayoutSnapOff);
            if (divisions == ZoneLayout.CommonSnapDivisions) return Ui.Get(TextId.LayoutSnapCommon);
            if (divisions == ZoneLayout.CustomSnapDivisions) return Ui.Get(TextId.LayoutSnapCustom) + "…";
            return Ui.Get(TextId.LayoutSnapDivisions, divisions);
        }

        private void SetSnapDivisions(int divisions)
        {
            _snapDivisions = divisions;
            string choice = divisions == ZoneLayout.CustomSnapDivisions ? ZoneLayout.NormalizeName(_customSnapFraction) : SnapLabel(divisions);
            string label = Ui.Get(TextId.LayoutDividerSnap) + " · " + choice;
            _dividerSnap.Text = label;
            _dividerSnap.AccessibleName = label;
            _preview.SetSnapMarks(divisions, _customSnapFraction);
        }

        private void EditCustomSnapFraction()
        {
            if (_choices != null && _choices.Visible) _choices.Close();
            using (var dialog = new Form
            {
                Text = Ui.Get(TextId.LayoutSnapCustom), Icon = Icon, StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                ShowInTaskbar = false, KeyPreview = true, AutoScaleDimensions = new SizeF(96, 96),
                AutoScaleMode = AutoScaleMode.Dpi, Font = Font, ClientSize = new Size(468, 192)
            })
            {
                var fields = new TableLayoutPanel { ColumnCount = 1, RowCount = 4, Dock = DockStyle.Fill, Padding = new Padding(18) };
                fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
                fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
                fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
                fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                Label hint = Label(TextId.LayoutSnapCustomHint, true);
                hint.Text = Ui.Get(TextId.LayoutSnapCustomHint, Ui.Percent(ZoneLayout.Fraction(ZoneLayout.Minimum)),
                    Ui.Percent(ZoneLayout.Fraction(ZoneLayout.Units - ZoneLayout.Minimum)));
                var input = new TextField
                {
                    Text = _customSnapFraction, MaxLength = ZoneLayout.MaxNameLength, Dock = DockStyle.Fill,
                    AccessibleName = dialog.Text
                };
                Label error = Label(TextId.LayoutSnapCustomInvalid);
                error.Visible = false;
                string fraction = null;
                Action apply = delegate
                {
                    int position;
                    if (ZoneLayout.TryCustomSnapFraction(input.Text, out fraction, out position))
                        dialog.DialogResult = DialogResult.OK;
                    else
                    {
                        error.Visible = true;
                        input.FocusAndSelectAll();
                    }
                };
                input.TextChanged += delegate { error.Visible = false; };

                var buttons = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
                buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
                buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
                buttons.Controls.Add(MakeButton(TextId.Cancel, delegate { dialog.DialogResult = DialogResult.Cancel; }), 1, 0);
                ModernButton confirm = MakeButton(TextId.LayoutUse, apply);
                confirm.Primary = true;
                buttons.Controls.Add(confirm, 2, 0);
                fields.Controls.Add(hint, 0, 0);
                fields.Controls.Add(input, 0, 1);
                fields.Controls.Add(error, 0, 2);
                fields.Controls.Add(buttons, 0, 3);
                dialog.Controls.Add(fields);

                Palette palette = Theme.Current;
                dialog.BackColor = palette.Back;
                dialog.ForeColor = palette.Text;
                ApplyTheme(dialog, palette, false);
                error.ForeColor = palette.Dark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(196, 43, 28);
                dialog.HandleCreated += delegate { NativeMethods.UseDarkTitleBar(dialog.Handle, palette.Dark); };
                dialog.Shown += delegate { input.FocusAndSelectAll(); };
                dialog.KeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Escape) dialog.DialogResult = DialogResult.Cancel;
                    else if (e.KeyData == Keys.Enter && !(dialog.ActiveControl is ModernButton)) apply();
                    else return;
                    e.SuppressKeyPress = true;
                };

                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                _customSnapFraction = fraction;
                SetSnapDivisions(ZoneLayout.CustomSnapDivisions);
            }
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape && (_choices == null || !_choices.Visible))
            {
                if (_preview.MergeMode)
                {
                    _preview.MergeMode = false;
                    UpdateButtons();
                    return true;
                }
                DialogResult = DialogResult.Cancel;
                return true;
            }
            return base.ProcessDialogKey(keyData);
        }

        private ZoneLayout ActiveLayout { get { return _monitor == null ? null : Result.Active(_monitor.Id); } }

        private static string LayoutLabel(ZoneLayout layout)
        {
            return layout == null ? Ui.Get(TextId.LayoutNone) : ZoneLayout.NormalizeName(layout.Name);
        }

        private void LoadLayout()
        {
            SetChoiceLabel(_monitors, TextId.LayoutMonitor, _monitor == null ? Ui.Get(TextId.LayoutNone) : _monitor.ToString());
            SetChoiceLabel(_layouts, TextId.LayoutToEdit, LayoutLabel(_editingLayout));
            _layouts.Enabled = Result.Layouts.Count > 0;
            LoadMonitorAssignment();
            _refreshing = true;
            _name.Text = _editingLayout == null ? "" : _editingLayout.Name;
            _name.Enabled = _editingLayout != null;
            _refreshing = false;
            Size previewSize = (_monitor == null ? Screen.FromControl(this) : _monitor.Screen).WorkingArea.Size;
            _preview.ShowLayout(_editingLayout, previewSize);
            UpdateButtons();
        }

        private void LoadMonitorAssignment()
        {
            SetChoiceLabel(_defaultLayout, TextId.LayoutDefaultForMonitor, LayoutLabel(ActiveLayout));
            _defaultLayout.Enabled = _monitor != null;
        }

        private void AssignLayout(ZoneLayout layout)
        {
            if (_monitor == null) return;
            if (layout == null) Result.Monitors.Remove(_monitor.Id);
            else if (Result.Monitors.ContainsKey(_monitor.Id) || Result.Monitors.Count < LayoutOptions.MaxMonitors)
                Result.Monitors[_monitor.Id] = layout.Id;
            else
            {
                MessageBox.Show(this, Ui.Get(TextId.LayoutMonitorLimit), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            LoadMonitorAssignment();
        }

        private TextId MouseGalleryChoice
        {
            get
            {
                if (!Result.OpenGalleryWithMouse) return TextId.LayoutMouseGalleryOff;
                return Result.MouseGalleryNearCursor ? TextId.LayoutMouseNearCursor : TextId.LayoutMouseMonitorTop;
            }
        }

        private void ChooseMouseGalleryPosition()
        {
            var choices = new[] { TextId.LayoutMouseNearCursor, TextId.LayoutMouseMonitorTop, TextId.LayoutMouseGalleryOff };
            ShowChoices(_mouseGallery, choices, MouseGalleryChoice, choice => Ui.Get(choice), choice =>
            {
                Result.OpenGalleryWithMouse = choice != TextId.LayoutMouseGalleryOff;
                if (Result.OpenGalleryWithMouse) Result.MouseGalleryNearCursor = choice == TextId.LayoutMouseNearCursor;
                SetChoiceLabel(_mouseGallery, TextId.LayoutMouseGallery, Ui.Get(choice));
            });
        }

        private void ShowChoices<T>(ModernButton anchor, IEnumerable<T> options, T current, Func<T, string> label, Action<T> select)
        {
            if (_choices != null) _choices.Dispose();
            float scale = anchor.Height / 34f;
            float radius = 8f * scale;
            MenuTheme theme = MenuTheme.Current(Theme.IsDark);
            var menu = MenuHelper.CreateSettingsMenu(theme, scale, radius);
            _choices = menu;
            menu.MinimumSize = new Size(anchor.Width, 0);
            menu.Opened += delegate { MenuHelper.RoundCorners(menu, radius); };
            GlyphMenuItem selected = null;
            foreach (T option in options)
            {
                T value = option;
                var entry = MenuHelper.CreateSettingsItem(menu, theme, scale, label(value), '\0', delegate { select(value); });
                entry.Checked = EqualityComparer<T>.Default.Equals(value, current);
                if (entry.Checked) selected = entry;
                menu.Items.Add(entry);
            }
            anchor.Focus();
            MenuHelper.ShowOnScreen(menu, anchor, new Point(anchor.Width, anchor.Height + (int)(4f * scale)),
                ToolStripDropDownDirection.BelowLeft);
            if (selected != null) selected.Select();
        }

        private void UpdateButtons()
        {
            ZoneLayout layout = _editingLayout;
            bool selected = layout != null && _preview.Selected >= 0;
            _new.Enabled = Result.Layouts.Count < LayoutOptions.MaxLayouts;
            _duplicate.Enabled = layout != null && _new.Enabled;
            _bind.Enabled = selected && !_preview.MergeMode;
            _delete.Enabled = layout != null && Result.Layouts.Count > 1;
            _splitVertical.Enabled = selected && layout.Zones.Count < ZoneLayout.MaxZones &&
                layout.Zones[_preview.Selected].Bounds.Width >= ZoneLayout.Minimum * 2;
            _splitHorizontal.Enabled = selected && layout.Zones.Count < ZoneLayout.MaxZones &&
                layout.Zones[_preview.Selected].Bounds.Height >= ZoneLayout.Minimum * 2;
            _merge.Enabled = selected && layout.Zones.Count > 1;
            _merge.Text = Ui.Get(_preview.MergeMode ? TextId.LayoutMergeChoose : TextId.LayoutMerge);
            int[] assigned = layout == null || !selected ? new int[0] :
                Enumerable.Range(0, Shortcuts.Length).Where(i => Shortcuts[i].IsLinked &&
                    Shortcuts[i].Target.LayoutId == layout.Id && Shortcuts[i].Target.ZoneId == layout.Zones[_preview.Selected].Id)
                    .Select(i => i + 1).ToArray();
            _bind.Text = assigned.Length == 0 ? Ui.Get(TextId.ShortcutAssign)
                : Ui.Get(TextId.ShortcutAssigned, string.Join(", ", assigned.Select(n => n.ToString()).ToArray()));
        }

        private void NewLayout()
        {
            AddLayout(ZoneLayout.SingleZone(Ui.Get(TextId.LayoutNewName)));
        }

        private void Duplicate()
        {
            ZoneLayout source = _editingLayout;
            string name = Ui.Get(TextId.LayoutCopyName, source.Name);
            AddLayout(new ZoneLayout(Guid.NewGuid(), name.Substring(0, Math.Min(ZoneLayout.MaxNameLength, name.Length)), source.Zones));
        }

        private void AddLayout(ZoneLayout layout)
        {
            if (Result.Layouts.Count >= LayoutOptions.MaxLayouts) return;
            Result.Layouts.Add(layout);
            _editingLayout = layout;
            LoadLayout();
            _name.FocusAndSelectAll();
        }

        private void Delete()
        {
            ZoneLayout layout = _editingLayout;
            if (layout == null || Result.Layouts.Count <= 1) return;
            QuickZone[] linked = LinkedShortcuts(layout.Id, Guid.Empty);
            string prompt = Ui.Get(TextId.LayoutDeletePrompt, layout.Name);
            if (linked.Length > 0) prompt += Environment.NewLine + Environment.NewLine + Ui.Get(TextId.ShortcutKeepArea);
            if (MessageBox.Show(this, prompt, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            foreach (QuickZone shortcut in linked) shortcut.Detach(Result);
            foreach (string key in Result.Monitors.Where(item => item.Value == layout.Id).Select(item => item.Key).ToArray())
                Result.Monitors.Remove(key);
            Result.Layouts.Remove(layout);
            _editingLayout = ActiveLayout ?? Result.Layouts[0];
            LoadLayout();
        }

        private QuickZone[] LinkedShortcuts(Guid layout, Guid zone)
        {
            return Shortcuts.Where(item => item.IsLinked && item.Target.LayoutId == layout &&
                (zone == Guid.Empty || item.Target.ZoneId == zone)).ToArray();
        }

        private bool MergeZones(int keep, int remove)
        {
            if (!_editingLayout.CanMerge(keep, remove))
            {
                MessageBox.Show(this, Ui.Get(TextId.LayoutMergeInvalid), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            QuickZone[] linked = LinkedShortcuts(_editingLayout.Id, _editingLayout.Zones[remove].Id);
            if (linked.Length > 0 && MessageBox.Show(this, Ui.Get(TextId.ShortcutMergeKeepArea), Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
            foreach (QuickZone shortcut in linked) shortcut.Detach(Result);
            return _editingLayout.Merge(keep, remove);
        }

        private void AssignShortcut()
        {
            if (_editingLayout == null || _preview.Selected < 0) return;
            ZoneLayout layout = _editingLayout;
            LayoutZone zone = layout.Zones[_preview.Selected];
            int active = Array.FindIndex(Shortcuts, item => item.IsLinked &&
                item.Target.LayoutId == layout.Id && item.Target.ZoneId == zone.Id);
            ShowChoices(_bind, Enumerable.Range(0, Shortcuts.Length), active, i =>
            {
                string description = Shortcuts[i].LinkDescription(Result);
                return (i + 1) + " · " + (description.Length == 0 ? Shortcuts[i].DisplayName(i) : description);
            }, i =>
            {
                Shortcuts[i].SetTarget(new ShortcutTarget(layout.Id, zone.Id, zone.Bounds), Result);
                UpdateButtons();
            });
        }

        private void Split(bool vertical)
        {
            if (_editingLayout.Split(_preview.Selected, vertical))
            {
                _preview.MergeMode = false;
                _preview.Invalidate();
                UpdateButtons();
            }
        }

        private void Apply()
        {
            if (Result.Layouts.Any(layout => string.IsNullOrWhiteSpace(layout.Name) || layout.Name.Any(char.IsControl)))
            {
                MessageBox.Show(this, Ui.Get(TextId.LayoutNameRequired), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (_key.Key < 7 || _key.Key > 254 || _key.Key == 27)
            {
                MessageBox.Show(this, Ui.Get(TextId.LayoutInvalidKey), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            foreach (ZoneLayout layout in Result.Layouts) layout.Name = ZoneLayout.NormalizeName(layout.Name);
            foreach (QuickZone shortcut in Shortcuts) shortcut.SetTarget(shortcut.Target, Result);
            Result.Key = _key.Key;
            Result.OfferWindows = _offer.Checked;
            Result.Remember = _remember.Checked;
            Result.NeighborKeys = _neighbors.Checked;
            DialogResult = DialogResult.OK;
        }

        private static void AddCard(TableLayoutPanel container, Control contents, int row)
        {
            var card = new Card { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10), Padding = new Padding(14, 10, 14, 10) };
            card.Controls.Add(contents);
            container.Controls.Add(card, 0, row);
        }

        private static void AddToggle(TableLayoutPanel container, TextId id, ToggleSwitch toggle, int row)
        {
            var label = Label(id);
            label.Cursor = Cursors.Hand;
            label.Click += delegate { toggle.Focus(); toggle.Checked = !toggle.Checked; };
            toggle.AccessibleName = label.Text;
            toggle.AccessibleRole = AccessibleRole.CheckButton;
            toggle.Size = new Size(44, 22);
            toggle.Anchor = AnchorStyles.Right;
            container.Controls.Add(label, 0, row);
            container.Controls.Add(toggle, 1, row);
        }

        private static Label Label(TextId id, bool muted = false)
        {
            return new Label
            {
                Text = Ui.Get(id), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true, UseMnemonic = false, Tag = muted, Margin = new Padding(3, 0, 10, 0)
            };
        }

        private static ModernButton MakeButton(TextId id, Action action)
        {
            var button = new ModernButton
            {
                Text = Ui.Get(id), Dock = DockStyle.Fill, AccessibleRole = AccessibleRole.PushButton
            };
            button.Click += delegate { action(); };
            return button;
        }

        private static ModernButton ChoiceButton(TextId id)
        {
            return new ModernButton { HasDropDown = true, Dock = DockStyle.Fill, AccessibleName = Ui.Get(id), AccessibleRole = AccessibleRole.ButtonDropDown };
        }

        private static void SetChoiceLabel(ModernButton button, TextId id, string name)
        {
            button.Text = name;
            button.AccessibleName = Ui.Get(id) + " · " + name;
        }

        private void ApplyTheme()
        {
            Palette palette = Theme.Current;
            BackColor = palette.Back;
            ForeColor = palette.Text;
            ApplyTheme(this, palette, false);
            if (IsHandleCreated) NativeMethods.UseDarkTitleBar(Handle, palette.Dark);
        }

        private static void ApplyTheme(Control parent, Palette palette, bool inCard)
        {
            foreach (Control control in parent.Controls)
            {
                bool card = control is Card;
                control.BackColor = inCard || card ? palette.Card : palette.Back;
                control.ForeColor = control.Tag is bool && (bool)control.Tag ? palette.SubText : palette.Text;
                if (!(control is TextField)) ApplyTheme(control, palette, inCard || card);
                control.Invalidate();
            }
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed || Disposing) return;
                    if (_choices != null && _choices.Visible) _choices.Close();
                    ApplyTheme();
                });
            }
            catch (InvalidOperationException) { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                if (_choices != null) _choices.Dispose();
            }
            base.Dispose(disposing);
            if (disposing && _editorFont != null) _editorFont.Dispose();
        }
    }

    internal sealed class LayoutPreview : Control
    {
        private ZoneLayout _layout;
        private Size _monitor;
        private LayoutDivider _divider;
        private SortedDictionary<int, string> _snapMarks;
        private int _pointerOffset;
        public int Selected { get; private set; }
        public bool MergeMode;
        public event Action SelectionChanged;
        public Func<int, int, bool> MergeZones;

        public LayoutPreview()
        {
            TabStop = false;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        public void SetSnapMarks(int divisions, string customFraction)
        {
            _snapMarks = ZoneLayout.SnapMarks(divisions, customFraction);
            Invalidate();
        }

        public void ShowLayout(ZoneLayout layout, Size monitor)
        {
            _layout = layout;
            _monitor = monitor;
            _divider = null;
            Selected = -1;
            MergeMode = false;
            Invalidate();
        }

        private Rectangle Surface
        {
            get
            {
                if (_monitor.Width <= 0 || _monitor.Height <= 0) return Rectangle.Empty;
                Size available = new Size(Math.Max(1, Width - 12), Math.Max(1, Height - 12));
                double scale = Math.Min(available.Width / (double)_monitor.Width, available.Height / (double)_monitor.Height);
                var size = new Size(Math.Max(1, (int)(_monitor.Width * scale)), Math.Max(1, (int)(_monitor.Height * scale)));
                return new Rectangle((Width - size.Width) / 2, (Height - size.Height) / 2, size.Width, size.Height);
            }
        }

        private Point InUnits(Point point)
        {
            Rectangle area = Surface;
            return new Point((int)Math.Round((point.X - area.Left) * ZoneLayout.Units / (double)area.Width),
                (int)Math.Round((point.Y - area.Top) * ZoneLayout.Units / (double)area.Height));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Rectangle area = Surface;
            var palette = Theme.Current;
            using (var background = new SolidBrush(palette.Card)) e.Graphics.FillRectangle(background, ClientRectangle);
            if (area.IsEmpty) return;
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = graphics.DpiX / 96f;
            Rectangle bounds = Rectangle.Inflate(area, -1, -1);
            if (bounds.Width < 2 || bounds.Height < 2) return;
            using (var frame = Theme.RoundRect(bounds, 8f * scale))
            using (var surface = new SolidBrush(palette.Input))
            using (var edge = new Pen(palette.CardBorder))
            {
                graphics.FillPath(surface, frame);
                graphics.DrawPath(edge, frame);
            }
            if (_layout == null)
            {
                TextRenderer.DrawText(e.Graphics, Ui.Get(TextId.LayoutNone), Font, area, palette.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            using (var stroke = new Pen(Theme.Blend(palette.SubText, Theme.Accent, 0.32f)))
            using (var highlight = new Pen(Theme.Blend(Theme.Accent, palette.Text, 0.25f), Math.Max(2f, 2f * scale)))
            using (var fill = new SolidBrush(Theme.ZonePreviewFill(palette, Theme.Accent)))
            {
                for (int i = 0; i < _layout.Zones.Count; i++)
                {
                    Rectangle unit = _layout.Zones[i].Bounds;
                    Rectangle draw = Rectangle.FromLTRB(PreviewPosition(area, unit.Left, true), PreviewPosition(area, unit.Top, false),
                        PreviewPosition(area, unit.Right, true), PreviewPosition(area, unit.Bottom, false));
                    int inset = Math.Max(2, (int)Math.Round(scale * 2f));
                    draw.Inflate(-inset, -inset);
                    if (draw.Width < 2 || draw.Height < 2) continue;
                    using (var tile = Theme.RoundRect(draw, 5f * scale))
                    {
                        graphics.FillPath(fill, tile);
                        graphics.DrawPath(i == Selected ? highlight : stroke, tile);
                    }
                    DrawZoneLabel(graphics, draw, unit, i + 1, palette.Text);
                }
            }
            DrawDividerGuides(graphics, area, palette);
        }

        private static int PreviewPosition(Rectangle area, int units, bool vertical)
        {
            int origin = vertical ? area.Left : area.Top;
            int length = vertical ? area.Width : area.Height;
            return origin + (int)Math.Round(length * ZoneLayout.Fraction(units));
        }

        private void DrawZoneLabel(Graphics graphics, Rectangle draw, Rectangle unit, int index, Color color)
        {
            string number = index.ToString();
            string size = Ui.Percent(ZoneLayout.Fraction(unit.Right) - ZoneLayout.Fraction(unit.Left)) + " × " +
                Ui.Percent(ZoneLayout.Fraction(unit.Bottom) - ZoneLayout.Fraction(unit.Top));
            const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            int line = Font.Height;
            if (draw.Height < line * 3 || TextRenderer.MeasureText(graphics, size, Font).Width > draw.Width)
            {
                TextRenderer.DrawText(graphics, number, Font, draw, color, flags);
                return;
            }
            int top = draw.Top + (draw.Height - 2 * line) / 2;
            TextRenderer.DrawText(graphics, number, Font, new Rectangle(draw.Left, top, draw.Width, line), color, flags);
            TextRenderer.DrawText(graphics, size, Font, new Rectangle(draw.Left, top + line, draw.Width, line), color, flags);
        }

        private void DrawDividerGuides(Graphics graphics, Rectangle area, Palette palette)
        {
            if (_divider == null) return;
            bool vertical = _divider.Vertical;
            int line = _divider.Line;
            int lower, upper;
            _divider.GetRange(out lower, out upper);
            int nextLabel = vertical ? area.Left : area.Top;
            using (var guide = new Pen(Theme.WithAlpha(palette.Text, 110)) { DashStyle = DashStyle.Dash })
            using (var active = new Pen(Theme.Accent, 2f))
            {
                foreach (var mark in _snapMarks)
                {
                    int stop = mark.Key;
                    if (stop == line || stop < lower || stop > upper) continue;
                    DrawGuideLine(graphics, area, PreviewPosition(area, stop, vertical), vertical, guide);
                    Rectangle labelBounds = GuideLabelBounds(graphics, area, stop, vertical, mark.Value, false);
                    if (labelBounds.IsEmpty || (vertical ? labelBounds.Left : labelBounds.Top) < nextLabel) continue;
                    DrawGuideLabel(graphics, labelBounds, mark.Value, palette.Input, palette.Text);
                    nextLabel = (vertical ? labelBounds.Right : labelBounds.Bottom) + 4;
                }
                DrawGuideLine(graphics, area, PreviewPosition(area, line, vertical), vertical, active);
            }
            string percent = Ui.Percent(ZoneLayout.Fraction(line));
            string fraction;
            if (!_snapMarks.TryGetValue(line, out fraction)) fraction = ZoneLayout.DividerMark(line);
            string label = fraction.Length == 0 ? percent : fraction + " · " + percent;
            Rectangle activeBounds = GuideLabelBounds(graphics, area, line, vertical, label, true);
            if (!activeBounds.IsEmpty)
                DrawGuideLabel(graphics, activeBounds, label, Theme.Accent, Theme.ContrastText(Theme.Accent));
        }

        private static void DrawGuideLine(Graphics graphics, Rectangle area, int position, bool vertical, Pen pen)
        {
            if (vertical) graphics.DrawLine(pen, position, area.Top + 2, position, area.Bottom - 2);
            else graphics.DrawLine(pen, area.Left + 2, position, area.Right - 2, position);
        }

        private Rectangle GuideLabelBounds(Graphics graphics, Rectangle area, int units, bool vertical, string text, bool atStart)
        {
            Size size = TextRenderer.MeasureText(graphics, text, Font) + new Size(8, 4);
            if (size.Width + 10 > area.Width || size.Height + 10 > area.Height) return Rectangle.Empty;
            int position = PreviewPosition(area, units, vertical);
            int x = vertical ? position - size.Width / 2 : (atStart ? area.Left + 5 : area.Right - size.Width - 5);
            int y = vertical ? (atStart ? area.Top + 5 : area.Bottom - size.Height - 5) : position - size.Height / 2;
            x = Math.Max(area.Left + 5, Math.Min(area.Right - size.Width - 5, x));
            y = Math.Max(area.Top + 5, Math.Min(area.Bottom - size.Height - 5, y));
            return new Rectangle(new Point(x, y), size);
        }

        private void DrawGuideLabel(Graphics graphics, Rectangle label, string text, Color fill, Color color)
        {
            using (var path = Theme.RoundRect(label, 4f))
            using (var brush = new SolidBrush(fill))
                graphics.FillPath(brush, path);
            TextRenderer.DrawText(graphics, text, Font, label, color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private LayoutDivider DividerAt(Point point)
        {
            Rectangle area = Surface;
            if (!area.Contains(point) || _layout == null || MergeMode) return null;
            return _layout.FindDivider(InUnits(point), 7 * ZoneLayout.Units / area.Width, 7 * ZoneLayout.Units / area.Height);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || _layout == null || !Surface.Contains(e.Location)) return;
            Point point = InUnits(e.Location);
            _divider = DividerAt(e.Location);
            if (_divider != null)
            {
                _divider.SnapStops = _snapMarks.Keys;
                _pointerOffset = (_divider.Vertical ? point.X : point.Y) - _divider.Line;
                Capture = true;
                Invalidate();
                return;
            }
            int next = _layout.Zones.FindIndex(zone => zone.Bounds.Contains(point));
            if (MergeMode && next >= 0 && next != Selected)
            {
                Guid selectedId = _layout.Zones[Selected].Id;
                if (MergeZones != null && MergeZones(Selected, next))
                    Selected = _layout.Zones.FindIndex(zone => zone.Id == selectedId);
                MergeMode = false;
            }
            else
            {
                Selected = next;
                if (Selected < 0) MergeMode = false;
            }
            Invalidate();
            if (SelectionChanged != null) SelectionChanged();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_divider != null)
            {
                Point point = InUnits(e.Location);
                Rectangle area = Surface;
                int length = _divider.Vertical ? area.Width : area.Height;
                int tolerance = (ModifierKeys & Keys.Shift) == Keys.Shift ? 0 : Math.Max(1, 10 * ZoneLayout.Units / length);
                _divider.Move((_divider.Vertical ? point.X : point.Y) - _pointerOffset, tolerance);
                Invalidate();
                if (SelectionChanged != null) SelectionChanged();
            }
            LayoutDivider at = _divider ?? DividerAt(e.Location);
            Cursor = at == null ? Cursors.Default : at.Vertical ? Cursors.SizeWE : Cursors.SizeNS;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left) Capture = false;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                _divider = null;
                Invalidate();
            }
        }
    }
}
