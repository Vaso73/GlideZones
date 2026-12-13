// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WindowGrid
{
    /// <summary>
    /// Einstellungsfenster mit Navigation links (globale Vorgabe, Vorlage Wake on LAN): Raster, Bedienung,
    /// Schnellzonen, Darstellung und Allgemein sind Seiten in einem Fenster. Änderungen werden über alle Seiten
    /// gesammelt und erst mit "Speichern" übernommen. Passt sich dem hellen/dunklen Windows-Design an.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private readonly Settings _original;
        private readonly Settings _edit;
        private readonly float _sc;
        public event EventHandler Saved;

        /// <summary>"Beenden" in der Navigation: WindowGrid ganz beenden (das X schließt nur das Fenster).</summary>
        public event EventHandler ExitRequested;


        // Maße in logischen Einheiten (× Skalierung)
        private const int NavFull = 230, NavCompact = 68;      // Navigation aus- bzw. eingeklappt
        private const int ContentW = 768;                      // 28 Rand + 712 Inhalt + 28 Rand
        private const int HeaderH = 84, PageH = 532, FooterH = 64;

        private Stepper _cols, _rows, _gap;
        private GridPreview _preview;
        private ToggleSwitch _resizeOn, _moveOn, _centerOn, _zoneKeys, _askElevated;
        private bool _discard; // "Abbrechen"/Esc: ohne Rückfrage schließen
        private HotkeyBox _resizeKey, _moveKey, _centerKey;
        private Label _keyHint;
        private Slider _dim;
        private Label _dimValue;
        private ToggleSwitch _sysAccent, _showSize, _showMargins, _animate, _autostart;
        private ModernButton _language;
        private ContextMenuStrip _languageMenu;
        private ColorSwatch _swatch;
        private ModernButton _btnSave, _btnCancel;
        private Label _error; // Zeile links neben den Knöpfen: rote Fehler bzw. kurz grün "Gespeichert"
        private Timer _statusTimer;
        private PictureBox _logo;

        // Navigation und Seiten
        private Panel _content, _nav;
        private Panel[] _pages;
        private NavButton[] _navItems;
        private NavButton _navMenu, _navPin, _navMore, _navQuit;
        private bool _navOpen;       // ausgeklappt, obwohl nicht angepinnt (liegt dann über dem Inhalt)
        private int _page;
        private Timer _navTimer;
        private Timer _navHover;     // nicht angepinnt: nach 400 ms Verweilen ausklappen
        private ContextMenuStrip _moreMenu;
        private ModernToolTip _tips;
        internal const int WindowLayoutsPage = 2;
        private ZonesEditor _zones;
        private QuickZone[] _shortcutBaseline;
        private bool _replaceShortcuts;
        private Panel _layoutLibrary, _shortcutPage, _layoutList, _layoutAssignments;
        private ModernButton _layoutsTab, _shortcutsTab, _newLayoutButton;
        private Label _layoutHotkeyHint;
        private MonitorsEditor _monitors;
        private ExcludeEditor _excluded;

        public SettingsForm(Settings settings, Icon icon)
        {
            _original = settings;
            _edit = settings.Clone();
            _shortcutBaseline = settings.Zones.Select(zone => zone.Clone()).ToArray();

            using (Graphics g = CreateGraphics()) _sc = g.DpiX / 96f;

            AutoScaleMode = AutoScaleMode.None;
            Text = Ui.Get(TextId.SettingsTitle);
            Icon = icon;
            // Normaler Fensterrahmen wie in Monitor Dimmer / Fensterpositionen (Icon sitzt dann
            // mit gleichem Abstand in der Titelleiste); Größe wird in OnLoad festgesetzt.
            FormBorderStyle = FormBorderStyle.Sizable;
            SizeGripStyle = SizeGripStyle.Hide;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = Theme.UiFont(13.5f * _sc, FontStyle.Regular);
            KeyPreview = true;
            DoubleBuffered = true;
            _navOpen = _original.NavPinned;

            BuildUi(icon);
            LoadValues();
            ApplyTheme();

            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        }

        private int S(float v) { return (int)Math.Round(v * _sc); }

        // ------------------------------------------------------------------ Aufbau

        private void BuildUi(Icon icon)
        {
            _tips = new ModernToolTip();

            // ---------- Kopfbereich (volle Breite) ----------
            _logo = new PictureBox();
            _logo.SizeMode = PictureBoxSizeMode.Zoom;
            _logo.Bounds = new Rectangle(S(24), S(20), S(44), S(44));
            try { _logo.Image = Theme.IconToBitmap(icon, S(48)); } catch { }
            Controls.Add(_logo);

            // Name ohne Innenabstand gezeichnet (wie gemessen) – so stimmt der Abstand zur Versions-Plakette genau.
            // Links um den früheren Innenabstand eingerückt, damit der Name an derselben Stelle steht wie bisher.
            Label title = new NoPaddingLabel();
            title.Text = AppInfo.Name;
            title.AutoSize = true;
            title.Font = Theme.UiFont(22f * _sc, FontStyle.Bold);
            title.UseMnemonic = false;
            TextFormatFlags np = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            Size ts = TextRenderer.MeasureText(title.Text, title.Font, Size.Empty, np);
            int indent = (TextRenderer.MeasureText(title.Text, title.Font, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width - ts.Width) / 2;
            title.Location = new Point(S(80) + indent, S(18));
            Controls.Add(title);

            Label subtitle = MakeLabel(Ui.Get(TextId.AppDescription), 13.5f, false, true);
            subtitle.Location = new Point(S(82), S(48));
            Controls.Add(subtitle);

            // Versionsnummer als Pille – Klick öffnet "Info über WindowGrid"
            VersionPill version = new VersionPill();
            version.Text = "Version " + AppInfo.ShownVersion;
            int vw;
            using (Font vf = Theme.UiFont(10.5f * _sc, FontStyle.Regular))
                vw = TextRenderer.MeasureText(version.Text, vf, Size.Empty, np).Width + S(16); // Innenabstand je 8
            // direkt rechts neben dem Programmnamen (globale Vorgabe, Referenz Wake on LAN HeaderPanel), senkrecht mittig.
            // Abstand ab dem letzten sichtbaren Pixel des Namens: 12 × Skalierung + 1 für den Rand des letzten Buchstabens.
            // Nicht ab der gemessenen Textbreite: Die kann (z. B. bei "Segoe UI Variable" Halbfett) größer sein als die
            // gezeichnete Schrift, der Abstand wirkt dann zu groß.
            int inkRight = NoPaddingLabel.InkRight(title);
            int textEnd = inkRight > 0 ? inkRight : ts.Width;
            version.Bounds = new Rectangle(title.Left + textEnd + S(13), title.Top + (ts.Height - S(21)) / 2, vw, S(21));
            version.Click += delegate { AboutDialog.ShowFor(this); };
            Controls.Add(version);

            // ---------- Inhaltsbereich rechts neben der Navigation ----------
            _content = new Panel();
            Controls.Add(_content);

            _pages = new Panel[5];
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i] = new Panel();
                _pages[i].Visible = i == 0;
                _content.Controls.Add(_pages[i]);
            }
            int cardX = S(28), cardW = S(712);

            // ================= Seite 1: Raster =================
            Card grid = MakeCard(_pages[0], Ui.Get(TextId.Grid), new Rectangle(cardX, 0, cardW, S(190)));
            _cols = MakeStepper(1, 100, null);
            _rows = MakeStepper(1, 100, null);
            _gap = MakeStepper(0, 64, "px");
            // Werte in der linken Hälfte, rechts daneben die Vorschau
            int half = cardW - S(348);
            AddRow(grid, Ui.Get(TextId.Columns), _cols, S(54), half);
            AddRow(grid, Ui.Get(TextId.Rows), _rows, S(96), half);
            AddRow(grid, Ui.Get(TextId.Gap), _gap, S(138), half);
            _preview = new GridPreview();
            _preview.UiScale = _sc;
            _preview.Bounds = new Rectangle(S(366), S(18), S(328), S(154));
            grid.Controls.Add(_preview);

            Card monitors = MakeCard(_pages[0], Ui.Get(TextId.MonitorGrid), new Rectangle(cardX, S(206), cardW, S(MonitorsEditor.CardHeight)));
            Label monitorsSub = MakeLabel(Ui.Get(TextId.MonitorGridHint), 12.5f, false, true);
            monitorsSub.Location = new Point(S(18), S(46));
            monitors.Controls.Add(monitorsSub);
            _monitors = new MonitorsEditor(monitors, _sc);
            // ================= Seite 2: Bedienung =================
            Card input = MakeCard(_pages[1], Ui.Get(TextId.Controls), new Rectangle(cardX, 0, cardW, S(322)));
            Label hint = MakeLabel(Ui.Get(TextId.DragHint), 12.5f, false, true);
            hint.Location = new Point(S(18), S(44));
            input.Controls.Add(hint);
            _resizeOn = MakeToggle();
            _moveOn = MakeToggle();
            _resizeKey = MakeHotkey();
            _moveKey = MakeHotkey();
            AddRow(input, Ui.Get(TextId.Resize), _resizeOn, S(80));
            PlaceHotkey(input, _resizeKey, _resizeOn);
            AddRow(input, Ui.Get(TextId.Move), _moveOn, S(126));
            PlaceHotkey(input, _moveKey, _moveOn);
            _centerOn = MakeToggle();
            _centerKey = MakeHotkey();
            AddRow(input, Ui.Get(TextId.Center), _centerOn, S(172));
            PlaceHotkey(input, _centerKey, _centerOn);
            _keyHint = MakeLabel(KeyHintText, 12.5f, false, true);
            _keyHint.Location = new Point(S(18), S(212));
            input.Controls.Add(_keyHint);
            _askElevated = MakeToggle();
            _askElevated.AccessibleName = Ui.Get(TextId.AskElevated);
            AddRow(input, Ui.Get(TextId.AskElevated), _askElevated, S(250));
            Label askElevatedHint = MakeLabel(Ui.Get(TextId.AskElevatedHint), 12.5f, false, true);
            askElevatedHint.Location = new Point(S(18), S(284));
            input.Controls.Add(askElevatedHint);

            BuildLayoutPage(_pages[WindowLayoutsPage], cardX, cardW);

            // ================= Seite 4: Darstellung =================
            Card look = MakeCard(_pages[3], Ui.Get(TextId.Appearance), new Rectangle(cardX, 0, cardW, S(290)));
            _dim = new Slider();
            _dim.Minimum = 0;
            _dim.Maximum = 80;
            _dim.Size = new Size(S(150), S(24));
            _dimValue = MakeLabel("35 %", 13f, false, true);
            _dimValue.AutoSize = false;
            _dimValue.TextAlign = ContentAlignment.MiddleRight;
            _dimValue.Size = new Size(S(44), S(24));
            AddRow(look, Ui.Get(TextId.Dimming), _dim, S(54), S(52));
            _dimValue.Location = new Point(cardW - S(18) - _dimValue.Width, S(54));
            look.Controls.Add(_dimValue);

            _sysAccent = MakeToggle();
            AddRow(look, Ui.Get(TextId.AccentColor), _sysAccent, S(94));
            _swatch = new ColorSwatch();
            _swatch.Size = new Size(S(112), S(28));
            AddRow(look, Ui.Get(TextId.CustomColor), _swatch, S(132));
            _showSize = MakeToggle();
            AddRow(look, Ui.Get(TextId.ShowSize), _showSize, S(172));
            _showMargins = MakeToggle();
            AddRow(look, Ui.Get(TextId.ShowMargins), _showMargins, S(208));
            _animate = MakeToggle();
            AddRow(look, Ui.Get(TextId.Animate), _animate, S(244));

            // ================= Seite 5: Allgemein =================
            // kein Autostart mit Administratorrechten mehr (globale Vorgabe)
            Card general = MakeCard(_pages[4], Ui.Get(TextId.General), new Rectangle(cardX, 0, cardW, S(180)));
            _autostart = MakeToggle();
            _autostart.Enabled = !AppInfo.IsPreview;
            AddRow(general, Ui.Get(TextId.StartWithWindows), _autostart, S(54));
            ModernButton snapButton = new ModernButton();
            snapButton.Text = Ui.Get(TextId.Open);
            snapButton.Size = new Size(S(100), S(30));
            Label snapLabel = AddRow(general, Ui.Get(TextId.SnapLayouts), snapButton, S(92));
            snapButton.Click += delegate { SnapBar.OpenWindowsSettings(); };
            _tips.SetToolTip(snapLabel,
                Ui.Get(TextId.SnapSettingsHint));
            _tips.SetToolTip(snapButton, Ui.Get(TextId.SnapSettings));

            _language = new ModernButton
            {
                HasDropDown = true,
                AccessibleRole = AccessibleRole.ButtonDropDown,
                Size = new Size(S(172), S(30))
            };
            _language.Click += delegate { ShowLanguageMenu(); };
            AddRow(general, Ui.Get(TextId.Language), _language, S(134));

            Card exclude = MakeCard(_pages[4], Ui.Get(TextId.Exceptions), new Rectangle(cardX, S(196), cardW, S(280)));
            _excluded = new ExcludeEditor(exclude, _sc);
            exclude.Height = S(_excluded.CardHeight);

            // ---------- Schaltflächen unter den Seiten (gelten für alle Seiten zusammen) ----------
            // "Abbrechen" links, "Speichern" (primär) ganz rechts, 10 Abstand; links davon die Statuszeile
            _btnCancel = MakeButton(Ui.Get(TextId.Cancel), false, new Rectangle(0, 0, S(120), S(34)));
            _btnSave = MakeButton(Ui.Get(TextId.Save), true, new Rectangle(0, 0, S(120), S(34)));
            _content.Controls.Add(_btnCancel);
            _content.Controls.Add(_btnSave);
            _error = MakeLabel("", 12.5f, false, false);
            _error.AutoSize = false;
            _error.AutoEllipsis = true;
            _error.TextAlign = ContentAlignment.MiddleLeft;
            _error.Tag = "error";
            _content.Controls.Add(_error);
            _btnCancel.Click += delegate { _discard = true; Close(); };
            _btnSave.Click += delegate { Save(); };

            // ---------- Navigation links ----------
            _nav = new Panel();
            _nav.Paint += delegate (object s, PaintEventArgs e)
            {
                // ausgeklappt über dem Inhalt: feine Trennlinie rechts
                if (_navOpen && !_original.NavPinned)
                    using (Pen pen = new Pen(Theme.Current.CardBorder)) e.Graphics.DrawLine(pen, _nav.Width - 1, 0, _nav.Width - 1, _nav.Height);
            };
            _navMenu = AddNav("", '', delegate
            {
                if (_original.NavPinned) SetNavPinned(false);
                else { _navOpen = !_navOpen; LayoutAll(); }
            });
            _tips.SetToolTip(_navMenu, Ui.Get(TextId.ToggleNavigation));
            _navPin = AddNav("", '', delegate { SetNavPinned(!_original.NavPinned); });
            _navPin.IconOnly = true;
            string[] names = { Ui.Get(TextId.Grid), Ui.Get(TextId.Controls), Ui.Get(TextId.WindowLayouts), Ui.Get(TextId.Appearance), Ui.Get(TextId.General) };
            char[] glyphs = { '', MenuHelper.Keyboard, '', '', '' };
            _navItems = new NavButton[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                _navItems[i] = AddNav(names[i], glyphs[i], delegate { SelectPage(index); CloseNav(); });
            }
            _navItems[0].Selected = true;
            // unten: Extras (Zahnrad, öffnet ein Menü rechts über dem Knopf), darunter Beenden
            _navMore = AddNav(Ui.Get(TextId.Extras), MenuHelper.Settings, ShowMoreMenu);
            _navQuit = AddNav(Ui.Get(TextId.Exit), MenuHelper.Power, QuitProgram);
            _tips.SetToolTip(_navQuit, Ui.Get(TextId.ExitHint));
            Controls.Add(_nav); // liegt ausgeklappt über dem Inhalt

            // ---------- Fußzeile (einheitlich in allen Projekten) ----------
            SignatureFooter footer = new SignatureFooter(_sc);
            footer.Dock = DockStyle.Bottom;   // volle Breite, unterhalb des Fensterinhalts
            footer.Height = S(FooterH);
            Controls.Add(footer);

            // ausgeklappt, nicht angepinnt: wieder einklappen, sobald die Maus die Navigation verlässt
            _navTimer = new Timer();
            _navTimer.Interval = 250;
            _navTimer.Tick += delegate
            {
                if (!_navOpen || _original.NavPinned || !Visible) return;
                if (_moreMenu != null && _moreMenu.Visible) return;
                if (!_nav.RectangleToScreen(_nav.ClientRectangle).Contains(Cursor.Position)) { _navOpen = false; LayoutAll(); }
            };
            _navTimer.Start();

            // nicht angepinnt: Verweilt die Maus ca. 400 ms auf der eingeklappten Navigation, klappt sie aus (wie ☰, über
            // dem Inhalt); kurzes Überfahren löst nichts aus. Einklappen übernimmt _navTimer. Referenz: Dock Pilot, Wake on LAN.
            _navHover = new Timer();
            _navHover.Interval = 400;
            _navHover.Tick += delegate
            {
                _navHover.Stop();
                if (_original.NavPinned || _navOpen || !Visible || !OverNav()) return;
                _navOpen = true;
                LayoutAll();
            };
            HookNavHover(_nav);

            LayoutAll();

            // Live-Vorschau
            EventHandler preview = delegate { UpdatePreview(); };
            _cols.ValueChanged += preview;
            _rows.ValueChanged += preview;
            _gap.ValueChanged += preview;
            _dim.ValueChanged += delegate { _dimValue.Text = _dim.Value + " %"; };
            _sysAccent.CheckedChanged += delegate { _swatch.Enabled = !_sysAccent.Checked; UpdatePreview(); };
            _swatch.ColorChanged += preview;
            _resizeOn.CheckedChanged += delegate { _resizeKey.Enabled = _resizeOn.Checked; };
            _moveOn.CheckedChanged += delegate { _moveKey.Enabled = _moveOn.Checked; };
            _resizeKey.KeyChanged += delegate { CheckKeyConflict(); };
            _moveKey.KeyChanged += delegate { CheckKeyConflict(); };
            _centerOn.CheckedChanged += delegate { _centerKey.Enabled = _centerOn.Checked; };
            _centerKey.KeyChanged += delegate { CheckKeyConflict(); };
        }

        // ------------------------------------------------------------------ Navigation und Seiten

        private NavButton AddNav(string text, char glyph, MethodInvoker click)
        {
            NavButton b = new NavButton(text, glyph, _sc);
            b.Click += delegate { click(); };
            _nav.Controls.Add(b);
            return b;
        }

        private bool OverNav() { return _nav.RectangleToScreen(_nav.ClientRectangle).Contains(Cursor.Position); }

        private void HookNavHover(Control c)
        {
            c.MouseEnter += delegate { if (!_original.NavPinned && !_navOpen && !_navHover.Enabled) _navHover.Start(); };
            c.MouseLeave += delegate { if (!OverNav()) _navHover.Stop(); }; // Wechsel zwischen den Einträgen zählt nicht als Verlassen
            foreach (Control child in c.Controls) HookNavHover(child);
        }

        internal int CurrentPage { get { return _page; } }

        /// <summary>Seite anzeigen: 0 Raster, 1 Bedienung, 2 Fensterlayouts, 3 Darstellung, 4 Allgemein.</summary>
        public void SelectPage(int index)
        {
            if (index < 0 || index >= _pages.Length) return;
            _page = index;
            for (int i = 0; i < _pages.Length; i++)
            {
                _pages[i].Visible = i == index;
                _navItems[i].Selected = i == index;
            }
            if (index == WindowLayoutsPage)
            {
                if (_shortcutPage.Visible) ReadShortcuts();
                else RefreshLayoutSummary();
            }
        }

        internal void ShowShortcutPage()
        {
            SelectPage(WindowLayoutsPage);
            SelectLayoutSection(true);
        }

        /// <summary>Ausgeklappte (nicht angepinnte) Navigation nach einer Auswahl wieder einklappen.</summary>
        private void CloseNav()
        {
            if (!_original.NavPinned && _navOpen) { _navOpen = false; LayoutAll(); }
        }

        private void SetNavPinned(bool pinned)
        {
            _original.NavPinned = pinned;
            _edit.NavPinned = pinned;
            if (!Demo.Active) { try { _original.Save(); } catch { } } // gilt sofort, unabhängig von "Speichern"
            _navOpen = pinned;
            LayoutAll();
        }

        /// <summary>Alles anordnen: Navigation (angepinnt schiebt sie den Inhalt), Hinweisleiste, Seiten, Knöpfe, Fenstergröße.</summary>
        private void LayoutAll()
        {
            if (_nav == null || _content == null) return;
            bool pinned = _original.NavPinned;
            bool open = pinned || _navOpen;
            int navW = S(pinned ? NavFull : NavCompact);
            int pagesTop = S(4);
            int by = pagesTop + S(PageH) + S(18);
            int contentH = by + S(34) + S(18);

            _content.Bounds = new Rectangle(navW, S(HeaderH), S(ContentW), contentH);
            foreach (Panel page in _pages) page.Bounds = new Rectangle(0, pagesTop, S(ContentW), S(PageH));
            int right = S(ContentW) - S(28);
            _btnSave.Bounds = new Rectangle(right - S(120), by, S(120), S(34));
            _btnCancel.Bounds = new Rectangle(right - S(120) - S(10) - S(120), by, S(120), S(34));
            _error.Bounds = new Rectangle(S(28), by, _btnCancel.Left - S(12) - S(28), S(34));

            SetClient(new Size(navW + S(ContentW), S(HeaderH) + contentH + S(FooterH)));

            _nav.Bounds = new Rectangle(0, S(HeaderH), S(open ? NavFull : NavCompact), contentH);
            _nav.BringToFront();
            _navPin.Visible = open;
            _navPin.Glyph = pinned ? '' : '';
            _tips.SetToolTip(_navPin, pinned ? Ui.Get(TextId.UnpinNavigation) : Ui.Get(TextId.PinNavigation));
            LayoutNav();
            _nav.Invalidate(true);
        }

        private void LayoutNav()
        {
            int x = S(10), w = _nav.Width - S(20), h = S(40);
            int y = S(4);
            _navMenu.SetBounds(x, y, S(48), h);
            _navPin.SetBounds(_nav.Width - S(10) - S(36), y + (h - S(36)) / 2, S(36), S(36));
            y += h + S(10);
            foreach (NavButton b in _navItems)
            {
                b.SetBounds(x, y, w, h);
                y += h + S(4);
            }
            int bottom = _nav.Height - S(14);
            _navQuit.SetBounds(x, bottom - h, w, h);
            bottom -= h + S(4);
            _navMore.SetBounds(x, bottom - h, w, h);
        }

        /// <summary>Fenstergröße ändern, obwohl sie sonst fest ist; das Fenster bleibt auf dem Bildschirm.</summary>
        private void SetClient(Size size)
        {
            if (ClientSize == size) return;
            bool fixedSize = MinimumSize != Size.Empty;
            MinimumSize = Size.Empty;
            MaximumSize = Size.Empty;
            ClientSize = size;
            if (fixedSize) { MinimumSize = Size; MaximumSize = Size; }
            if (IsHandleCreated)
            {
                Rectangle work = Screen.FromControl(this).WorkingArea;
                if (Bottom > work.Bottom) Top = Math.Max(work.Top, work.Bottom - Height);
                if (Right > work.Right) Left = Math.Max(work.Left, work.Right - Width);
            }
        }

        /// <summary>"Extras": Menü rechts über dem Knopf (Info, Anleitung, Protokoll, Export/Import, Standardwerte).</summary>
        private static string LanguageLabel(UiLanguage language)
        {
            return language == UiLanguage.Auto
                ? Ui.Get(TextId.WindowsLanguage, Ui.ResolveLanguage(language))
                : language.ToString();
        }

        private void UpdateLanguageButton()
        {
            _language.Text = LanguageLabel(_edit.Language);
            _language.AccessibleName = Ui.Get(TextId.Language) + ": " + _language.Text;
        }

        private void ShowLanguageMenu()
        {
            if (_languageMenu != null) _languageMenu.Dispose();
            MenuTheme theme = MenuTheme.Current(Theme.IsDark);
            float radius = 8f * _sc;
            ContextMenuStrip menu = MenuHelper.CreateSettingsMenu(theme, _sc, radius);
            menu.MinimumSize = new Size(_language.Width, 0);
            menu.Opened += delegate { MenuHelper.RoundCorners(menu, radius); };
            _languageMenu = menu;

            GlyphMenuItem current = null;
            foreach (UiLanguage option in new[] { UiLanguage.Auto, UiLanguage.EN, UiLanguage.DE, UiLanguage.SK })
            {
                UiLanguage selection = option;
                GlyphMenuItem item = MenuHelper.CreateSettingsItem(menu, theme, _sc, LanguageLabel(selection), '\0', delegate
                {
                    _edit.Language = selection;
                    UpdateLanguageButton();
                });
                item.Checked = selection == _edit.Language;
                if (item.Checked) current = item;
                menu.Items.Add(item);
            }
            _language.Focus();
            MenuHelper.ShowOnScreen(menu, _language, new Point(_language.Width, _language.Height + S(4)), ToolStripDropDownDirection.BelowLeft);
            if (current != null) current.Select();
        }

        private void ShowMoreMenu()
        {
            if (_moreMenu != null) { _moreMenu.Dispose(); _moreMenu = null; }
            MenuTheme theme = MenuTheme.Current();
            ContextMenuStrip m = MenuHelper.CreateSettingsMenu(theme, _sc);
            m.Items.Add(MenuHelper.CreateSettingsItem(m, theme, _sc, Ui.Get(TextId.About), MenuHelper.Info, delegate { AboutDialog.ShowFor(this); }));
            m.Items.Add(MenuHelper.CreateSettingsItem(m, theme, _sc, Ui.Get(TextId.OpenManual), MenuHelper.Document, delegate
            {
                if (AppInfo.IsPortable) PortableManual.ShowFor(this);
                else OpenFile(Path.Combine(AppInfo.ExeDirectory, "Anleitung.txt"), Ui.Get(TextId.MissingManual));
            }));
            m.Items.Add(MenuHelper.CreateSettingsItem(m, theme, _sc, Ui.Get(TextId.OpenErrorLog), MenuHelper.Log, delegate { OpenFile(Log.FilePath, Ui.Get(TextId.MissingErrorLog)); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(MenuHelper.CreateSettingsItem(m, theme, _sc, Ui.Get(TextId.ExportSettingsMenu), '', ExportSettings));
            m.Items.Add(MenuHelper.CreateSettingsItem(m, theme, _sc, Ui.Get(TextId.ImportSettingsMenu), MenuHelper.Download, ImportSettings));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(MenuHelper.CreateSettingsItem(m, theme, _sc, Ui.Get(TextId.Defaults), MenuHelper.Refresh, ResetDefaults));
            m.Items.Add(new MenuSpacer((int)(6 * _sc)));

            _moreMenu = m;
            _navMore.Selected = true; // ausgewählt, solange das Menü offen ist
            m.Closed += delegate
            {
                if (!_navMore.IsDisposed) _navMore.Selected = false;
                CloseNav();
            };
            MenuHelper.ShowOnScreen(m, _navMore, new Point(_navMore.Width + S(4), _navMore.Height), ToolStripDropDownDirection.AboveRight);
        }

        private void OpenFile(string path, string missing)
        {
            try
            {
                if (!File.Exists(path)) { SetStatus(missing, false); return; }
                System.Diagnostics.Process.Start(path);
            }
            catch (Exception ex) { SetStatus(ex.Message, false); }
        }

        /// <summary>Alle Seiten auf die Standardwerte setzen; gilt erst nach "Speichern".</summary>
        private void ResetDefaults()
        {
            Settings d = new Settings { Language = _edit.Language };
            _edit.CopyFrom(d);
            StageAllShortcuts();
            SyncRuntimeFields();
            LoadValues(false);
            SetStatus(Ui.Get(TextId.DefaultsLoaded), true);
        }

        /// <summary>"Beenden": WindowGrid ganz beenden, bei ungespeicherten Änderungen vorher nachfragen.</summary>
        private void QuitProgram()
        {
            if (Demo.Active) return;
            if (HasChanges())
            {
                DialogResult r = MessageBox.Show(this,
                    Ui.Get(TextId.ConfirmExit),
                    AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes) return;
            }
            _discard = true;
            if (ExitRequested != null) ExitRequested(this, EventArgs.Empty);
        }

        private Card MakeCard(Control parent, string title, Rectangle bounds)
        {
            Card c = new Card();
            c.Title = title;
            c.UiScale = _sc;
            c.Bounds = bounds;
            parent.Controls.Add(c);
            return c;
        }

        private Label MakeLabel(string text, float size, bool bold, bool sub)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Font = Theme.UiFont(size * _sc, bold ? FontStyle.Bold : FontStyle.Regular);
            l.Tag = sub ? "sub" : null;
            l.UseMnemonic = false;
            return l;
        }

        private Stepper MakeStepper(int min, int max, string suffix)
        {
            Stepper s = new Stepper();
            s.Minimum = min;
            s.Maximum = max;
            s.Suffix = suffix;
            s.Size = new Size(S(132), S(32));
            return s;
        }

        private ToggleSwitch MakeToggle()
        {
            ToggleSwitch t = new ToggleSwitch();
            t.Size = new Size(S(44), S(22));
            return t;
        }

        private HotkeyBox MakeHotkey()
        {
            HotkeyBox h = new HotkeyBox();
            h.Size = new Size(S(112), S(30));
            return h;
        }

        /// <summary>Tastenfeld links neben den Schalter derselben Zeile setzen.</summary>
        private void PlaceHotkey(Card card, HotkeyBox box, Control toggle)
        {
            box.Location = new Point(toggle.Left - S(16) - box.Width, toggle.Top + (toggle.Height - box.Height) / 2);
            card.Controls.Add(box);
        }

        private static string KeyHintText { get { return Ui.Get(TextId.GridKeyboardHint); } }

        private void ExportSettings()
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = Ui.Get(TextId.ExportSettings);
                d.Filter = Ui.Get(TextId.SettingsFileFilter);
                d.FileName = AppInfo.Name + ".ini";
                d.OverwritePrompt = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    // was im Fenster steht (auch noch nicht Gespeichertes)
                    ReadValues();
                    SyncRuntimeFields();
                    _edit.SaveTo(d.FileName);
                    SetStatus(Ui.Get(TextId.Exported), true);
                }
                catch (Exception ex)
                {
                    Log.Write("Export", ex);
                    SetStatus(Ui.Get(TextId.ExportFailed) + ex.Message, false);
                }
            }
        }

        private void ImportSettings()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = Ui.Get(TextId.ImportSettings);
                d.Filter = Ui.Get(TextId.SettingsFileFilter);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Settings loaded = Settings.LoadFrom(d.FileName);
                if (loaded == null)
                {
                    SetStatus(Ui.Get(TextId.InvalidSettingsFile), false);
                    return;
                }
                _edit.CopyFrom(loaded);
                StageAllShortcuts();
                SyncRuntimeFields();
                LoadValues(false);
                SetStatus(Ui.Get(TextId.Imported), true);
            }
        }

        /// <summary>Werte, die nicht in diesem Fenster eingestellt werden, vom laufenden Programm übernehmen.</summary>
        private void SyncRuntimeFields()
        {
            _edit.LastSelection = _original.LastSelection;
            _edit.SnapBarOriginal = _original.SnapBarOriginal;
            _edit.KeepOldTask = _original.KeepOldTask; // Rückfrage zur alten Aufgabe beim Start
            _edit.Paused = _original.Paused;           // wird im Tray-Menü eingestellt
            _edit.FirstRun = _original.FirstRun;
            _edit.NavPinned = _original.NavPinned;     // Stecknadel der Navigation, gilt sofort
        }

        /// <summary>Steht im Fenster etwas anderes als gespeichert ist?</summary>
        internal bool HasChanges()
        {
            try
            {
                ReadValues();
                SyncRuntimeFields();
                if (_edit.ToIni() != _original.ToIni()) return true;
                return _autostart.Checked != Autostart.IsEnabled;
            }
            catch { return false; }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Schließen über das X mit ungespeicherten Änderungen: nachfragen ("Abbrechen" und Esc verwerfen ohne Rückfrage)
            if (e.CloseReason == CloseReason.UserClosing && !_discard && !Demo.Active && HasChanges())
            {
                DialogResult r = MessageBox.Show(this,
                    Ui.Get(TextId.DiscardChanges),
                    AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.Yes) e.Cancel = true;
            }
            base.OnFormClosing(e);
        }

        private void CheckKeyConflict()
        {
            bool same = _resizeKey.Key == _moveKey.Key || _resizeKey.Key == _centerKey.Key || _moveKey.Key == _centerKey.Key;
            _keyHint.Text = same
                ? Ui.Get(TextId.ChooseDifferentKeys)
                : KeyHintText;
            _keyHint.MaximumSize = new Size(S(676), 0);
        }

        private ModernButton MakeButton(string text, bool primary, Rectangle bounds)
        {
            ModernButton b = new ModernButton();
            b.Text = text;
            b.Primary = primary;
            b.Bounds = bounds;
            Controls.Add(b);
            return b;
        }

        /// <summary>Zeile mit Beschriftung links und Steuerelement rechtsbündig.</summary>
        private Label AddRow(Card card, string text, Control control, int y)
        {
            return AddRow(card, text, control, y, 0);
        }

        private Label AddRow(Card card, string text, Control control, int y, int rightReserve)
        {
            int rowH = Math.Max(control.Height, S(24));
            Label l = MakeLabel(text, 13.5f, false, false);
            card.Controls.Add(l);
            l.Location = new Point(S(18), y + (rowH - l.PreferredHeight) / 2);
            control.Location = new Point(card.Width - S(18) - rightReserve - control.Width, y + (rowH - control.Height) / 2);
            card.Controls.Add(control);
            l.Click += delegate
            {
                ToggleSwitch t = control as ToggleSwitch;
                if (t != null && t.Enabled) t.Checked = !t.Checked;
                else control.Focus();
            };
            return l;
        }

        // ------------------------------------------------------------------ Werte

        private void LoadValues()
        {
            LoadValues(true);
        }

        private void LoadValues(bool includeAutostart)
        {
            _cols.Value = _edit.Columns;
            _rows.Value = _edit.Rows;
            _gap.Value = _edit.Gap;
            _resizeOn.Checked = _edit.ResizeEnabled;
            _resizeKey.Key = _edit.ResizeKey;
            _resizeKey.Enabled = _edit.ResizeEnabled;
            _moveOn.Checked = _edit.MoveEnabled;
            _moveKey.Key = _edit.MoveKey;
            _moveKey.Enabled = _edit.MoveEnabled;
            _centerOn.Checked = _edit.CenterEnabled;
            _askElevated.Checked = _edit.AskElevated;
            _centerKey.Key = _edit.CenterKey;
            _centerKey.Enabled = _edit.CenterEnabled;
            _zoneKeys.Checked = _edit.ZoneHotkeys;
            CheckKeyConflict();
            _dim.Value = _edit.Dim;
            _dimValue.Text = _edit.Dim + " %";
            _sysAccent.Checked = _edit.UseSystemAccent;
            _swatch.Color = _edit.CustomColor;
            _swatch.Enabled = !_edit.UseSystemAccent;
            _showSize.Checked = _edit.ShowSize;
            _showMargins.Checked = _edit.ShowMargins;
            _animate.Checked = _edit.Animate;
            UpdateLanguageButton();
            if (includeAutostart) _autostart.Checked = Demo.Active || Autostart.IsEnabled;
            _zones.Load(_edit.Zones, _edit.Layout);
            RefreshLayoutSummary();
            _monitors.Load(_edit.Monitors, _edit.Columns, _edit.Rows);
            _excluded.Text = _edit.Excluded;
            UpdatePreview();
        }

        private void ReadValues()
        {
            _edit.Columns = _cols.Value;
            _edit.Rows = _rows.Value;
            _edit.Gap = _gap.Value;
            _edit.ResizeEnabled = _resizeOn.Checked;
            _edit.ResizeKey = _resizeKey.Key;
            _edit.MoveEnabled = _moveOn.Checked;
            _edit.MoveKey = _moveKey.Key;
            _edit.CenterEnabled = _centerOn.Checked;
            _edit.AskElevated = _askElevated.Checked;
            _edit.CenterKey = _centerKey.Key;
            _edit.ZoneHotkeys = _zoneKeys.Checked;
            _edit.Dim = _dim.Value;
            _edit.UseSystemAccent = _sysAccent.Checked;
            _edit.CustomColor = _swatch.Color;
            _edit.ShowSize = _showSize.Checked;
            _edit.ShowMargins = _showMargins.Checked;
            _edit.Animate = _animate.Checked;
            ReadShortcuts();
            _monitors.Read(_edit.Monitors);
            _edit.Excluded = _excluded.Text;
        }

        private Color CurrentAccent
        {
            get { return _sysAccent.Checked ? Theme.SystemAccent : _swatch.Color; }
        }

        private void UpdatePreview()
        {
            if (_preview == null) return;
            _preview.Columns = _cols.Value;
            _preview.Rows = _rows.Value;
            _preview.Gap = _gap.Value;
            Theme.Accent = CurrentAccent;
            _preview.Invalidate();
            InvalidateAll(this);
        }

        /// <summary>Schließen ohne Rückfrage (Programmende, Update).</summary>
        public void CloseWithoutAsking()
        {
            _discard = true;
            Close();
        }

        internal void OpenLayoutsEditor()
        {
            OpenLayoutsEditor(null);
        }

        private void OpenLayoutsEditor(Guid? layoutId, bool createNew = false)
        {
            ReadShortcuts();
            using (var editor = new LayoutsForm(_edit.Layout, _edit.Zones, Cursor.Position, Icon, layoutId, createNew))
            {
                if (editor.ShowDialog(this) != DialogResult.OK) return;
                ZoneLayout added = editor.Result.Layouts.FindLast(layout => _edit.Layout.Find(layout.Id) == null);
                _edit.Layout = editor.Result;
                _edit.Zones = editor.Shortcuts;
                _zones.Load(_edit.Zones, _edit.Layout);
                if (added != null) SelectLayoutSection(false, added.Id);
                else RefreshLayoutSummary();
            }
        }

        private void StageAllShortcuts()
        {
            _shortcutBaseline = _original.Zones.Select(zone => zone.Clone()).ToArray();
            _replaceShortcuts = true;
        }

        private void ReadShortcuts()
        {
            _zones.Read(_edit.Zones);
            bool updated = false;
            for (int i = 0; i < _edit.Zones.Length; i++)
            {
                QuickZone live = _original.Zones[i];
                if (!ShortcutEdits.UseLiveValue(_shortcutBaseline[i], _edit.Zones[i], live, _replaceShortcuts)) continue;
                _shortcutBaseline[i] = live.Clone();
                _edit.Zones[i] = live.Clone();
                updated = true;
            }
            if (updated) _zones.Load(_edit.Zones, _edit.Layout);
        }

        private bool ConfirmShortcutChanges()
        {
            var approved = new QuickZone[_edit.Zones.Length];
            while (true)
            {
                ReadShortcuts();
                int[] conflicts = Enumerable.Range(0, _edit.Zones.Length)
                    .Where(i => (approved[i] == null || !approved[i].SameAs(_original.Zones[i])) &&
                        ShortcutEdits.HasConflict(_shortcutBaseline[i], _edit.Zones[i], _original.Zones[i], _replaceShortcuts))
                    .ToArray();
                if (conflicts.Length == 0) return true;

                foreach (int i in conflicts) approved[i] = _original.Zones[i].Clone();
                string numbers = string.Join(", ", conflicts.Select(i => (i + 1).ToString()).ToArray());
                if (MessageBox.Show(this, Ui.Get(TextId.ShortcutConflict, numbers),
                    AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return false;
            }
        }

        private void BuildLayoutPage(Panel page, int cardX, int cardW)
        {
            _layoutsTab = LayoutButton(page, TextId.LayoutLibrary, new Rectangle(cardX, S(2), S(164), S(34)),
                delegate { SelectLayoutSection(false); });
            _shortcutsTab = LayoutButton(page, TextId.ShortcutsPage, new Rectangle(cardX + S(174), S(2), S(184), S(34)),
                delegate { SelectLayoutSection(true); });

            _layoutLibrary = new Panel { Bounds = new Rectangle(0, S(46), S(ContentW), S(PageH - 46)) };
            _shortcutPage = new Panel { Bounds = _layoutLibrary.Bounds };
            page.Controls.Add(_layoutLibrary);
            page.Controls.Add(_shortcutPage);

            Card assigned = MakeCard(_layoutLibrary, Ui.Get(TextId.LayoutAssignments), new Rectangle(cardX, 0, cardW, S(164)));
            _layoutAssignments = new Panel { AutoScroll = true, Bounds = new Rectangle(S(16), S(50), cardW - S(32), S(100)) };
            assigned.Controls.Add(_layoutAssignments);
            LayoutButton(assigned, TextId.LayoutManage, new Rectangle(cardW - S(208), S(10), S(190), S(32)), OpenLayoutsEditor);
            Card library = MakeCard(_layoutLibrary, Ui.Get(TextId.LayoutLibrary), new Rectangle(cardX, S(176), cardW, S(290)));
            _newLayoutButton = LayoutButton(library, TextId.LayoutNewName, new Rectangle(cardW - S(208), S(10), S(190), S(32)),
                delegate { OpenLayoutsEditor(null, true); });
            _layoutHotkeyHint = MakeLabel("", 12.5f, false, true);
            _layoutHotkeyHint.Location = new Point(S(18), S(45));
            library.Controls.Add(_layoutHotkeyHint);
            var layoutList = new LayoutOrderPanel(_sc, S(8)) { Bounds = new Rectangle(S(16), S(70), cardW - S(32), S(204)) };
            layoutList.LayoutMoved += delegate (Guid id, int index)
            {
                if (_edit.Layout.MoveLayout(id, index)) RefreshLayoutSummary(id);
            };
            _layoutList = layoutList;
            library.Controls.Add(layoutList);

            Label zoneKeysLabel = MakeLabel(Ui.Get(TextId.ZoneShortcuts), 13.5f, false, false);
            zoneKeysLabel.Location = new Point(cardX + S(3), S(7));
            _shortcutPage.Controls.Add(zoneKeysLabel);
            _zoneKeys = MakeToggle();
            _zoneKeys.Location = new Point(cardX + S(380), S(6));
            _zoneKeys.AccessibleName = zoneKeysLabel.Text;
            _shortcutPage.Controls.Add(_zoneKeys);
            _tips.SetToolTip(zoneKeysLabel, Ui.Get(TextId.ZoneShortcutsHint));
            _tips.SetToolTip(_zoneKeys, Ui.Get(TextId.ZoneShortcutsHint));
            Label shortcutHint = MakeLabel(Ui.Get(TextId.ShortcutsPageHint), 12.5f, false, true);
            shortcutHint.MaximumSize = new Size(cardW - S(6), 0);
            shortcutHint.Location = new Point(cardX + S(3), S(38));
            _shortcutPage.Controls.Add(shortcutHint);
            LayoutButton(_shortcutPage, TextId.ShortcutDefaults, new Rectangle(cardX + cardW - S(172), S(2), S(172), S(30)),
                delegate
                {
                    _edit.Zones = QuickZone.Defaults();
                    StageAllShortcuts();
                    _zones.Load(_edit.Zones, _edit.Layout);
                });

            Card zonesCard = MakeCard(_shortcutPage, null, new Rectangle(cardX, S(72), cardW, S(ZonesEditor.CardHeight)));
            _zones = new ZonesEditor(zonesCard, _sc);
            _zones.DetachRequested += delegate (int row)
            {
                ReadShortcuts();
                _edit.Zones[row].Detach(_edit.Layout);
                _zones.Load(_edit.Zones, _edit.Layout);
            };
            SelectLayoutSection(false);
        }

        private ModernButton LayoutButton(Control parent, TextId id, Rectangle bounds, MethodInvoker action)
        {
            var button = new ModernButton { Text = Ui.Get(id), Bounds = bounds };
            button.Click += delegate { action(); };
            parent.Controls.Add(button);
            return button;
        }

        private void SelectLayoutSection(bool shortcuts, Guid? revealLayout = null)
        {
            _layoutLibrary.Visible = !shortcuts;
            _shortcutPage.Visible = shortcuts;
            _layoutsTab.Primary = !shortcuts;
            _shortcutsTab.Primary = shortcuts;
            _layoutsTab.Invalidate();
            _shortcutsTab.Invalidate();
            if (shortcuts) ReadShortcuts();
            else RefreshLayoutSummary(revealLayout);
        }

        private void RefreshLayoutSummary(Guid? revealLayout = null)
        {
            _newLayoutButton.Enabled = _edit.Layout.Layouts.Count < LayoutOptions.MaxLayouts;
            _layoutHotkeyHint.Text = Ui.Get(TextId.LayoutLibraryHint, KeyNames.Get(_edit.Layout.Key));
            LayoutOverviewTile[] assignments = LayoutMonitor.Attached().Values.OrderByDescending(item => item.Screen.Primary)
                .ThenBy(item => item.Screen.Bounds.Left).ThenBy(item => item.Screen.Bounds.Top)
                .Select(item => new LayoutOverviewTile(_edit.Layout.Active(item.Id), _sc, item)).ToArray();
            FillLayoutTiles(_layoutAssignments, assignments, assignments.Length == 1 ? 1 : 2, S(82));

            LayoutOverviewTile revealedTile = null;
            LayoutOverviewTile[] layouts = _edit.Layout.Layouts.Select(layout =>
            {
                var tile = new LayoutOverviewTile(layout, _sc);
                tile.Click += delegate { OpenLayoutsEditor(layout.Id); };
                if (layout.Id == revealLayout) revealedTile = tile;
                return tile;
            }).ToArray();
            FillLayoutTiles(_layoutList, layouts, LayoutOrderPanel.Columns, S(95));
            if (revealedTile != null)
            {
                _layoutList.ScrollControlIntoView(revealedTile);
                revealedTile.Focus();
            }
        }

        private void FillLayoutTiles(Panel panel, LayoutOverviewTile[] tiles, int columns, int tileHeight)
        {
            Point scroll = panel.AutoScrollPosition;
            panel.SuspendLayout();
            panel.AutoScrollPosition = Point.Empty;
            while (panel.Controls.Count > 0) panel.Controls[0].Dispose();

            int gap = S(8);
            int rows = (tiles.Length + columns - 1) / columns;
            int contentHeight = rows == 0 ? 0 : rows * tileHeight + (rows - 1) * gap + S(2);
            int width = panel.Width - S(4) - (contentHeight > panel.Height ? SystemInformation.VerticalScrollBarWidth : 0);
            int available = width - (columns - 1) * gap;
            for (int i = 0; i < tiles.Length; i++)
            {
                int column = i % columns;
                int left = column * available / columns;
                int right = (column + 1) * available / columns;
                LayoutOverviewTile tile = tiles[i];
                tile.TabIndex = i;
                tile.Bounds = new Rectangle(S(2) + left + column * gap, S(1) + i / columns * (tileHeight + gap),
                    right - left, tileHeight);
                tile.BackColor = Theme.Current.Card;
                _tips.SetToolTip(tile, tile.AccessibleName);
                panel.Controls.Add(tile);
            }
            panel.AutoScrollMinSize = new Size(0, contentHeight);
            panel.ResumeLayout();
            panel.AutoScrollPosition = new Point(-scroll.X, -scroll.Y);
        }

        private void Save()
        {
            SetStatus("", false);
            // erst prüfen, dann speichern – bei einem Fehler bleibt das Fenster offen
            int[] keys = { _resizeOn.Checked ? _resizeKey.Key : -1, _moveOn.Checked ? _moveKey.Key : -2, _centerOn.Checked ? _centerKey.Key : -3 };
            if (keys[0] == keys[1] || keys[0] == keys[2] || keys[1] == keys[2])
            {
                SetStatus(Ui.Get(TextId.DuplicateKeys), false);
                return;
            }
            if (_edit.Layout.Monitors.Count > 0 || _edit.Layout.Key != _original.Layout.Key)
            {
                int layoutKey = _edit.Layout.Key;
                foreach (int gridKey in keys)
                {
                    if (!KeyNames.Matches(gridKey, (uint)layoutKey) && !KeyNames.Matches(layoutKey, (uint)gridKey)) continue;
                    SetStatus(Ui.Get(TextId.LayoutKeyConflict), false);
                    return;
                }
            }
            ReadValues();
            if (!ConfirmShortcutChanges()) return;
            // Die letzte Auswahl merkt sich WindowGrid laufend – nicht mit dem Stand beim Öffnen überschreiben
            SyncRuntimeFields();
            bool autoWanted = _autostart.Checked;
            bool autoNow = Autostart.IsEnabled;
            if (!_edit.Save())
            {
                SetStatus(Ui.Get(TextId.SaveFailed), false);
                return;
            }
            _original.CopyFrom(_edit);
            _shortcutBaseline = _edit.Zones.Select(zone => zone.Clone()).ToArray();
            _replaceShortcuts = false;
            _zones.Load(_edit.Zones, _edit.Layout);

            // Autostart (nur HKCU\...\Run, ohne Adminrechte)
            if (autoWanted != autoNow && !Autostart.Set(autoWanted))
            {
                // übrige Einstellungen sind gespeichert; das Fenster bleibt offen, damit man es erneut versuchen kann
                if (Saved != null) Saved(this, EventArgs.Empty);
                SetStatus(Ui.Get(TextId.AutostartFailed), false);
                return;
            }

            if (Saved != null) Saved(this, EventArgs.Empty);
            // globale Vorgabe: Speichern schließt das Fenster nicht, sondern meldet kurz grün "Gespeichert"
            SetStatus(Ui.Get(TextId.Saved), true);
        }

        /// <summary>Text der Statuszeile links neben den Knöpfen: Fehler rot (bleibt), Erfolg grün (verschwindet nach 4 s).</summary>
        internal bool SaveSucceeded { get { return (_error.Tag as string) == "ok"; } }

        internal void SetStatus(string text, bool ok)
        {
            if (_statusTimer != null) _statusTimer.Stop();
            _error.Tag = ok ? "ok" : "error";
            Palette p = Theme.Current;
            _error.ForeColor = ok ? OkColor(p) : ErrorColor(p);
            _error.Text = text;
            if (ok && text.Length > 0)
            {
                if (_statusTimer == null)
                {
                    _statusTimer = new Timer();
                    _statusTimer.Interval = 4000;
                    _statusTimer.Tick += delegate { _statusTimer.Stop(); if ((_error.Tag as string) == "ok") _error.Text = ""; };
                }
                _statusTimer.Start();
            }
        }

        /// <summary>Grün für Erfolgsmeldungen (Windows 11: hell #0F7B0F, dunkel #6CCB5F).</summary>
        private static Color OkColor(Palette p)
        {
            return p.Dark ? Color.FromArgb(108, 203, 95) : Color.FromArgb(15, 123, 15);
        }

        // ------------------------------------------------------------------ Design

        private void ApplyTheme()
        {
            Palette p = Theme.Current;
            Theme.Accent = CurrentAccent;
            BackColor = p.Back;
            ForeColor = p.Text;
            ApplyTheme(this, p);
            if (IsHandleCreated) NativeMethods.UseDarkTitleBar(Handle, p.Dark);
            InvalidateAll(this);
        }

        private static void ApplyTheme(Control parent, Palette p)
        {
            foreach (Control c in parent.Controls)
            {
                bool onCard = parent is Card || parent.BackColor == p.Card;

                if (!(c is Card)) c.BackColor = onCard ? p.Card : p.Back;
                if (c is Label)
                {
                    string tag = c.Tag as string;
                    c.ForeColor = tag == "error" ? ErrorColor(p) : tag == "ok" ? OkColor(p) : tag == "sub" ? p.SubText : p.Text;
                }
                if (c is GridPreview) c.BackColor = p.Card;
                if (c is TextField) continue; // zeichnet sich selbst passend zum Farbschema
                if (c.Controls.Count > 0) ApplyTheme(c, p);
            }
        }

        /// <summary>Rot für Fehlermeldungen (Windows 11: hell #C42B1C, dunkel #FF99A4).</summary>
        private static Color ErrorColor(Palette p)
        {
            return p.Dark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(196, 43, 28);
        }

        private static void InvalidateAll(Control c)
        {
            c.Invalidate();
            foreach (Control child in c.Controls) InvalidateAll(child);
        }

        private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke((MethodInvoker)ApplyTheme);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.UseDarkTitleBar(Handle, Theme.IsDark);
        }

        // Feste Größe: am Rand keine Pfeile zum Größe-Ändern anzeigen (Randbereiche als Client-Bereich melden)
        private const int WM_NCHITTEST = 0x0084, HTCLIENT = 1, HTLEFT = 10, HTBOTTOMRIGHT = 17;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_NCHITTEST)
            {
                int hit = m.Result.ToInt32();
                if (hit >= HTLEFT && hit <= HTBOTTOMRIGHT) m.Result = (IntPtr)HTCLIENT;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Feste Größe trotz normalem Rahmen
            MinimumSize = Size;
            MaximumSize = Size;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _btnSave.Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_languageMenu != null && _languageMenu.Visible)
            {
                base.OnKeyDown(e);
                return;
            }
            bool capturing = _resizeKey.Capturing || _moveKey.Capturing || _centerKey.Capturing;
            // Esc = Abbrechen, Enter = Speichern (außer ein Knopf hat den Fokus – der löst selbst aus)
            if (e.KeyCode == Keys.Escape && !capturing) { _discard = true; Close(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter && e.Modifiers == Keys.None && !capturing &&
                !(ActiveControl is ModernButton) && !(ActiveControl is LayoutOverviewTile))
            {
                Save();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                if (_statusTimer != null) _statusTimer.Dispose();
                if (_navTimer != null) _navTimer.Dispose();
                if (_navHover != null) _navHover.Dispose();
                if (_moreMenu != null) _moreMenu.Dispose();
                if (_languageMenu != null) _languageMenu.Dispose();
                if (_tips != null) _tips.Dispose();
                if (_logo != null && _logo.Image != null) _logo.Image.Dispose();
            }
            base.Dispose(disposing);
        }
    }
    /// <summary>Label, das seinen Text ohne Innenabstand zeichnet und misst (TextRenderer mit NoPadding).</summary>
    internal sealed class NoPaddingLabel : Label
    {
        private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        public NoPaddingLabel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            return TextRenderer.MeasureText(Text, Font, Size.Empty, Flags);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            TextRenderer.DrawText(e.Graphics, Text, Font, Point.Empty, ForeColor, BackColor, Flags);
        }

        /// <summary>Rechter Rand der tatsächlich gezeichneten Schrift (Pixel ab links, 0 = nicht ermittelbar).</summary>
        public static int InkRight(Label label)
        {
            Size size = TextRenderer.MeasureText(label.Text, label.Font, Size.Empty, Flags);
            int w = size.Width + size.Height, h = size.Height; // mit Reserve, falls die Messung zu knapp ist
            if (w <= 0 || h <= 0) return 0;
            try
            {
                using (Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.White);
                        TextRenderer.DrawText(g, label.Text, label.Font, Point.Empty, Color.Black, Color.White, Flags);
                    }
                    for (int x = w - 1; x >= 0; x--)
                        for (int y = 0; y < h; y++)
                        {
                            Color c = bmp.GetPixel(x, y);
                            if (c.R < 160 || c.G < 160 || c.B < 160) return x + 1;
                        }
                }
            }
            catch { }
            return 0;
        }
    }
}
