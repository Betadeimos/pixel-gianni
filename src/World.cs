// Finds the open windows Gianni can walk and sit on (the visible part of each window's top edge).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace PixelGianni
{
    /// <summary>A walkable, visible stretch of a window's top edge.</summary>
    class Platform
    {
        public IntPtr Hwnd;
        public int Y, L, R;              // screen px at snapshot time
        public int WinLeft, WinTop;      // window position at snapshot time, to follow moves between refreshes
    }

    static class WinApi
    {
        public delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out Native.RECT r, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

        [StructLayout(LayoutKind.Sequential)] public struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO li);

        /// <summary>Visible window bounds (without the invisible resize border Windows 10 adds).</summary>
        public static bool GetFrame(IntPtr h, out Rectangle r)
        {
            Native.RECT rc;
            bool ok;
            try { ok = DwmGetWindowAttribute(h, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out rc, Marshal.SizeOf(typeof(Native.RECT))) == 0; }
            catch { ok = false; rc = new Native.RECT(); }
            if (!ok && !Native.GetWindowRect(h, out rc)) { r = Rectangle.Empty; return false; }
            r = Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom);
            return r.Width > 0 && r.Height > 0;
        }

        public static bool IsCloaked(IntPtr h)
        {
            try { int v; return DwmGetWindowAttribute(h, 14 /* DWMWA_CLOAKED */, out v, 4) == 0 && v != 0; }
            catch { return false; }
        }

        /// <summary>True if the window can still carry the cat.</summary>
        public static bool Usable(IntPtr h)
        {
            return IsWindow(h) && IsWindowVisible(h) && !IsIconic(h) && !IsZoomed(h) && !IsCloaked(h);
        }
    }

    class World
    {
        public readonly List<Platform> Plats = new List<Platform>();
        readonly uint ownPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        readonly StringBuilder sb = new StringBuilder(64);

        struct Win { public IntPtr H; public Rectangle R; public bool Candidate; }

        /// <param name="minLen">shortest usable segment</param>
        /// <param name="headroom">minimum space above a window top (cat must fit on screen)</param>
        public void Refresh(Rectangle mon, int floorY, int minLen, int headroom)
        {
            var wins = new List<Win>();
            WinApi.EnumWindows((h, l) =>
            {
                if (!WinApi.IsWindowVisible(h) || WinApi.IsIconic(h)) return true;
                uint pid;
                WinApi.GetWindowThreadProcessId(h, out pid);
                if (pid == ownPid) return true;
                if (WinApi.IsCloaked(h)) return true;                       // hidden apps / other virtual desktops
                sb.Length = 0;
                WinApi.GetClassName(h, sb, 64);
                string cls = sb.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return true;
                Rectangle r;
                if (!WinApi.GetFrame(h, out r)) return true;
                int ex = WinApi.GetWindowLong(h, -20);
                bool tool = (ex & 0x80) != 0;
                var w = new Win { H = h, R = r };
                w.Candidate = !tool && WinApi.GetWindowTextLength(h) > 0 && !WinApi.IsZoomed(h) && r.Height > 80 && r.Width > 120;
                // tool windows (overlays, tooltips, popups) and click-through layers don't hide what's beneath
                if (tool || (ex & 0x20) != 0) return true;
                wins.Add(w);
                return true;
            }, IntPtr.Zero);

            Plats.Clear();
            var segs = new List<int[]>();
            for (int i = 0; i < wins.Count; i++)
            {
                var w = wins[i];
                if (!w.Candidate) continue;
                int T = w.R.Top;
                if (T < mon.Top + headroom || T > floorY - minLen / 2) continue;
                int L = Math.Max(w.R.Left, mon.Left), R = Math.Min(w.R.Right, mon.Right);
                if (R - L < minLen) continue;
                segs.Clear();
                segs.Add(new[] { L, R });
                // cut out the parts covered by windows above it in z-order
                for (int j = 0; j < i && segs.Count > 0; j++)
                {
                    var o = wins[j].R;
                    if (o.Top > T || o.Bottom <= T) continue;
                    for (int s = segs.Count - 1; s >= 0; s--)
                    {
                        int a = segs[s][0], b = segs[s][1];
                        if (o.Right <= a || o.Left >= b) continue;
                        segs.RemoveAt(s);
                        if (o.Left > a) segs.Add(new[] { a, o.Left });
                        if (o.Right < b) segs.Add(new[] { o.Right, b });
                    }
                }
                foreach (var sg in segs)
                    if (sg[1] - sg[0] >= minLen)
                        Plats.Add(new Platform { Hwnd = w.H, Y = T, L = sg[0], R = sg[1], WinLeft = w.R.Left, WinTop = T });
            }
        }

        /// <summary>The segment of window h under x, given the window's live left edge.</summary>
        public Platform Find(IntPtr h, double x, int liveLeft, out int shift)
        {
            foreach (var p in Plats)
            {
                if (p.Hwnd != h) continue;
                int sh = liveLeft - p.WinLeft;
                if (x >= p.L + sh - 1 && x <= p.R + sh + 1) { shift = sh; return p; }
            }
            shift = 0;
            return null;
        }

        /// <summary>Segment of h closest to x.</summary>
        public Platform Nearest(IntPtr h, double x)
        {
            Platform best = null;
            double bd = double.MaxValue;
            foreach (var p in Plats)
            {
                if (p.Hwnd != h) continue;
                double d = x < p.L ? p.L - x : x > p.R ? x - p.R : 0;
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        /// <summary>First platform crossed when falling from y0 to y1 at x.</summary>
        public Platform Landing(double x, double y0, double y1)
        {
            Platform best = null;
            foreach (var p in Plats)
                if (p.Y > y0 && p.Y <= y1 && x >= p.L && x <= p.R && (best == null || p.Y < best.Y)) best = p;
            return best;
        }

        /// <summary>Closest platform above (x, y) within maxRise.</summary>
        public Platform Above(double x, double y, double maxRise)
        {
            Platform best = null;
            foreach (var p in Plats)
                if (p.Y < y - 4 && y - p.Y <= maxRise && x >= p.L && x <= p.R && (best == null || p.Y > best.Y)) best = p;
            return best;
        }
    }
}
