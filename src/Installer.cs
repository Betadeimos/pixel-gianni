// Single-instance handling, updates and a fixed home for the exe (no admin needed):
//  - the exe copies itself to %LOCALAPPDATA%\Programs\PixelGianni and runs from there,
//    with a Start menu shortcut, so the downloaded file can live anywhere or be deleted;
//  - running a NEWER exe while Gianni is running closes the old one and takes over;
//    running the same or an older one just brings the running Gianni back.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace PixelGianni
{
    static class Installer
    {
        public const string MutexName = "PixelGianni_SingleInstance";
        public const string WakeEvent = "PixelGianni_Wake";
        public const string QuitEvent = "PixelGianni_Quit";

        public static readonly Version MyVersion = Assembly.GetExecutingAssembly().GetName().Version;
        static readonly string SelfPath = Application.ExecutablePath;

        public static string InstallDir
        {
            get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"), "PixelGianni"); }
        }
        public static string InstalledExe { get { return Path.Combine(InstallDir, "PixelGianni.exe"); } }

        static string ShortcutPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Pixel Gianni.lnk"); }
        }

        /// <summary>A build in the source folder stays where it is (for development).</summary>
        public static bool IsDevCopy
        {
            get { return File.Exists(Path.Combine(Path.GetDirectoryName(SelfPath), "build.bat")); }
        }

        public static bool RunningInstalled
        {
            get { return string.Equals(Path.GetFullPath(SelfPath), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase); }
        }

        static Version FileVersionOf(string path)
        {
            try
            {
                var fv = FileVersionInfo.GetVersionInfo(path);
                return new Version(fv.FileMajorPart, fv.FileMinorPart, fv.FileBuildPart, fv.FilePrivatePart);
            }
            catch { return new Version(0, 0); }
        }

        /// <summary>Other Pixel Gianni processes (any exe name, e.g. "PixelGianni (1)").</summary>
        static Process[] Others()
        {
            int me = Process.GetCurrentProcess().Id;
            return Array.FindAll(Process.GetProcesses(), p =>
            {
                try { return p.Id != me && p.ProcessName.StartsWith("PixelGianni", StringComparison.OrdinalIgnoreCase); }
                catch { return false; }
            });
        }

        static Version RunningVersion()
        {
            Version best = null;
            foreach (var p in Others())
            {
                Version v;
                try { v = FileVersionOf(p.MainModule.FileName); } catch { v = new Version(0, 0); }
                if (best == null || v > best) best = v;
            }
            return best;
        }

        static bool TryTake(Mutex m, int ms)
        {
            try { return m.WaitOne(ms); }
            catch (AbandonedMutexException) { return true; }    // the old copy was ended
        }

        /// <summary>Returns true if this process should run Gianni; false if it should just exit.</summary>
        public static bool Claim(Mutex mutex, string[] args)
        {
            if (!TryTake(mutex, 0))
            {
                Version other = RunningVersion();
                if (other == null || MyVersion <= other)
                {
                    using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEvent)) wake.Set();
                    return false;
                }
                // we're newer: ask the old Gianni to save and quit, then take over
                using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEvent)) quit.Set();
                if (!TryTake(mutex, 6000))
                {
                    foreach (var p in Others())        // versions before 1.2 don't listen for the quit signal
                    {
                        try { p.CloseMainWindow(); if (!p.WaitForExit(2500)) p.Kill(); p.WaitForExit(3000); } catch { }
                    }
                    if (!TryTake(mutex, 4000)) return false;
                }
            }

            if (IsDevCopy || RunningInstalled) { RefreshShortcuts(); return true; }

            // move into the fixed home (unless a newer one is already installed) and run from there
            try
            {
                if (!File.Exists(InstalledExe) || FileVersionOf(InstalledExe) < MyVersion)
                {
                    Directory.CreateDirectory(InstallDir);
                    for (int i = 0; ; i++)
                    {
                        try { File.Copy(SelfPath, InstalledExe, true); break; }
                        catch (IOException) { if (i >= 15) throw; Thread.Sleep(300); }   // old exe still closing
                    }
                }
                mutex.ReleaseMutex();
                Process.Start(new ProcessStartInfo(InstalledExe, string.Join(" ", args)) { UseShellExecute = false });
                return false;
            }
            catch
            {
                return true;     // couldn't install: just run from here
            }
        }

        /// <summary>Start menu shortcut, and keep "Start with Windows" pointing at this exe.</summary>
        static void RefreshShortcuts()
        {
            if (Cat.GetStartup()) Cat.SetStartup(true);
            if (!RunningInstalled) return;
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(t);
                object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { ShortcutPath });
                Type lt = lnk.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { SelfPath });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { InstallDir });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "Bring Gianni to your taskbar" });
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { SelfPath + ",0" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
            }
            catch { }
        }
    }
}
