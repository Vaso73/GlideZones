// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace WindowGrid
{
    /// <summary>Tray-Symbol mit Menü – das Programm läuft unsichtbar im Hintergrund.</summary>
    internal sealed class TrayContext : ApplicationContext
    {
        public const string ShowSettingsEventName = AppInfo.Name + "_ShowSettings";

        private readonly Settings _settings;
        private readonly GridEngine _engine;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private Point _menuAnchor; // Mausposition beim Öffnen des Tray-Menüs
        private readonly Icon _appIcon;
        private readonly Icon _trayIcon;
        private readonly Icon _trayIconPaused;
        private MenuTheme _menuTheme;
        private float _menuScale = 1f;
        private readonly EventWaitHandle _showEvent;
        private readonly RegisteredWaitHandle _showWait;
        private readonly Control _invoker;
        private SettingsForm _form;
        private System.Windows.Forms.Timer _updateTimer;
        private bool _showUpdateOnBalloonClick;
        /// <summary>Nur für die Screenshots: Menü mit Beispieldaten, ohne Tray-Symbol und ohne Hooks.</summary>
        private TrayContext(Settings settings, Icon appIcon)
        {
            _settings = settings;
            _appIcon = appIcon;
            _menu = new ContextMenuStrip();
            BuildMenu();
            _menu.Opened += delegate { MenuHelper.RoundCorners(_menu); };
        }

        internal static ContextMenuStrip CreateDemoMenu(Settings settings, Icon appIcon)
        {
            return new TrayContext(settings, appIcon)._menu;
        }

        public TrayContext(string updateAttempt)
        {
            _invoker = new Control();
            IntPtr h = _invoker.Handle;
            GC.KeepAlive(h);

            _settings = Settings.Load();
            Ui.Language = Ui.ResolveLanguage(_settings.Language);
            _appIcon = LoadIcon(32);
            _trayIcon = LoadIcon(SystemInformation.SmallIconSize.Width);
            _trayIconPaused = MakeGrayIcon(_trayIcon);

            _engine = new GridEngine(_settings);
            _engine.Start();
            if (!AppInfo.IsPreview)
            {
                Autostart.UpdateMovedPath(); // Programmordner verschoben: Autostart auf den neuen Pfad umstellen
                if (!AppInfo.IsPortable && !Demo.Active && !_settings.KeepOldTask) CheckOldTask();
            }
            _engine.ElevatedWindowDragged += OnElevatedWindowDragged;

            _menu = new ContextMenuStrip();
            BuildMenu();
            _menu.Opening += delegate (object sender, System.ComponentModel.CancelEventArgs e)
            {
                BuildMenu(); // jedes Mal frisch: Design, Akzentfarbe und Zustände aktuell
                _menuAnchor = Cursor.Position;
                e.Cancel = false;
            };
            _menu.Opened += delegate
            {
                // bei mehreren Bildschirmen nicht auf den Nachbarbildschirm ragen (globale Vorgabe)
                MenuHelper.KeepOnScreen(_menu, _menuAnchor);
                MenuHelper.RoundCorners(_menu);
            };

            _tray = new NotifyIcon();
            _tray.ContextMenuStrip = _menu;
            _tray.MouseClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowSettings(); };
            UpdateTray();
            _tray.Visible = true;

            // Zweiter Programmstart öffnet die Einstellungen der laufenden Instanz
            _showEvent = SingleInstance.CreateShowEvent(ShowSettingsEventName);
            _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent, delegate
            {
                try { _invoker.BeginInvoke((MethodInvoker)ShowSettings); } catch { }
            }, null, -1, false);

            if (_settings.FirstRun)
            {
                _settings.FirstRun = false;
                bool saved = _settings.Save();
                if (!saved && AppInfo.IsPortable)
                    MessageBox.Show(Ui.Get(TextId.PortableWriteFailed), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _tray.ShowBalloonTip(6000, Ui.Get(TextId.AppRunning),
                    Ui.Get(TextId.FirstRunHint, KeyNames.Get(_settings.ResizeKey)),
                    ToolTipIcon.Info);
            }
            WarnIfOldVersionRunning();
            bool rolledBack = PortableUpdate.Complete(updateAttempt);
            if (AppInfo.IsPortable && !AppInfo.IsPreview)
            {
                Updater.Current = new Updater(_invoker, HasUnsavedSettings, ExitApp);
                _tray.BalloonTipClicked += delegate
                {
                    if (_showUpdateOnBalloonClick) ShowAbout();
                };
                _updateTimer = new System.Windows.Forms.Timer { Interval = rolledBack ? 1000 : 8000 };
                _updateTimer.Tick += delegate
                {
                    _updateTimer.Stop();
                    if (rolledBack)
                    {
                        _tray.ShowBalloonTip(7000, AppInfo.Name, Ui.Get(TextId.UpdateRolledBack), ToolTipIcon.Warning);
                        return;
                    }
                    Updater.Current.Check(delegate (ReleaseInfo release)
                    {
                        _showUpdateOnBalloonClick = true;
                        _tray.ShowBalloonTip(8000, AppInfo.Name,
                            Ui.Get(TextId.UpdateStartupOffer, release.Version), ToolTipIcon.Info);
                    });
                };
                _updateTimer.Start();
            }
        }

        /// <summary>
        /// Alte Aufgabe AppInfo.Name (Autostart mit höchsten Rechten aus früheren Versionen) im Hintergrund suchen und
        /// das Entfernen anbieten; danach den normalen Autostart setzen. "Nein" merkt sich WindowGrid (AlteAufgabeBehalten).
        /// </summary>
        private void CheckOldTask()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                OldTask task = Autostart.QueryOldTask();
                if (task == null) return; // keine alte Aufgabe
                if (task.Error != null)
                {
                    // Lesefehler gesondert melden (nicht als "keine Aufgabe" werten); beim nächsten Start erneut versuchen
                    Log.Write("Alte Aufgabe prüfen", "Aufgabenplanung nicht lesbar: " + task.Error);
                    return;
                }
                try { _invoker.BeginInvoke((MethodInvoker)delegate { AskOldTask(task); }); } catch { }
            });
        }

        // Rückfrage "mit Adminrechten neu starten": bei jedem Ziehen eines Admin-Fensters, aber nie zwei zugleich
        private bool _adminAskOpen; // Rückfrage läuft oder wartet auf das Loslassen
        private string _adminWindow;

        /// <summary>
        /// Ein Fenster eines Programms mit Administratorrechten wurde gezogen: nach dem Loslassen fragen, ob WindowGrid
        /// mit Administratorrechten neu starten soll (gilt bis zum nächsten Beenden). Kommt bei jedem Ziehen wieder;
        /// außerdem jederzeit möglich über das Tray-Menü „Mit Administratorrechten neu starten“.
        /// </summary>
        private void OnElevatedWindowDragged(string name)
        {
            if (_adminAskOpen) return;
            _adminAskOpen = true;
            _adminWindow = name;
            System.Windows.Forms.Timer wait = new System.Windows.Forms.Timer();
            wait.Interval = 300;
            wait.Tick += delegate
            {
                if (_engine.Dragging || (Control.MouseButtons & MouseButtons.Left) != 0) return; // erst nach dem Loslassen
                wait.Stop();
                wait.Dispose();
                try { AskRestartAsAdmin(); }
                finally { _adminAskOpen = false; }
            };
            wait.Start();
        }

        private void AskRestartAsAdmin()
        {
            string who = string.IsNullOrEmpty(_adminWindow) ? Ui.Get(TextId.ElevatedWindow) : Ui.Get(TextId.ElevatedProgram, _adminWindow);
            DialogResult r = MessageBox.Show(
                who + " " + Ui.Get(TextId.ConfirmAdminRestart),
                AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            RestartElevated();
        }

        /// <summary>WindowGrid mit Administratorrechten neu starten (runas). false, wenn nicht neu gestartet wurde.</summary>
        private bool RestartElevated()
        {
            if (_form != null && !_form.IsDisposed && _form.HasChanges())
            {
                MessageBox.Show(Ui.Get(TextId.SaveOrDiscardFirst), AppInfo.Name,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            if (!Autostart.RestartAsAdmin()) return false;
            ExitApp();
            return true;
        }

        private void AskOldTask(OldTask task)
        {
            bool own = Autostart.IsOwnExe(task);
            string cmds = task.Commands.Count > 0 ? string.Join("\n", task.Commands.ToArray()) : Ui.Get(TextId.NoTaskAction);
            string text =
                Ui.Get(TextId.OldScheduledTask) +
                (task.Highest ? Ui.Get(TextId.TaskElevated) : "") + ":\n\n" + cmds +
                (task.User.Length > 0 ? Ui.Get(TextId.TaskUser) + task.User : "") +
                (own ? "" : Ui.Get(TextId.CheckTaskAction)) +
                Ui.Get(TextId.ConfirmTaskRemoval);
            DialogResult r = MessageBox.Show(text, AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                own ? MessageBoxDefaultButton.Button1 : MessageBoxDefaultButton.Button2);
            if (r == DialogResult.Yes)
            {
                if (Autostart.RemoveOldTask(task))
                {
                    if (!Autostart.Set(true))
                        MessageBox.Show(Ui.Get(TextId.TaskRemovedAutostartFailed),
                            AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                    MessageBox.Show(Ui.Get(TextId.TaskRemovalFailed),
                        AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                _settings.KeepOldTask = true; // nicht mehr fragen
                try { _settings.Save(); } catch { }
            }
        }

        private static string ShortVersion
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return v.Major + "." + v.Minor;
            }
        }

        internal static Icon LoadIcon(int size)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(AppInfo.IconResourceName))
                {
                    if (s != null) return new Icon(s, size, size);
                }
            }
            catch { }
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            return SystemIcons.Application;
        }

        private static Icon MakeGrayIcon(Icon source)
        {
            try
            {
                using (Bitmap bmp = Theme.IconToBitmap(source, source.Width))
                using (Bitmap gray = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(gray))
                    {
                        ColorMatrix cm = new ColorMatrix(new float[][]
                        {
                            new float[] { 0.3f, 0.3f, 0.3f, 0, 0 },
                            new float[] { 0.59f, 0.59f, 0.59f, 0, 0 },
                            new float[] { 0.11f, 0.11f, 0.11f, 0, 0 },
                            new float[] { 0, 0, 0, 0.55f, 0 },
                            new float[] { 0, 0, 0, 0, 1 }
                        });
                        using (ImageAttributes ia = new ImageAttributes())
                        {
                            ia.SetColorMatrix(cm);
                            g.DrawImage(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                        }
                    }
                    IntPtr hIcon = gray.GetHicon();
                    return Icon.FromHandle(hIcon);
                }
            }
            catch { return source; }
        }

        /// <summary>Tray-Menü im Windows-11-Stil (wie Monitor Dimmer): Kopf mit Status, Symbole, Schalter.</summary>
        private void BuildMenu()
        {
            Theme.Accent = _settings.Accent;
            ToolStripItem[] old = new ToolStripItem[_menu.Items.Count];
            _menu.Items.CopyTo(old, 0);
            _menu.Items.Clear();
            foreach (ToolStripItem o in old) o.Dispose();

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _menuScale = g.DpiX / 96f;
            _menuTheme = MenuTheme.Current();
            _menu.Renderer = new ModernRenderer(_menuTheme, _menuScale);
            _menu.Font = new Font("Segoe UI", 9.5f);
            _menu.ShowCheckMargin = false;
            _menu.ShowItemToolTips = false;
            // Ab Windows 11 zeichnet das System selbst einen Schatten – den alten WinForms-Schatten abschalten
            if (Environment.OSVersion.Version.Build >= 22000) _menu.DropShadowEnabled = false;
            _menu.ShowImageMargin = true;
            _menu.ImageScalingSize = new Size(IconWidth, (int)(16 * _menuScale));
            _menu.Padding = new Padding(0, (int)(4 * _menuScale), 0, (int)(4 * _menuScale));

            // ---------- Kopf ----------
            Image icon = null;
            try { icon = Theme.IconToBitmap(_appIcon, (int)(64 * _menuScale)); } catch { }
            MenuHeader header = new MenuHeader(_menuTheme, _menuScale, icon);
            header.Title = AppInfo.Name;
            header.Badge = !Demo.Active && Autostart.IsElevated ? "ADMIN" : null;
            header.Version = "v" + ShortVersion;
            header.Status = _settings.Paused ? Ui.Get(TextId.Paused) : Ui.Get(TextId.TrayActive, KeyNames.Get(_settings.ResizeKey));
            header.StatusColor = _settings.Paused ? Color.FromArgb(150, 150, 150) : Color.FromArgb(34, 160, 80);
            header.Size = header.GetPreferredSize(Size.Empty);
            _menu.Items.Add(header);
            _menu.Items.Add(new ToolStripSeparator());

            // ---------- Einträge ----------
            GlyphMenuItem settings = Item(Ui.Get(TextId.SettingsMenu), MenuHelper.Settings, ShowSettings);
            settings.Font = new Font(_menu.Font, FontStyle.Bold);
            _menu.Items.Add(settings);
            _menu.Items.Add(Item(Ui.Get(TextId.WindowLayouts), MenuHelper.Settings, delegate
            {
                ShowSettings();
                _form.SelectPage(SettingsForm.WindowLayoutsPage);
                _form.OpenLayoutsEditor();
            }));

            GlyphMenuItem undo = Item(Ui.Get(TextId.UndoWindowMove), MenuHelper.Undo, delegate
            {
                _engine.UndoLastWindowMove(delegate
                {
                    _tray.ShowBalloonTip(5000, AppInfo.Name, Ui.Get(TextId.UndoWindowMoveFailed), ToolTipIcon.Warning);
                });
            });
            undo.Enabled = _engine != null && _engine.CanUndoWindowMove;
            _menu.Items.Add(undo);

            GlyphMenuItem pause = Item(Ui.Get(TextId.Pause), MenuHelper.Pause, delegate { SetPaused(!_settings.Paused); });
            MakeToggle(pause, _settings.Paused);
            _menu.Items.Add(pause);

            bool autoOn = Demo.Active || Autostart.IsEnabled;
            GlyphMenuItem auto = Item(Ui.Get(TextId.StartWithWindows), MenuHelper.Startup, delegate
            {
                if (!Autostart.Set(!autoOn))
                    MessageBox.Show(Ui.Get(TextId.TrayAutostartFailed), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            });
            auto.Enabled = !AppInfo.IsPreview;
            MakeToggle(auto, autoOn);
            _menu.Items.Add(auto);
            if (!Autostart.IsElevated)
                _menu.Items.Add(Item(Ui.Get(TextId.RestartAsAdmin), MenuHelper.Shield, delegate
                {
                    if (!Demo.Active) RestartElevated();
                }));
            _menu.Items.Add(new ToolStripSeparator());

            _menu.Items.Add(Item(Ui.Get(TextId.About), MenuHelper.Info, ShowAbout));
            _menu.Items.Add(Item(Ui.Get(TextId.Exit), MenuHelper.Power, ExitApp));
            // Unsichtbare Leerzeile: mehr Luft unter "Beenden" (der Innenabstand unten wird von Windows ignoriert)
            _menu.Items.Add(new MenuSpacer((int)(6 * _menuScale)));
        }

        private int IconWidth
        {
            get { return (int)(36 * _menuScale); }
        }

        /// <summary>Einheitliche Zeilenhöhe wie im Monitor Dimmer: Schrifthöhe + je 4 Einheiten oben und unten.</summary>
        private int RowHeight
        {
            get { return TextRenderer.MeasureText("Ag", _menu.Font).Height + (int)(8 * _menuScale); }
        }

        private GlyphMenuItem Item(string text, char glyph, MethodInvoker action)
        {
            GlyphMenuItem item = new GlyphMenuItem(text);
            int pad = (int)(5 * _menuScale);
            item.Padding = new Padding(0, pad, (int)(8 * _menuScale), pad);
            item.ShowShortcutKeys = true;
            item.FixedHeight = RowHeight;
            if (glyph != '\0') item.Glyph = MenuHelper.Glyph(glyph, _menuTheme.Text, (int)(16 * _menuScale));
            // Unsichtbarer Platzhalter: reserviert die volle Breite der Symbolspalte
            item.Image = MenuHelper.Blank(IconWidth, (int)(16 * _menuScale));
            item.ImageScaling = ToolStripItemImageScaling.None;
            if (action != null) item.Click += delegate { action(); };
            return item;
        }

        /// <summary>Schalter rechts im Menüeintrag statt Haken.</summary>
        private static void MakeToggle(GlyphMenuItem item, bool on)
        {
            item.IsToggle = true;
            item.ToggleOn = on;
            // Platz rechts für den Schalter: Windows reserviert die Breite des "Tastenkürzel"-Texts
            item.ShortcutKeyDisplayString = "\u2007\u2007\u2007\u2007\u2007\u2007";
        }

        private void UpdateTray()
        {
            _tray.Icon = _settings.Paused ? _trayIconPaused : _trayIcon;
            string text = Ui.Get(TextId.TrayDragHint, KeyNames.Get(_settings.ResizeKey));
            if (text.Length > 63) text = text.Substring(0, 63);
            _tray.Text = _settings.Paused ? Ui.Get(TextId.TrayPaused) : text;
        }

        private void SetPaused(bool paused)
        {
            _settings.Paused = paused;
            if (paused) _engine.DismissWindowPicker();
            _settings.Save();
            UpdateTray();
        }

        private void ShowSettings()
        {
            if (_form == null || _form.IsDisposed)
            {
                _form = new SettingsForm(_settings, _appIcon);
                _form.Saved += delegate (object sender, EventArgs e)
                {
                    SettingsForm savedForm = (SettingsForm)sender;
                    UiLanguage language = Ui.ResolveLanguage(_settings.Language);
                    if (Ui.Language != language)
                    {
                        Ui.Language = language;
                        int page = savedForm.CurrentPage;
                        Point position = savedForm.Location;
                        _invoker.BeginInvoke((MethodInvoker)delegate
                        {
                            if (_form != savedForm || savedForm.IsDisposed) return;
                            bool saved = savedForm.SaveSucceeded;
                            savedForm.CloseWithoutAsking();
                            ShowSettings();
                            _form.Location = position;
                            _form.SelectPage(page);
                            _form.SetStatus(Ui.Get(saved ? TextId.Saved : TextId.AutostartFailed), saved);
                        });
                    }
                    UpdateTray();
                    _engine.DismissWindowPicker();
                    _engine.UpdateHotkeys();
                };
                _form.ExitRequested += delegate { ExitApp(); };
                _form.FormClosed += delegate
                {
                    _form = null;
                    Theme.Accent = _settings.Accent; // Vorschau-Farbe verwerfen, falls mit "Abbrechen" geschlossen
                };
                _form.Show();
            }
            if (_form.WindowState == FormWindowState.Minimized) _form.WindowState = FormWindowState.Normal;
            _form.Activate();
            _form.BringToFront();
        }

        private void WarnIfOldVersionRunning()
        {
            bool oldRunning = false;
            try
            {
                if (Process.GetProcessesByName("WindowGridOverlay").Length > 0) oldRunning = true;
                int me = Process.GetCurrentProcess().Id;
                foreach (Process p in Process.GetProcessesByName("WindowGrid"))
                {
                    if (p.Id == me) continue;
                    try
                    {
                        if (!string.Equals(p.MainModule.FileName, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase))
                            oldRunning = true;
                    }
                    catch { oldRunning = true; }
                }
            }
            catch { }
            if (oldRunning)
            {
                _tray.ShowBalloonTip(8000, Ui.Get(TextId.OldVersionRunning),
                    Ui.Get(TextId.CloseOldVersion),
                    ToolTipIcon.Warning);
            }
        }

        private bool HasUnsavedSettings()
        {
            return _form != null && !_form.IsDisposed && _form.HasChanges();
        }

        private void ShowAbout()
        {
            _showUpdateOnBalloonClick = false;
            AboutDialog.ShowFor(_form != null && !_form.IsDisposed && _form.Visible ? _form : null);
        }

        private void ExitApp()
        {
            AboutDialog.CloseOpen();
            if (_form != null && !_form.IsDisposed) _form.CloseWithoutAsking();
            _tray.Visible = false;
            _showWait.Unregister(null);
            _engine.Dispose();
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_updateTimer != null) _updateTimer.Dispose();
                Updater.Current = null;
                _tray.Dispose();
                _menu.Dispose();
                _showEvent.Dispose();
                _invoker.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}