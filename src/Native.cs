// Everything Cosmos Wallpaper asks of Windows itself: the desktop's wallpaper layer,
// the monitors, windows that fill a monitor, the taskbar, the power state, and each
// monitor's own wallpaper. Written for C# 5, the compiler that comes with Windows.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace CosmosWallpaper
{
    // A monitor in real pixels, whatever its scaling.
    public sealed class Monitor
    {
        public int X, Y, Width, Height;
        public string Device;

        public bool SameRect(Monitor other)
        {
            return other != null && X == other.X && Y == other.Y && Width == other.Width && Height == other.Height;
        }

        public override string ToString()
        {
            return X + "," + Y + "," + Width + "," + Height;
        }
    }

    public static class Native
    {
        delegate bool EnumProc(IntPtr h, IntPtr l);
        delegate bool MonitorProc(IntPtr m, IntPtr dc, ref RECT r, IntPtr l);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFOEX
        {
            public int Size;
            public RECT Monitor;
            public RECT Work;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
            public int BatteryLifeTime, BatteryFullLifeTime;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc f, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc f, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFOEX info);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr region, uint flags);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attribute, out int value, int size);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

        // Real pixels on every monitor, whatever the scaling.
        static void Dpi() { SetThreadDpiAwarenessContext((IntPtr)(-4)); }

        static string Text(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, 512); return s.ToString(); }
        static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }

        public static string TitleOf(IntPtr h) { return Text(h); }

        // The wallpaper layer under the desktop icons: the WorkerW window Explorer makes
        // when Progman gets message 0x052C, the one live wallpapers draw into.
        public static IntPtr FindWorker()
        {
            Dpi();
            IntPtr progman = FindWindow("Progman", null);
            if (progman == IntPtr.Zero) return IntPtr.Zero;
            IntPtr result;
            // Windows 11 24H2 and later: a WorkerW inside Progman, spawned with 0xD, 1.
            IntPtr worker = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            if (worker == IntPtr.Zero)
            {
                SendMessageTimeout(progman, 0x052C, (IntPtr)0xD, (IntPtr)1, 0, 1000, out result);
                for (int i = 0; i < 30 && worker == IntPtr.Zero; i++)
                {
                    System.Threading.Thread.Sleep(100);
                    worker = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
                }
            }
            if (worker != IntPtr.Zero) return worker;
            // Older builds: a top-level WorkerW right after the one that holds the icons.
            SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 1000, out result);
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    found = FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
                return true;
            }, IntPtr.Zero);
            return found;
        }

        // Edge windows whose title starts with the prefix, on their own or already in the layer.
        public static List<IntPtr> FindWindows(string prefix, IntPtr worker)
        {
            Dpi();
            var list = new List<IntPtr>();
            EnumProc take = delegate (IntPtr h, IntPtr l)
            {
                if (Class(h) == "Chrome_WidgetWin_1" && Text(h).StartsWith(prefix)) list.Add(h);
                return true;
            };
            EnumWindows(take, IntPtr.Zero);
            if (worker != IntPtr.Zero) EnumChildWindows(worker, take, IntPtr.Zero);
            return list;
        }

        public static List<Monitor> Monitors()
        {
            Dpi();
            var list = new List<Monitor>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate (IntPtr m, IntPtr dc, ref RECT r, IntPtr l)
            {
                var info = new MONITORINFOEX();
                info.Size = Marshal.SizeOf(typeof(MONITORINFOEX));
                GetMonitorInfo(m, ref info);
                list.Add(new Monitor { X = r.Left, Y = r.Top, Width = r.Right - r.Left, Height = r.Bottom - r.Top, Device = info.Device });
                return true;
            }, IntPtr.Zero);
            return list;
        }

        // Takes the window's frame off, makes it a child of the layer, and places it.
        public static bool Attach(IntPtr h, IntPtr worker, int x, int y, int w, int hh)
        {
            Dpi();
            // hidden while it changes, so the taskbar lets go of it
            ShowWindow(h, 0);
            long style = GetWindowLongPtr(h, -16).ToInt64();
            style &= ~(0x00C00000L | 0x00040000L | 0x00080000L | 0x00020000L | 0x00010000L | 0x80000000L | 0x20000000L | 0x01000000L);
            style |= 0x40000000L;
            SetWindowLongPtr(h, -16, (IntPtr)style);
            long ex = GetWindowLongPtr(h, -20).ToInt64();
            ex &= ~(0x00040000L | 0x00000100L | 0x00000200L | 0x00000001L | 0x00020000L);
            ex |= 0x00000080L | 0x08000000L;
            SetWindowLongPtr(h, -20, (IntPtr)ex);
            bool ok = SetParent(h, worker) != IntPtr.Zero;
            if (ok) Place(h, worker, x, y, w, hh, true);
            ShowWindow(h, 4);
            DropTab(h);
            return ok;
        }

        // Moves the window to (x, y, w, h) on the desktop, if it is not there already.
        public static void Place(IntPtr h, IntPtr worker, int x, int y, int w, int hh, bool force)
        {
            Dpi();
            RECT pr, r;
            GetWindowRect(worker, out pr);
            GetWindowRect(h, out r);
            if (!force && r.Left == x && r.Top == y && r.Right - r.Left == w && r.Bottom - r.Top == hh) return;
            SetWindowPos(h, IntPtr.Zero, x - pr.Left, y - pr.Top, w, hh, 0x0020 | 0x0010 | 0x0004);
        }

        // Hidden, Edge stops drawing; shown again, it goes on.
        public static void SetShown(IntPtr h, bool shown)
        {
            if (IsWindowVisible(h) != shown) ShowWindow(h, shown ? 4 : 0);
        }

        // True while no desktop can be seen at all: a locked screen or screen saver, or
        // presentation mode.
        public static bool IsAway()
        {
            int state;
            if (SHQueryUserNotificationState(out state) != 0) return false;
            return state == 1 || state == 4;
        }

        // True while running on battery.
        public static bool OnBattery()
        {
            SYSTEM_POWER_STATUS s;
            return GetSystemPowerStatus(out s) && s.ACLineStatus == 0;
        }

        // For each monitor, the process id of a window that fills all of it (a game, a
        // video in full screen), or 0. Windows that can't be seen don't count: hidden,
        // minimized or cloaked ones, click-through overlays, tool windows, the shell's own.
        public static int[] Covering(List<Monitor> monitors, string ownPrefix)
        {
            Dpi();
            var result = new int[monitors.Count];
            EnumWindows(delegate (IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h) || IsIconic(h)) return true;
                int cloaked;
                if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                long ex = GetWindowLongPtr(h, -20).ToInt64();
                if ((ex & 0x20L) != 0 || (ex & 0x80L) != 0) return true;
                string cls = Class(h);
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return true;
                if (Text(h).StartsWith(ownPrefix)) return true;
                RECT r;
                GetWindowRect(h, out r);
                for (int i = 0; i < monitors.Count; i++)
                {
                    Monitor m = monitors[i];
                    if (result[i] == 0 && r.Left <= m.X && r.Top <= m.Y && r.Right >= m.X + m.Width && r.Bottom >= m.Y + m.Height)
                    {
                        uint pid;
                        GetWindowThreadProcessId(h, out pid);
                        result[i] = (int)Math.Max(pid, 1);
                    }
                }
                return true;
            }, IntPtr.Zero);
            return result;
        }

        public static void Close(IntPtr h) { PostMessage(h, 0x0010, IntPtr.Zero, IntPtr.Zero); }

        public static void Repaint()
        {
            IntPtr progman = FindWindow("Progman", null);
            RedrawWindow(progman, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100);
        }

        [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList
        {
            void HrInit();
            void AddTab(IntPtr h);
            void DeleteTab(IntPtr h);
            void ActivateTab(IntPtr h);
            void SetActiveAlt(IntPtr h);
        }

        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
        class TaskbarList { }

        // Takes the window's button off the taskbar, if the taskbar made one while the
        // window was still on its own.
        public static void DropTab(IntPtr h)
        {
            try
            {
                var list = (ITaskbarList)new TaskbarList();
                list.HrInit();
                list.DeleteTab(h);
                Marshal.ReleaseComObject(list);
            }
            catch (Exception) { }
        }

        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktopWallpaper
        {
            void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorId, [MarshalAs(UnmanagedType.LPWStr)] string path);
            [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorId);
            [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
            uint GetMonitorDevicePathCount();
            RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId);
            void SetBackgroundColor(uint color);
            uint GetBackgroundColor();
            void SetPosition(int position);
        }

        [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
        class DesktopWallpaper { }

        // Sets each picture on the monitor it was cut for, filling it one to one. Windows
        // refuses pictures kept under AppData here; Pictures is fine. Call on an STA thread.
        public static int SetMonitorWallpapers(List<Monitor> monitors, List<string> paths)
        {
            Dpi();
            var wall = (IDesktopWallpaper)new DesktopWallpaper();
            int done = 0;
            try
            {
                uint count = wall.GetMonitorDevicePathCount();
                for (uint i = 0; i < count; i++)
                {
                    string id = wall.GetMonitorDevicePathAt(i);
                    RECT r;
                    try { r = wall.GetMonitorRECT(id); } catch (Exception) { continue; }
                    for (int k = 0; k < monitors.Count; k++)
                    {
                        Monitor m = monitors[k];
                        if (r.Left == m.X && r.Top == m.Y && r.Right - r.Left == m.Width && r.Bottom - r.Top == m.Height)
                        {
                            wall.SetWallpaper(id, paths[k]);
                            done++;
                        }
                    }
                }
                // FILL: a picture exactly a monitor's size shows one to one
                wall.SetPosition(4);
            }
            finally
            {
                Marshal.ReleaseComObject(wall);
            }
            return done;
        }
    }
}
