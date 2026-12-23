using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;
using Timer = System.Windows.Forms.Timer;

namespace ArctisSlim
{
    /// <summary>
    /// Tells a <see cref="GameFollower"/> which program is in front and when it ends. Windows reports both, so nothing runs in between.
    /// It only reads the name of the program's file: no access to its memory, no hook inside it.
    /// </summary>
    sealed class GameWatch : IDisposable
    {
        readonly GameFollower follower; readonly Action<Action> onUi; readonly Hook proc; IntPtr hook;
        readonly HashSet<int> watched = new HashSet<int>(); readonly List<int> byHand = new List<int>();
        readonly Timer slow = new Timer { Interval = 10000 };   // only for a program Windows does not let this app wait for

        public GameWatch(GameFollower follower, Action<Action> onUi)
        {
            this.follower = follower; this.onUi = onUi; slow.Tick += delegate { Look(); };
            proc = delegate(IntPtr h, uint e, IntPtr window, int o, int c, uint t, uint ms) { Front(window); };
            hook = SetWinEventHook(3, 3, IntPtr.Zero, proc, 0, 0, 2);   // EVENT_SYSTEM_FOREGROUND, delivered here, not for this app itself
            Front(GetForegroundWindow());
        }

        void Front(IntPtr window)
        {
            int id; if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out id) == 0 || id == Process.GetCurrentProcess().Id) return;
            if (follower.Front(id, ProgramOf(id)) && watched.Add(id)) WaitForEnd(id);
        }

        void WaitForEnd(int id)
        {
            var h = OpenProcess(0x100000, false, id);   // the right to wait, nothing else
            if (h.IsInvalid) { h.Dispose(); byHand.Add(id); slow.Start(); return; }
            var done = new ManualResetEvent(false); done.SafeWaitHandle.Dispose(); done.SafeWaitHandle = h;
            ThreadPool.RegisterWaitForSingleObject(done, delegate { done.Dispose(); onUi(delegate { Gone(id); }); }, null, Timeout.Infinite, true);
        }

        void Look()
        {
            foreach (int id in byHand.ToArray()) try { using (Process.GetProcessById(id)) { } } catch (ArgumentException) { byHand.Remove(id); Gone(id); }
            if (byHand.Count == 0) slow.Stop();
        }

        void Gone(int id) { watched.Remove(id); follower.Ended(id); }

        /// <summary>The file name of a running program, such as "cs2.exe", or null.</summary>
        public static string ProgramOf(int id)
        {
            using (var h = OpenProcess(0x1000, false, id))   // PROCESS_QUERY_LIMITED_INFORMATION
            {
                var s = new StringBuilder(1024); int n = s.Capacity;
                if (!h.IsInvalid && QueryFullProcessImageName(h, 0, s, ref n)) return Path.GetFileName(s.ToString());
            }
            try { using (var p = Process.GetProcessById(id)) return p.ProcessName + ".exe"; } catch (ArgumentException) { return null; } catch (InvalidOperationException) { return null; }
        }

        /// <summary>Programs that have a window now, by file name, with the title of the window.</summary>
        public static SortedDictionary<string, string> Running()
        {
            var r = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase); int me = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    string title; try { title = p.Id == me ? "" : p.MainWindowTitle; } catch (InvalidOperationException) { continue; }
                    if (title.Length == 0) continue;
                    string n = ProgramOf(p.Id); if (n != null && Array.IndexOf(Shells, n.ToLowerInvariant()) < 0) r[n] = title;
                }
            return r;
        }
        static readonly string[] Shells = { "explorer.exe", "applicationframehost.exe", "textinputhost.exe", "systemsettings.exe", "shellexperiencehost.exe" };

        public void Dispose() { if (hook != IntPtr.Zero) UnhookWinEvent(hook); hook = IntPtr.Zero; slow.Dispose(); }

        delegate void Hook(IntPtr hook, uint e, IntPtr window, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr module, Hook proc, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("kernel32.dll")] static extern SafeWaitHandle OpenProcess(uint access, bool inherit, int process);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(SafeWaitHandle process, int flags, StringBuilder name, ref int size);
    }
}
