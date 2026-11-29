using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Tandem
{
    /// <summary>
    /// Makes this exe a normal Windows app for the current user, with no admin rights:
    /// a copy in %LOCALAPPDATA%\Programs\Tandem for Claude, an entry in the Start menu,
    /// and an entry in Settings > Apps that uninstalls it.
    ///
    /// Neither install nor uninstall touches Claude: open windows keep running, and the
    /// profiles, their logins and the settings in %USERPROFILE%\.tandem stay where they are.
    /// </summary>
    static class Installer
    {
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TandemForClaude";

        public static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppInfo.Title); }
        }

        public static string InstalledExe { get { return Path.Combine(Folder, AppInfo.Name + ".exe"); } }

        public static bool IsInstalled
        {
            get
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallKey))
                    return key != null && File.Exists(InstalledExe);
            }
        }

        public static bool RunningInstalled { get { return SamePath(Application.ExecutablePath, InstalledExe); } }

        /// <summary>The exe new shortcuts should open: the installed app when there is one.</summary>
        public static string ShortcutTarget { get { return File.Exists(InstalledExe) ? InstalledExe : Application.ExecutablePath; } }

        /// <summary>Installs this copy, or updates an installed one to it. Returns how many shortcuts now open the app.</summary>
        public static int Install()
        {
            Directory.CreateDirectory(Folder);
            if (!RunningInstalled) CopyOver(Application.ExecutablePath, InstalledExe);

            Shortcuts.CreateForApp(Environment.SpecialFolder.Programs);
            int moved = 0;
            foreach (string lnk in TandemShortcuts())
                if (Shortcuts.Retarget(lnk, InstalledExe)) moved++;

            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                string exe = "\"" + InstalledExe + "\"";
                key.SetValue("DisplayName", AppInfo.Title);
                key.SetValue("DisplayVersion", AppInfo.Version);
                key.SetValue("Publisher", AppInfo.Title + " (unofficial, open source)");
                key.SetValue("Comments", AppInfo.Tagline);
                key.SetValue("DisplayIcon", InstalledExe + ",0");
                key.SetValue("InstallLocation", Folder);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                key.SetValue("UninstallString", exe + " --uninstall");
                key.SetValue("QuietUninstallString", exe + " --uninstall --quiet");
                if (AppInfo.Website != "") key.SetValue("URLInfoAbout", AppInfo.Website);
                key.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(InstalledExe).Length / 1024), RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            return moved;
        }

        /// <summary>Removes the app, its shortcuts and its Settings > Apps entry. Asks first unless quiet.</summary>
        public static bool Uninstall(bool quiet)
        {
            if (!quiet)
            {
                DialogResult answer = MessageBox.Show(
                    "Uninstall " + AppInfo.Title + "?\n\n"
                    + "Open Claude windows keep running. Your profiles, their logins and Tandem's settings stay on this PC ("
                    + Store.Folder + "), so installing again brings everything back.",
                    AppInfo.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return false;
            }

            foreach (string lnk in TandemShortcuts())
                if (SamePath(Shortcuts.TargetOf(lnk), InstalledExe)) File.Delete(lnk);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);

            if (!RunningInstalled)
            {
                if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
                return true;
            }
            // A running exe cannot delete itself: a hidden helper removes the folder once this process has exited.
            var info = new ProcessStartInfo("cmd.exe",
                "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + Folder + "\"");
            info.CreateNoWindow = true;
            info.UseShellExecute = false;
            info.WorkingDirectory = Path.GetTempPath();
            Process.Start(info);
            return true;
        }

        /// <summary>Shortcuts in the usual places that open some copy of this app.</summary>
        static List<string> TandemShortcuts()
        {
            var found = new List<string>();
            string exeName = AppInfo.Name + ".exe";
            foreach (Environment.SpecialFolder folder in new[] {
                Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Programs, Environment.SpecialFolder.Startup })
            {
                string dir = Environment.GetFolderPath(folder);
                if (!Directory.Exists(dir)) continue;
                foreach (string lnk in Directory.GetFiles(dir, "*.lnk"))
                {
                    string target = Shortcuts.TargetOf(lnk);
                    if (target != null && string.Equals(Path.GetFileName(target), exeName, StringComparison.OrdinalIgnoreCase))
                        found.Add(lnk);
                }
            }
            return found;
        }

        /// <summary>Copies the exe into place. An installed copy that is still open cannot be overwritten, but it can be renamed.</summary>
        static void CopyOver(string source, string dest)
        {
            try { File.Copy(source, dest, true); }
            catch (IOException)
            {
                string old = dest + ".old";
                try { if (File.Exists(old)) File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                if (File.Exists(old)) old = dest + "." + DateTime.Now.Ticks + ".old";
                File.Move(dest, old);
                File.Copy(source, dest, true);
            }
            foreach (string stale in Directory.GetFiles(Path.GetDirectoryName(dest), "*.old"))
                try { File.Delete(stale); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch (ArgumentException) { return false; }
        }
    }
}
