// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace WindowGrid
{
    internal sealed class Updater
    {
        internal static Updater Current { get; set; }
        internal const string ReleasesPage = "https://github.com/Vaso73/GlideZones/releases";
        private static readonly Version Installed = new Version(AppInfo.Version);
        private readonly Control _dispatcher;
        private readonly Func<bool> _hasUnsavedSettings;
        private readonly Action _exit;
        private TextId _status = TextId.UpdateNotChecked;

        internal bool Busy { get; private set; }
        internal ReleaseInfo Available { get; private set; }
        internal string Status
        {
            get
            {
                return _status == TextId.UpdateAvailable
                    ? Ui.Get(_status, Available.Version)
                    : Ui.Get(_status);
            }
        }

        internal event Action Changed;

        internal Updater(Control dispatcher, Func<bool> hasUnsavedSettings, Action exit)
        {
            _dispatcher = dispatcher;
            _hasUnsavedSettings = hasUnsavedSettings;
            _exit = exit;
        }

        internal void Check(Action<ReleaseInfo> startupOffer = null)
        {
            if (Busy) return;
            Busy = true;
            SetStatus(TextId.UpdateChecking);
            ThreadPool.QueueUserWorkItem(delegate
            {
                ReleaseInfo release = null;
                TextId result;
                try
                {
                    ReleaseInfo latest = PortableUpdateService.Check();
                    if (latest.Version > Installed) release = latest;
                    result = release == null ? TextId.UpdateCurrent : TextId.UpdateAvailable;
                }
                catch (WebException) { result = TextId.UpdateUnreachable; }
                catch (Exception ex)
                {
                    Log.Write("Update check", ex.GetType().Name);
                    result = TextId.UpdateInvalid;
                }

                Dispatch(delegate
                {
                    Busy = false;
                    Available = release;
                    SetStatus(result);
                    if (release != null && startupOffer != null) startupOffer(release);
                });
            });
        }

        internal void Install(IWin32Window owner)
        {
            ReleaseInfo release = Available;
            if (Busy || release == null) return;
            if (!PortableUpdate.CanInstall)
            {
                MessageBox.Show(owner, Ui.Get(TextId.UpdateInstallUnavailable), AppInfo.Name,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_hasUnsavedSettings())
            {
                MessageBox.Show(owner, Ui.Get(TextId.SaveOrDiscardFirst), AppInfo.Name,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show(owner, Ui.Get(TextId.UpdateConfirm, release.Version), AppInfo.Name,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            if (Busy || release != Available) return;

            Busy = true;
            SetStatus(TextId.UpdateDownloading);
            ThreadPool.QueueUserWorkItem(delegate
            {
                PortableUpdate pending = null;
                try { pending = PortableUpdate.Prepare(release); }
                catch (Exception ex) { Log.Write("Update download", ex.GetType().Name); }

                if (!Dispatch(delegate { Apply(pending); }) && pending != null) pending.Dispose();
            });
        }

        private void Apply(PortableUpdate pending)
        {
            bool unsaved = pending != null && _hasUnsavedSettings();
            bool started = false;
            using (pending)
            {
                if (pending != null && !unsaved)
                {
                    try
                    {
                        pending.Start();
                        started = true;
                    }
                    catch (Exception ex) { Log.Write("Update restart", ex.GetType().Name); }
                }
            }

            if (started) _exit();
            else
            {
                Busy = false;
                SetStatus(unsaved ? TextId.SaveOrDiscardFirst : TextId.UpdateInstallFailed);
            }
        }

        private bool Dispatch(MethodInvoker callback)
        {
            try
            {
                _dispatcher.BeginInvoke(callback);
                return true;
            }
            catch (InvalidOperationException) { return false; }
        }

        private void SetStatus(TextId status)
        {
            _status = status;
            if (Changed != null) Changed();
        }
    }
}
