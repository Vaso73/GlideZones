// WindowGrid – Fenster beim Ziehen per Raster anordnen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Threading;
using System.Windows.Forms;

namespace WindowGrid
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // Screenshots für GitHub mit Beispieldaten: GlideZones-Portable.exe --screenshots [Zielordner]
            int shot = Array.FindIndex(args, a => string.Equals(a, "--screenshots", StringComparison.OrdinalIgnoreCase));
            if (shot >= 0)
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                string dir = shot + 1 < args.Length ? args[shot + 1] : System.IO.Path.Combine(AppInfo.ExeDirectory, "Screenshots");
                return Demo.RunScreenshots(dir) ? 0 : 1;
            }

            Ui.Language = Ui.ResolveLanguage(UiLanguage.Auto);
            int finishUpdate = Array.FindIndex(args, a => string.Equals(a, "--finish-update", StringComparison.Ordinal));
            string updateAttempt = finishUpdate >= 0 && finishUpdate + 1 < args.Length ? args[finishUpdate + 1] : null;
            bool restart = updateAttempt != null || Array.Exists(args, a =>
                string.Equals(a, "/neustart", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--nach-update", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--aktualisieren", StringComparison.OrdinalIgnoreCase));
            DateTime until = DateTime.UtcNow.AddSeconds(30);

            // Einzelinstanz-Sperre mit Zugriffsrechten für das eigene Konto (auch zwischen Instanzen mit und ohne
            // Administratorrechte); beim Neustart bis zur Frist auf die Freigabe warten
            bool created;
            Mutex lockHandle = SingleInstance.Acquire(restart, until, out created);
            if (lockHandle == null || !created)
            {
                if (lockHandle != null) lockHandle.Dispose();
                // Läuft schon – dort die Einstellungen öffnen (bei einer Instanz mit Administratorrechten aus Versionen
                // bis 1.73 ist das Ereignis nicht erreichbar; dann bleibt es still beim Beenden)
                try
                {
                    EventWaitHandle ev = EventWaitHandle.OpenExisting(TrayContext.ShowSettingsEventName);
                    ev.Set();
                    ev.Dispose();
                }
                catch { }
                if (restart)
                {
                    Log.Write("Start", "Neustart abgebrochen – die bisherige Instanz läuft noch.");
                }
                return 0;
            }
            using (Mutex mutex = lockHandle)
            {

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e)
                {
                    Log.Write("Unerwarteter Fehler", e.ExceptionObject as Exception);
                };
                Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e)
                {
                    Log.Write("Unerwarteter Fehler", e.Exception);
                    MessageBox.Show(Ui.Get(TextId.UnexpectedError) + e.Exception.Message, AppInfo.Name,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                using (var context = new TrayContext(updateAttempt)) Application.Run(context);
                GC.KeepAlive(mutex);
            }
            return 0;
        }
    }
}