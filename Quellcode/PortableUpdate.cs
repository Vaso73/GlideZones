// SPDX-License-Identifier: GPL-3.0-or-later
// Portable executable replacement derived from WindowGrid (© 2026 Günther Schoder).

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace WindowGrid
{
    internal sealed class PortableUpdate : IDisposable
    {
        private readonly string _attempt = Guid.NewGuid().ToString("N");
        private readonly string _work;
        private readonly string _candidate;
        private readonly Version _version;
        private string _candidateHash;
        private bool _handedOff;

        private PortableUpdate(Version version)
        {
            _version = version;
            _work = Work(_attempt);
            _candidate = Path.Combine(_work, "new.exe");
        }

        internal static bool CanInstall
        {
            get
            {
                return AppInfo.IsPortable && !AppInfo.IsPreview && !Autostart.IsElevated &&
                    SafeIo.IsLocalUnredirected(typeof(AppInfo).Assembly.Location);
            }
        }

        internal static PortableUpdate Prepare(ReleaseInfo release)
        {
            if (!CanInstall || release.Version <= new Version(AppInfo.Version))
                throw new InvalidOperationException("The update cannot be installed in this session.");

            var pending = new PortableUpdate(release.Version);
            if (Directory.Exists(pending._work) || !SafeIo.IsLocalUnredirected(pending._work))
                throw new IOException("The update directory is unavailable.");
            Directory.CreateDirectory(pending._work);
            try
            {
                pending._candidateHash = PortableUpdateService.Stage(release, pending._candidate);
                if (FileVersionInfo.GetVersionInfo(pending._candidate).FileVersion != release.Version.ToString())
                    throw new InvalidDataException("Unexpected executable version.");
                return pending;
            }
            catch
            {
                pending.Dispose();
                throw;
            }
        }

        internal void Start()
        {
            string target = typeof(AppInfo).Assembly.Location;
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string powershell = Path.Combine(system, @"WindowsPowerShell\v1.0\powershell.exe");
            if (!SafeIo.IsLocalUnredirected(_candidate) || !SafeIo.IsLocalUnredirected(target))
                throw new IOException("The application or update path has changed.");

            var script = new StringBuilder();
            AppendVariable(script, "target", target);
            AppendVariable(script, "work", _work);
            AppendVariable(script, "expected", _candidateHash);
            AppendVariable(script, "version", _version.ToString());
            AppendVariable(script, "oldHash", Sha256Of(target));
            AppendVariable(script, "id", _attempt);
            using (Process self = Process.GetCurrentProcess())
            {
                script.Append("$oldPid = ").Append(self.Id.ToString(CultureInfo.InvariantCulture)).Append('\n');
                script.Append("$oldStart = ").Append(self.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture)).Append('\n');
            }
            script.Append(ReplaceScript);
            string arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(script.ToString()));
            if (arguments.Length > 32000) throw new IOException("The update path is too long.");
            using (Process helper = Process.Start(new ProcessStartInfo(powershell, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = system
            }))
            {
                if (helper == null) throw new IOException("The update installer did not start.");
                _handedOff = true;
            }
        }

        public void Dispose()
        {
            if (_handedOff || !SafeIo.IsLocalUnredirected(_work)) return;
            try
            {
                File.Delete(_candidate);
                Directory.Delete(_work);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static string Work(string attempt)
        {
            return Path.Combine(AppInfo.ExeDirectory, ".GlideZones-Update-" + attempt);
        }

        internal static bool Complete(string attempt)
        {
            if (!AppInfo.IsPortable || AppInfo.IsPreview ||
                attempt == null || !Rx.IsMatch(attempt, @"\A[0-9a-f]{32}\z")) return false;
            string work = Work(attempt);
            string ready = Path.Combine(work, "ready");
            string rollback = Path.Combine(work, "rolled-back");
            if (!Directory.Exists(work) || !SafeIo.IsLocalUnredirected(ready) ||
                !SafeIo.IsLocalUnredirected(rollback)) return false;
            if (File.Exists(rollback)) return true;

            string writing = ready + ".tmp";
            try
            {
                if (!SafeIo.IsLocalUnredirected(writing)) return false;
                using (var file = new FileStream(writing, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(file)) writer.Write(AppInfo.Version);
                File.Move(writing, ready);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return false;
        }

        private static string Sha256Of(string file)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        private static void AppendVariable(StringBuilder script, string name, string value)
        {
            script.Append('$').Append(name).Append(" = '");
            foreach (char c in value)
            {
                if (c == '\n' || c == '\r') throw new IOException("Invalid update path.");
                script.Append(c);
                if (c == '\'' || c == '\u2018' || c == '\u2019' || c == '\u201A' || c == '\u201B') script.Append(c);
            }
            script.Append("'\n");
        }

        private const string ReplaceScript = @"
$ErrorActionPreference = 'Stop'
$new = Join-Path $work 'new.exe'
$backup = Join-Path $work 'previous.exe'
$ready = Join-Path $work 'ready'
$directory = [IO.Path]::GetDirectoryName($target)
$child = $null
$replaced = $false
$acknowledged = $false
$previousExited = $false
try {
    $old = Get-Process -Id $oldPid -ErrorAction SilentlyContinue
    if ($old -and $old.StartTime.ToUniversalTime().Ticks -eq $oldStart -and !$old.WaitForExit(30000)) {
        throw 'Previous process is still running.'
    }
    $previousExited = $true
    foreach ($path in @($target, $new, $work, $directory)) {
        if (([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Unexpected redirected path.' }
    }
    if ((Get-FileHash -LiteralPath $new -Algorithm SHA256).Hash -ne $expected -or
        (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $oldHash) { throw 'File changed during the update.' }
    [IO.File]::Replace($new, $target, $backup)
    $replaced = $true
    $child = Start-Process -FilePath $target -WorkingDirectory $directory -ArgumentList ('--finish-update ' + $id) -PassThru
    $deadline = [DateTime]::UtcNow.AddSeconds(35)
    while (![IO.File]::Exists($ready)) {
        if ($child.HasExited -or [DateTime]::UtcNow -gt $deadline) { throw 'The updated application did not start.' }
        Start-Sleep -Milliseconds 200
    }
    if ([IO.File]::ReadAllText($ready) -ne $version) { throw 'Unexpected startup acknowledgement.' }
    $acknowledged = $true
    [IO.File]::Delete($ready)
    [IO.File]::Delete($backup)
    [IO.Directory]::Delete($work)
} catch {
    $message = $_.Exception.Message
    try {
        if ($replaced -and !$acknowledged) {
            if ($child) {
                if (!$child.HasExited) { $child.Kill() }
                if (!$child.WaitForExit(5000)) { throw 'Updated process is still running.' }
                $child.Dispose()
            }
            if ((Get-FileHash -LiteralPath $backup -Algorithm SHA256).Hash -ne $oldHash) { throw 'Backup checksum mismatch.' }
            $failed = Join-Path $work 'failed.exe'
            $retryUntil = [DateTime]::UtcNow.AddSeconds(12)
            while ($true) {
                try {
                    # Restoring the verified executable also works when Windows cannot merge optional file metadata.
                    [IO.File]::Replace($backup, $target, $failed, $true)
                    break
                } catch {
                    $cause = $_.Exception.InnerException
                    if ([DateTime]::UtcNow -ge $retryUntil -or
                        ($cause -isnot [IO.IOException] -and $cause -isnot [UnauthorizedAccessException])) { throw }
                    Start-Sleep -Milliseconds 250
                }
            }
            [IO.File]::WriteAllText((Join-Path $work 'rolled-back'), '')
            Start-Process -FilePath $target -WorkingDirectory $directory -ArgumentList ('--finish-update ' + $id)
        } elseif (!$replaced -and $previousExited -and (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -eq $oldHash) {
            Start-Process -FilePath $target -WorkingDirectory $directory
        }
    } catch { $message += ' Rollback: ' + $_.Exception.Message }
    if (([IO.File]::GetAttributes($work) -band [IO.FileAttributes]::ReparsePoint) -eq 0) {
        [IO.File]::WriteAllText((Join-Path $work 'result.log'), $message)
    }
}
";
    }
}
