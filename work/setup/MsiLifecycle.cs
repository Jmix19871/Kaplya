using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Collections.Generic;

internal static class MsiLifecycle {
    const string ExitEvent = @"Local\Kaplya-ToggleExit-822BB1E1";
    [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern void SHChangeNotify(uint eventId, uint flags, string item1, IntPtr item2);
    sealed class State { internal int Target; internal bool ForeignSession; internal bool OtherKaplya; internal bool Unknown; }
    static State Scan(string target, int session) {
        State state = new State();
        foreach (Process p in Process.GetProcesses()) {
            using (p) {
                bool recognized = false;
                try {
                    string name = p.ProcessName;
                    if (!(name.Equals("Kaplya", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Kaplya-", StringComparison.OrdinalIgnoreCase))) continue;
                    recognized = true;
                    if (p.HasExited) continue;
                    string path;
                    try { path = Path.GetFullPath(p.MainModule.FileName); }
                    catch { if (!p.HasExited) state.Unknown = true; continue; }
                    if (String.Equals(path, target, StringComparison.OrdinalIgnoreCase)) {
                        state.Target++;
                        if (p.SessionId != session) state.ForeignSession = true;
                    } else if (p.SessionId == session) state.OtherKaplya = true;
                } catch (InvalidOperationException) {}
                catch (System.ComponentModel.Win32Exception) { if (recognized) state.Unknown = true; }
            }
        }
        return state;
    }
    static int Stop(string target) {
        int session;
        using (Process self = Process.GetCurrentProcess()) session = self.SessionId;
        if (!Path.IsPathRooted(target) || !Path.GetFileName(target).Equals("Kaplya.exe", StringComparison.OrdinalIgnoreCase)) return 11;
        target = Path.GetFullPath(target);
        bool sent = false;
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 18000) {
            State s = Scan(target, session);
            if (s.Unknown) return 12;
            if (s.Target == 0) {
                // Refuse to remove a running session's executable while its
                // taskbar restoration marker is still pending.
                if (sent && File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "KaplyaDock", "taskbar-" + session + ".txt"))) return 16;
                return 0;
            }
            if (s.ForeignSession || s.OtherKaplya) return 13;
            if (!sent) {
                EventWaitHandle exit;
                if (EventWaitHandle.TryOpenExisting(ExitEvent, out exit)) {
                    using (exit) sent = exit.Set();
                }
            }
            Thread.Sleep(150);
        }
        // Never forcibly terminate a session or change Explorer settings.
        return 14;
    }
    static int Refresh(string shortcut) {
        if (!Path.IsPathRooted(shortcut) || !Path.GetExtension(shortcut).Equals(".lnk", StringComparison.OrdinalIgnoreCase)) return 15;
        string folder = Path.GetDirectoryName(shortcut);
        const uint pathFlag = 0x0005 | 0x2000;
        if (File.Exists(shortcut)) {
            SHChangeNotify(0x00000002, pathFlag, shortcut, IntPtr.Zero);
            SHChangeNotify(0x00002000, pathFlag, shortcut, IntPtr.Zero);
        } else SHChangeNotify(0x00000004, pathFlag, shortcut, IntPtr.Zero);
        SHChangeNotify(0x00001000, pathFlag, folder, IntPtr.Zero);
        return 0;
    }
    [STAThread] static int Main(string[] args) {
        if (args.Length != 2) return 10;
        try {
            if (args[0] == "--stop") return Stop(args[1]);
            if (args[0] == "--refresh") { int result = Refresh(args[1]); if(result==0) KaplyaShortcut.AfterSetup(args[1]); return result; }
        } catch { return 17; }
        return 10;
    }
}

