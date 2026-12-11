// Pixel Gianni - a little tabby cat that lives on your Windows taskbar.
// Build with build.bat (uses the C# compiler that ships with .NET Framework 4.x).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PixelGianni
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; public POINT(int x, int y) { this.x = x; this.y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr v);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
    }

    /// <summary>Borderless, click-through-where-transparent, never-activating, always-on-top window.</summary>
    class LayeredWindow : Form
    {
        public LayeredWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Text = "Pixel Gianni";
            Location = new Point(-2000, -2000);
            Size = new Size(1, 1);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE
                cp.ExStyle |= 0x80000 | 0x80 | 0x8 | 0x08000000;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void WndProc(ref Message m)
        {
            const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
            if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; }
            base.WndProc(ref m);
        }

        public void Present(Bitmap bmp, int x, int y, byte alpha)
        {
            if (!IsHandleCreated) return;
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Native.SelectObject(memDc, hBmp);
            try
            {
                Native.SIZE size = new Native.SIZE(bmp.Width, bmp.Height);
                Native.POINT src = new Native.POINT(0, 0);
                Native.POINT dst = new Native.POINT(x, y);
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                blend.BlendOp = 0; blend.BlendFlags = 0; blend.SourceConstantAlpha = alpha; blend.AlphaFormat = 1;
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
            }
            finally
            {
                Native.SelectObject(memDc, old);
                Native.DeleteObject(hBmp);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public void KeepOnTop()
        {
            if (IsHandleCreated) Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }
    }

    enum Posture { Stand, Sit, Lie, Sleep }

    class Particle
    {
        public int Kind;          // 0 heart, 1 Z, 2 speech bubble, 3 "!" mark, 4 fish bubble, 5 "nom"
        public string Text;
        public double X, Y, VX, VY, Age, Life;
    }

    partial class Cat
    {
        // ---- sprite atlas layout (assets/atlas.png: 24 rows x 4 frames of 256px, paws at y=248) ----
        const int CELL = 256, BASE = 248, NROWS = 25;
        const int R_LOAF = 0, R_WALK = 1, R_RUN = 2, R_SIT = 3, R_SLEEP = 4, R_JUMP = 5, R_GROOM = 6, R_STRETCH = 7,
                  R_TURN = 8, R_SITIDLE = 9, R_KNEAD = 10, R_SWAT = 11, R_YAWN = 12, R_BELLY = 13, R_SIDESLEEP = 14, R_HELD = 15,
                  R_WALK8A = 16, R_WALK8B = 17, R_REACH = 18, R_LEDGE = 19, R_FALL = 20, R_EAT = 21, R_LOOKUP = 22, R_MEOW = 23, R_CLIMB = 24;
        // rows drawn as laid out in the sheet (no per-frame paw alignment)
        static bool KeepLayout(int r) { return r == R_HELD || r == R_LEDGE || r == R_FALL; }
        // head height above the paws, in atlas px (for hearts, Zzz and bubbles)
        static readonly double[] HeadAbove = { 125, 150, 140, 165, 115, 145, 175, 130,
                                               125, 175, 115, 140, 175, 100, 70, 150,
                                               150, 150, 175, 120, 160, 115, 185, 175, 190 };

        // ---- settings ----
        const double DefaultScale = 0.47;
        double scale = DefaultScale;
        bool followMode, hideFullscreen = true;

        // per-animation size multiplier on top of the atlas, and how far the paws sink
        // into the taskbar (px at default size). Tunable live in debug mode.
        // sizes are baked into the atlas (tools/extract_frames.py); RowMul is fine tuning on top
        // tuned by the user in debug mode (2026-12-11)
        static readonly double[] DefaultRowMul = { 1.00, 1.02, 1.00, 1.00, 1.00, 1.00, 1.00, 1.00,
                                                   1.03, 1.00, 1.02, 0.98, 1.00, 1.05, 1.22, 1.12,
                                                   1.01, 1.04, 1.10, 1.11, 1.14, 1.00, 1.03, 1.02, 1.13 };
        static readonly double[] DefaultRowSink = { 4, 2, 2, 3, 4, 3, 6, 4,
                                                    4, 3, 4, 3, 3, 4, 4, 0,
                                                    2, 2, 3, 0, 0, 3, 3, 3, 0 };
        public static readonly string[] RowNames = { "Loaf (lying, blink)", "Walk (old 4 frames)", "Run", "Stand -> Sit", "Lie down -> Sleep",
                                                     "Jump", "Groom", "Stretch",
                                                     "Turn around (lying)", "Sitting idle", "Kneading", "Paw swat", "Yawn", "Belly up",
                                                     "Sleeping on side", "Held up",
                                                     "Walk 1-4", "Walk 5-8", "Reach up / climb", "Ledge pull-up", "Falling", "Eating",
                                                     "Looking up", "Meowing", "Climbing (upright)" };
        public double[] RowMul = (double[])DefaultRowMul.Clone();
        public double[] RowSink = (double[])DefaultRowSink.Clone();
        int FW, FS, FH, ftop;   // scaled frame bitmap width, cell height, bitmap height (with headroom), headroom
        int anchorY;  // paw line inside a scaled frame bitmap

        // ---- debug / tuning mode ----
        public bool Debug;
        public int DbgRow = R_SIT, DbgFrame = 3;
        public bool DbgPlay = true;
        public double[] DbgFps = { 5, 7, 11, 5, 4, 5, 5, 4, 6, 3, 5.5, 10, 5, 3, 1.2, 2.5, 14, 14, 4, 5, 7, 5, 1.5, 6, 4 };   // preview speed per animation
        double dbgNext;
        DebugPanel dbgPanel;

        // ---- windows / ui ----
        public readonly LayeredWindow Win = new LayeredWindow();
        readonly LayeredWindow ballWin = new LayeredWindow();
        NotifyIcon tray;
        ContextMenuStrip menu;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = Stopwatch.StartNew();

        Bitmap[] srcFrames = new Bitmap[NROWS * 4];
        Bitmap[,] frames;
        int[] footY = new int[NROWS * 4];   // per scaled frame: bottom edge of the lowest solid pixel row
        int[] topY = new int[NROWS * 4];    // per scaled frame: highest solid pixel row
        int[] rightX = new int[NROWS * 4];  // per scaled frame: right edge of the solid pixels (wall contact when climbing)
        Bitmap canvas, ballCanvas, ballSmall;
        int S, W, H, padX, padTop, B;
        double k;   // size factor, 1.0 at default size
        readonly Dictionary<int, Font> fonts = new Dictionary<int, Font>();

        // ---- world ----
        Rectangle mon;
        int floorY;
        double minX, maxX;

        // ---- cat state ----
        double x, y, vx, vy;
        bool airborne, dragging;
        int row = R_SIT, frame, facing = 1, wiggle, lastDir;
        Posture posture = Posture.Stand;
        double time, dt, curSpeed, walkPhase, sleepiness = 0.15;
        readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
        readonly Random rnd = new Random();
        readonly List<Particle> parts = new List<Particle>();
        int curWX, curWY;
        string lastKey;

        // ---- mouse ----
        Point lastCursor;
        double cursorVX, cursorVY, mouseActivity, mouseIdle, petDist, petIdle = 99, lastPetHeart;
        bool petted, playing, chasing, mouseDownL;
        double nextChaseOk = 20, nextNoticeOk = 10;
        Point downPt;
        readonly List<double> clicks = new List<double>();

        // ---- yarn ball ----
        bool ballActive;
        double bx, by, bvx, bvy, bangle, balpha, ballIdleSince;
        string lastBallKey;

        // ---- system ----
        double nextSys;
        bool hidden;

        public Cat()
        {
            LoadSettings();
            LoadMemory();
            LoadAtlas();
            Rebuild();
            UpdateFloor();

            Win.MouseDown += OnMouseDown;
            Win.MouseUp += OnMouseUp;
            Win.Cursor = Cursors.Hand;
            ballWin.Cursor = Cursors.Hand;
            ballWin.MouseDown += delegate { KickBallByUser(); };
            InitBowl();

            BuildMenu();

            // entrance: drop in from above
            x = minX + rnd.NextDouble() * (maxX - minX);
            y = floorY - 320 * k;
            airborne = true;
            groundY = floorY;
            world.Refresh(mon, floorY, (int)(S * 0.8), (int)(S * 0.9));
            lastCursor = Cursor.Position;
            stack.Push(Entrance());

            Application.ApplicationExit += delegate { SaveMemory(); };
            SystemEvents.SessionEnding += delegate { SaveMemory(); };

            timer.Interval = 15;
            timer.Tick += delegate { Tick(); };
            timer.Start();
        }

        // =====================================================================
        //  Assets
        // =====================================================================
        void LoadAtlas()
        {
            Bitmap atlas;
            var st = typeof(Cat).Assembly.GetManifestResourceStream("atlas.png");
            if (st != null) atlas = new Bitmap(st);
            else atlas = new Bitmap(System.IO.Path.Combine(Application.StartupPath, @"assets\atlas.png"));
            int rows = Math.Min(NROWS, atlas.Height / CELL);
            for (int r = 0; r < NROWS; r++)
                for (int c = 0; c < 4; c++)
                    if (r >= rows) srcFrames[r * 4 + c] = new Bitmap(CELL, CELL, PixelFormat.Format32bppArgb);
                    else
                    srcFrames[r * 4 + c] = atlas.Clone(new Rectangle(c * CELL, r * CELL, CELL, CELL), PixelFormat.Format32bppArgb);
            atlas.Dispose();
        }

        /// <summary>Bottom edge of the lowest row holding a mostly-opaque pixel, so the paws
        /// (not the soft anti-aliased fringe under them) sit exactly on the taskbar.</summary>
        static int FindFoot(Bitmap bmp)
        {
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var px = new byte[data.Stride * bmp.Height];
                Marshal.Copy(data.Scan0, px, 0, px.Length);
                for (int yy = bmp.Height - 1; yy >= 0; yy--)
                    for (int xx = 0; xx < bmp.Width; xx++)
                        if (px[yy * data.Stride + xx * 4 + 3] >= 150) return yy + 1;
                return bmp.Height;
            }
            finally { bmp.UnlockBits(data); }
        }

        double MulFor(int i)
        {
            int r = i / 4, f = i % 4;
            double m = RowMul[r];
            return m;
        }

        int SinkPx(int r) { return (int)Math.Round(RowSink[r] * S / (CELL * DefaultScale)); }

        static void Extents(Bitmap bmp, out int top, out int right)
        {
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            top = bmp.Height; right = 0;
            try
            {
                var px = new byte[data.Stride * bmp.Height];
                Marshal.Copy(data.Scan0, px, 0, px.Length);
                for (int yy = 0; yy < bmp.Height; yy++)
                    for (int xx = 0; xx < bmp.Width; xx++)
                        if (px[yy * data.Stride + xx * 4 + 3] >= 150)
                        {
                            if (yy < top) top = yy;
                            if (xx + 1 > right) right = xx + 1;
                        }
            }
            finally { bmp.UnlockBits(data); }
        }

        public void Rebuild()
        {
            S = (int)Math.Round(224 * scale);          // cat size unit
            k = S / 123.0;
            FS = (int)Math.Round(CELL * scale);        // one atlas cell at this size
            ftop = (int)Math.Round(FS * 0.4);          // headroom so per-animation sizes up to ~1.4x never clip
            FH = ftop + FS;                            // frame bitmap height
            FW = (int)Math.Round(FS * 1.4);            // frame bitmap width (also room to grow sideways)
            anchorY = ftop + (int)Math.Round(FS * (double)BASE / CELL);
            padX = (int)Math.Round(S * 0.08);
            padTop = (int)Math.Round(S * 0.5);
            W = FW + 2 * padX;
            H = padTop + FH;
            B = Math.Max(12, (int)Math.Round(S * 0.17));

            if (frames != null) foreach (var f in frames) f.Dispose();
            frames = new Bitmap[2, NROWS * 4];
            using (var ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                for (int i = 0; i < NROWS * 4; i++)
                {
                    var bmp = new Bitmap(FW, FH, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.CompositingQuality = CompositingQuality.HighQuality;
                        // scale about the feet: cell (centre, BASE) -> bitmap (centre, S*BASE/CELL)
                        double m = MulFor(i), f = scale * m;
                        float x0 = (float)(FW / 2.0 - CELL / 2.0 * f), y0 = (float)(anchorY - BASE * f);
                        float sz = (float)(CELL * f);
                        var dest = new[] { new PointF(x0, y0), new PointF(x0 + sz, y0), new PointF(x0, y0 + sz) };
                        g.DrawImage(srcFrames[i], dest, new RectangleF(0, 0, CELL, CELL), GraphicsUnit.Pixel, ia);
                    }
                    frames[0, i] = bmp;
                    footY[i] = KeepLayout(i / 4) ? anchorY : FindFoot(bmp);
                    Extents(bmp, out topY[i], out rightX[i]);
                    var flip = (Bitmap)bmp.Clone();
                    flip.RotateFlip(RotateFlipType.RotateNoneFlipX);
                    frames[1, i] = flip;
                }
            }
            // ledge pull-up: the window edge is where the cat lies in the last frame
            int ledge = FindFoot(frames[0, R_LEDGE * 4 + 3]);
            for (int f = 0; f < 4; f++) footY[R_LEDGE * 4 + f] = ledge;
            if (canvas != null) canvas.Dispose();
            canvas = new Bitmap(W, H, PixelFormat.Format32bppArgb);
            if (ballCanvas != null) ballCanvas.Dispose();
            ballCanvas = new Bitmap(B + 4, B + 4, PixelFormat.Format32bppArgb);
            if (ballSmall == null) ballSmall = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
            foreach (var f in fonts.Values) f.Dispose();
            fonts.Clear();
            lastKey = null; lastBallKey = null;
        }

        // =====================================================================
        //  Main loop
        // =====================================================================
        void Tick()
        {
            if (!Win.IsHandleCreated) return;
            double now = clock.Elapsed.TotalSeconds;
            dt = Math.Min(0.05, Math.Max(0.001, now - time));
            time = now;

            if (time >= nextSys)
            {
                nextSys = time + 1.0; UpdateFloor(); CheckFullscreen(); Win.KeepOnTop();
                if (ballActive) ballWin.KeepOnTop();
                if (bowlShown) bowlWin.KeepOnTop();
            }

            if (Debug) { DebugTick(); return; }

            RefreshWorld();
            UpdateMouse();
            UpdateUser();
            UpdateNeeds();

            if (dragging)
            {
                Point c = Cursor.Position;
                surf = IntPtr.Zero;
                x = Math.Max(scrMinX, Math.Min(scrMaxX, c.X));
                y = Math.Min(floorY, c.Y + S * 0.8);
                if ((Control.MouseButtons & MouseButtons.Left) == 0) Release();
            }
            else if (airborne) Fly();
            else if (!climbing) UpdateSurface();

            RunBehaviour();
            UpdateBall();
            UpdateBowl();
            UpdateParticles();
            Render();
            RenderBall();
        }

        void RunBehaviour()
        {
            for (int guard = 0; guard < 64; guard++)
            {
                if (stack.Count == 0) stack.Push(ChooseBehaviour());
                var top = stack.Peek();
                if (top.MoveNext())
                {
                    var sub = top.Current as IEnumerator;
                    if (sub != null) { stack.Push(sub); continue; }
                    return;
                }
                stack.Pop();
            }
        }

        void Interrupt(IEnumerator b)
        {
            stack.Clear();
            wiggle = 0;
            if (playing) ballIdleSince = time;
            petted = playing = chasing = eating = seeking = hurry = false;
            bobY = 0;
            if (climbing) { climbing = false; if (!dragging) Launch(0, 0); }
            stack.Push(b);
            if (airborne && !dragging) stack.Push(WaitLanded());
        }

        // =====================================================================
        //  Environment
        // =====================================================================
        void UpdateFloor()
        {
            IntPtr trayWnd = Native.FindWindow("Shell_TrayWnd", null);
            Screen scr = trayWnd != IntPtr.Zero ? Screen.FromHandle(trayWnd) : Screen.PrimaryScreen;
            mon = scr.Bounds;
            int newFloor = scr.WorkingArea.Bottom;
            Native.RECT r;
            if (trayWnd != IntPtr.Zero && Native.GetWindowRect(trayWnd, out r))
            {
                bool horizontal = (r.Right - r.Left) > (r.Bottom - r.Top);
                bool atBottom = r.Top > mon.Top + mon.Height / 2;
                if (horizontal && atBottom) newFloor = Math.Min(r.Top, mon.Bottom);
            }
            floorY = newFloor;
            tbMinX = scr.WorkingArea.Left + S * 0.42;
            tbMaxX = scr.WorkingArea.Right - S * 0.42;
            scrMinX = mon.Left + S * 0.42;
            scrMaxX = mon.Right - S * 0.42;
            if (surf == IntPtr.Zero) { minX = tbMinX; maxX = tbMaxX; }
        }

        void CheckFullscreen()
        {
            bool fs = false;
            int st;
            // Windows' own "busy" flag (2) is unreliable: overlays (NVIDIA, text input host) and shell
            // flyouts set it with nothing fullscreen. Only trust exclusive D3D (3) and presentation
            // mode (4); otherwise check that the real foreground app covers Gianni's whole monitor.
            try
            {
                if (hideFullscreen)
                    fs = (Native.SHQueryUserNotificationState(out st) == 0 && (st == 3 || st == 4)) || ForegroundCoversMonitor();
            }
            catch { }
            if (fs == hidden) return;
            hidden = fs;
            Native.ShowWindow(Win.Handle, fs ? 0 : 4);
            if (ballActive && ballWin.IsHandleCreated) Native.ShowWindow(ballWin.Handle, fs ? 0 : 4);
            if (bowlShown && bowlWin.IsHandleCreated) Native.ShowWindow(bowlWin.Handle, fs ? 0 : 4);
            lastKey = null; lastBallKey = null; lastBowlKey = null;
        }

        static readonly string[] ShellClasses = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
            "ApplicationManager_DesktopShellWindow", "Windows.UI.Core.CoreWindow", "CEF-OSC-WIDGET" };

        bool ForegroundCoversMonitor()
        {
            IntPtr h = WinApi.GetForegroundWindow();
            if (h == IntPtr.Zero || !WinApi.IsWindowVisible(h) || WinApi.IsIconic(h)) return false;
            uint pid;
            WinApi.GetWindowThreadProcessId(h, out pid);
            if (pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return false;
            var sb = new System.Text.StringBuilder(128);
            WinApi.GetClassName(h, sb, 128);
            if (Array.IndexOf(ShellClasses, sb.ToString()) >= 0) return false;
            int ex = WinApi.GetWindowLong(h, -20);
            if ((ex & 0x80) != 0 || (ex & 0x20) != 0) return false;      // tool or click-through overlay
            Rectangle r;
            if (!WinApi.GetFrame(h, out r)) return false;
            return r.Left <= mon.Left && r.Top <= mon.Top && r.Right >= mon.Right && r.Bottom >= mon.Bottom;
        }

        double G() { return 2400 * k; }
        double Clamp(double v) { return Math.Max(minX, Math.Min(maxX, v)); }
        double Rand(double a, double b) { return a + rnd.NextDouble() * (b - a); }
        double RandX() { return Rand(minX, maxX); }
        void SetPose(int r, int f) { row = r; frame = f; }
        void FaceCursor() { facing = Cursor.Position.X >= x ? 1 : -1; }

        // =====================================================================
        //  Mouse: petting, chasing triggers, click & drag
        // =====================================================================
        void UpdateMouse()
        {
            Point c = Cursor.Position;
            double dx = c.X - lastCursor.X, dy = c.Y - lastCursor.Y;
            lastCursor = c;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            cursorMovedThisTick = dist > 0.5;
            cursorVX += (dx / dt - cursorVX) * 0.35;
            cursorVY += (dy / dt - cursorVY) * 0.35;
            mouseActivity = mouseActivity * Math.Exp(-dt * 1.2) + dist;
            mouseIdle = dist > 0.5 ? 0 : mouseIdle + dt;

            // petting = moving the cursor over the cat without pressing buttons
            bool over = !dragging && !hidden && Control.MouseButtons == MouseButtons.None && OverCat(c);
            if (over && dist > 0.5) { petDist += dist; petIdle = 0; }
            else
            {
                petIdle += dt;
                if (!over) petDist = Math.Max(0, petDist - 300 * k * dt);
            }
            if (petDist > 320 * k && !dragging && !airborne)
            {
                if (posture == Posture.Sleep)
                {
                    if (time - lastPetHeart > 0.9) { lastPetHeart = time; Heart(); social = Clamp01(social + 0.02); }
                }
                else if (!petted) Interrupt(Petted());
            }

            if (hidden || Busy || followMode || posture == Posture.Sleep) return;

            // cursor wandering near the floor close to the cat: it notices and pounces
            if (time > nextNoticeOk && dist > 2 && c.Y < groundY && c.Y > groundY - 170 * k && Math.Abs(c.X - x) < 380 * k
                && !OverCat(c))
            {
                nextNoticeOk = time + 25;
                if (rnd.NextDouble() < 0.5) { Interrupt(Chase(Rand(4, 8))); return; }
            }
            // lots of mouse movement: sometimes the cat gets excited and chases it
            if (time > nextChaseOk && mouseActivity > 2600)
            {
                nextChaseOk = time + 45;
                if (rnd.NextDouble() < 0.3) Interrupt(Chase(Rand(6, 12)));
            }
        }

        bool OverCat(Point c)
        {
            int lx = c.X - curWX - padX - wiggle, ly = c.Y - curWY - padTop;
            if (lx < 0 || ly < 0 || lx >= FW || ly >= FH) return false;
            return frames[facing > 0 ? 0 : 1, row * 4 + frame].GetPixel(lx, ly).A > 40;
        }

        void OnMouseDown(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !Debug) { mouseDownL = true; downPt = Cursor.Position; }
        }

        void OnMouseUp(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                bool wasDown = mouseDownL;
                mouseDownL = false;
                if (dragging) Release();
                else if (wasDown) OnClick();
            }
            else if (e.Button == MouseButtons.Right)
            {
                Native.SetForegroundWindow(Win.Handle);
                menu.Show(Cursor.Position);
            }
        }

        void CheckDragStart()
        {
            if (!mouseDownL || dragging) return;
            if ((Control.MouseButtons & MouseButtons.Left) == 0) { mouseDownL = false; return; }
            Point c = Cursor.Position;
            if (Math.Abs(c.X - downPt.X) + Math.Abs(c.Y - downPt.Y) > 6)
            {
                Log("drag");
                dragging = true;
                airborne = false;
                surf = IntPtr.Zero;
                vx = vy = 0;
                Interrupt(Dragged());
            }
        }

        void Release()
        {
            dragging = false;
            mouseDownL = false;
            Launch(Math.Max(-1600 * k, Math.Min(1600 * k, cursorVX)), Math.Max(-1600 * k, Math.Min(1600 * k, cursorVY)));
        }

        void OnClick()
        {
            clicks.Add(time);
            clicks.RemoveAll(t => time - t > 2.5);
            if (posture == Posture.Sleep)
            {
                // heavy sleeper: usually sleeps through a click or two
                if (clicks.Count >= 3 || rnd.NextDouble() > Personality.HeavySleeper) { clicks.Clear(); Interrupt(WakeStartled()); }
                else { Zzz(); if (rnd.NextDouble() < 0.4) Heart(); }
                return;
            }
            if (clicks.Count >= 4) { clicks.Clear(); Interrupt(Annoyed()); return; }
            social = Clamp01(social + 0.04);
            if (hunger > 0.6) { Interrupt(AskForFood()); return; }
            switch (rnd.Next(4))
            {
                case 0: Interrupt(StartleHop()); break;
                case 1: Interrupt(Love()); break;
                default: Interrupt(MeowAt()); break;
            }
        }

        // =====================================================================
        //  Behaviour building blocks (coroutines: yield null = wait one tick)
        // =====================================================================
        IEnumerator Wait(double s)
        {
            double end = time + s;
            while (time < end) yield return null;
        }

        IEnumerator Hold(int r, int f, double s)
        {
            double end = time + s;
            while (time < end) { SetPose(r, f); yield return null; }
        }

        IEnumerator Play(int r, int[] seq, double fps)
        {
            foreach (int f in seq)
            {
                SetPose(r, f);
                double end = time + 1.0 / fps;
                while (time < end) yield return null;
            }
        }

        IEnumerator ToStand()
        {
            switch (posture)
            {
                case Posture.Sit: yield return Play(R_SIT, new[] { 3, 2, 1, 0 }, 9); break;
                case Posture.Lie: yield return Play(R_SLEEP, new[] { 1, 0 }, 7); break;
                case Posture.Sleep: yield return Play(R_SLEEP, new[] { 2, 1, 0 }, 5); break;
            }
            posture = Posture.Stand;
            SetPose(R_SIT, 0);
        }

        IEnumerator ToSit()
        {
            if (posture == Posture.Sit) { SetPose(R_SIT, 3); yield break; }
            if (posture != Posture.Stand) yield return ToStand();
            yield return Play(R_SIT, new[] { 0, 1, 2, 3 }, 8);
            posture = Posture.Sit;
        }

        IEnumerator ToLie()
        {
            if (posture == Posture.Lie) { SetPose(R_LOAF, 0); yield break; }
            if (posture == Posture.Sleep)
            {
                yield return Play(R_SLEEP, new[] { 2, 1 }, 3);
            }
            else
            {
                if (posture != Posture.Stand) yield return ToStand();
                yield return Play(R_SLEEP, new[] { 0, 1 }, 5);
            }
            posture = Posture.Lie;
            SetPose(R_LOAF, 0);
        }

        IEnumerator ToSleep()
        {
            if (posture == Posture.Sleep) yield break;
            if (posture != Posture.Lie) yield return ToLie();
            yield return Play(R_SLEEP, new[] { 1, 2 }, 2.2);
            posture = Posture.Sleep;
        }

        /// <summary>Moves one tick toward tx with eased speed and matching leg animation.</summary>
        void StepToward(double tx, bool run)
        {
            double top = run ? 330 * k : 90 * k;
            double d = tx - x;
            int dir = d >= 0 ? 1 : -1;
            if (dir != lastDir) { curSpeed *= 0.3; lastDir = dir; }
            double target = Math.Min(top, Math.Max(25 * k, Math.Abs(d) * 4));   // slow down when arriving
            curSpeed += (target - curSpeed) * Math.Min(1, dt * 5);
            facing = dir;
            x += dir * Math.Min(Math.Abs(d), curSpeed * dt);
            walkPhase += (run ? 11 : 7) * dt * Math.Max(0.45, curSpeed / top);
            SetPose(run ? R_RUN : R_WALK, ((int)walkPhase) & 3);   // original 4-frame walk (the 8-frame one looked off)
        }

        IEnumerator WalkTo(double tx, bool run)
        {
            run = run || hurry;
            if (posture != Posture.Stand) yield return ToStand();
            tx = Clamp(tx);
            double end = time + 40;
            while (Math.Abs(tx - x) > 2 && time < end) { StepToward(tx, run); yield return null; }
            curSpeed = 0;
            SetPose(R_SIT, 0);
        }

        IEnumerator Jump(double dx, double h, bool crouch)
        {
            if (posture != Posture.Stand) yield return ToStand();
            if (crouch) yield return Hold(R_JUMP, 0, 0.22);
            double g = G();
            double vy0 = Math.Sqrt(2 * g * Math.Max(h, 6));
            double T = 2 * vy0 / g;
            double tx = Clamp(x + dx);
            Launch((tx - x) / T, -vy0);
            if (Math.Abs(vx) > 1) facing = vx > 0 ? 1 : -1;
            while (airborne) { SetPose(R_JUMP, vy < -vy0 * 0.3 ? 1 : 2); yield return null; }
            yield return Hold(R_JUMP, 3, 0.18);
            posture = Posture.Stand;
            SetPose(R_SIT, 0);
        }

        IEnumerator WaitLanded()
        {
            while (airborne) { AirPose(); yield return null; }
            yield return Hold(R_JUMP, 3, 0.18);
            posture = Posture.Stand;
            SetPose(R_SIT, 0);
        }

        // =====================================================================
        //  Behaviours
        // =====================================================================
        IEnumerator ChooseBehaviour()
        {
            if (followMode) { yield return Chase(1e9); yield break; }

            double sl = sleepiness + (userIdle > 180 ? 0.6 : 0) + (userIdle > 900 ? 0.8 : 0);
            bool sit = posture == Posture.Sit, lie = posture == Posture.Lie, onWin = surf != IntPtr.Zero;
            double act = ActiveMul(), roomy = (maxX - minX) > S * 1.5 ? 1 : 0.15;
            var opts = new List<KeyValuePair<double, Func<IEnumerator>>>();
            Action<double, Func<IEnumerator>> add = (w, f) => opts.Add(new KeyValuePair<double, Func<IEnumerator>>(w, f));
            add((lie ? 10 : 28) * Personality.Energy * roomy, Wander);
            add(4 * act * Personality.Energy * roomy * (onWin ? 0.3 : 1), Zoomies);
            add(sit ? 22 : 13, SitAWhile);
            add(sit ? 12 : 7, Groom);
            add(lie ? 16 : 9, Loaf);
            add((2 + 45 * sl) * SleepMul() * Personality.Lazy + (lie ? 10 : 0), SleepB);
            add(lie ? 2 : 5, Stretch);
            add(onWin ? 1 : 6 * act * Personality.Playful * (1 + 2 * (1 - fun)), PlayWithBall);
            add((lie ? 1 : 4) * roomy, Hop);
            add(lie ? 1 : 6, IdleStand);
            if (Reachable().Count > 0) add((onWin ? 3 : 9) * Personality.Curious, ExploreWindow);
            if (onWin) add(8, JumpDown);
            add((lie ? 14 : 5) * Personality.Kneader * (social > 0.5 ? 1.3 : 1), KneadB);
            add((lie ? 6 : 2) * (social > 0.6 ? 1.5 : 1), BellyUp);
            add((sit ? 4 : 1.5) + 6 * sleepiness, Yawn);
            if (hunger > 0.6) add(40 * hunger, AskForFood);
            if (social < 0.4) add(25 * (1 - social) * Personality.Cuddly, AttentionSeek);

            double total = 0;
            foreach (var o in opts) total += o.Key;
            double pick = rnd.NextDouble() * total;
            foreach (var o in opts)
            {
                pick -= o.Key;
                if (pick <= 0) { Log("behaviour " + o.Value.Method.Name); yield return o.Value(); yield break; }
            }
            yield return Wander();
        }

        IEnumerator Entrance()
        {
            yield return WaitLanded();
            FaceCursor();
            if (missedHours > 0.5)
            {
                Bubble(missedHours > 4 ? "Mrrrow!!" : "Mrrp!", 1.8);
                yield return Wait(0.5);
                Heart();
                yield return Wait(0.4);
                Heart();
            }
            else Bubble("Meow!", 1.8);
            yield return Wait(1.2);
            yield return Stretch();
        }

        IEnumerator Wander()
        {
            double tx = x + (rnd.Next(2) == 0 ? -1 : 1) * Rand(120, 650) * k;
            tx = Clamp(tx);
            if (Math.Abs(tx - x) < 60 * k) tx = RandX();
            yield return WalkTo(tx, false);
            yield return Wait(Rand(0.3, 1.5));
        }

        IEnumerator Zoomies()
        {
            int n = rnd.Next(2, 4);
            for (int i = 0; i < n; i++)
            {
                double tx = x < (minX + maxX) / 2 ? Rand(x + (maxX - x) * 0.5, maxX) : Rand(minX, x - (x - minX) * 0.5);
                yield return WalkTo(tx, true);
                if (rnd.NextDouble() < 0.4) yield return Jump(facing * Rand(60, 160) * k, Rand(50, 110) * k, false);
                yield return Wait(Rand(0.1, 0.5));
            }
            yield return ToSit();
            yield return Wait(Rand(1, 3));
        }

        IEnumerator IdleStand()
        {
            yield return ToStand();
            if (rnd.NextDouble() < 0.5) FaceCursor();
            yield return Hold(R_SIT, 0, Rand(1, 3));
        }

        IEnumerator SitAWhile()
        {
            yield return ToSit();
            double end = time + Rand(5, 14), nextFidget = time + Rand(2, 4);
            while (time < end)
            {
                if (CursorAbove()) SetPose(R_LOOKUP, ((int)(time * 1.5)) % 4);
                else SetPose(R_SIT, 3);
                if (rnd.NextDouble() < dt * 0.25) FaceCursor();
                if (time >= nextFidget)
                {
                    nextFidget = time + Rand(3, 7);
                    int pick = rnd.Next(3);
                    if (pick == 0) yield return Hold(R_SITIDLE, 1, Rand(0.8, 1.6));        // head tilt
                    else if (pick == 1) yield return Hold(R_SITIDLE, 3, Rand(0.8, 1.6));   // look around
                    else yield return Hold(R_GROOM, 3, 0.7);                               // slow blink
                }
                if (rnd.NextDouble() < dt * 0.015 * Personality.Vocal)
                {
                    if (hunger > 0.6) FishBubble(); else Bubble(rnd.Next(2) == 0 ? "Mrrp" : "Mew", 1.3);
                }
                yield return null;
            }
        }

        IEnumerator Groom()
        {
            yield return ToSit();
            yield return Hold(R_GROOM, 0, 0.35);
            int n = rnd.Next(2, 5);
            for (int i = 0; i < n; i++)
            {
                yield return Play(R_GROOM, new[] { 1, 2, 1, 2 }, 6);
                if (rnd.NextDouble() < 0.4) yield return Hold(R_GROOM, 3, Rand(0.4, 0.9));
            }
            yield return Hold(R_GROOM, 3, 0.8);
            yield return Hold(R_GROOM, 0, 0.3);
            SetPose(R_SIT, 3);
            yield return Wait(Rand(0.5, 2));
        }

        IEnumerator Loaf()
        {
            yield return ToLie();
            double end = time + Rand(6, 16);
            while (time < end)
            {
                yield return Hold(R_LOAF, 0, Rand(1.5, 4));
                yield return Hold(R_LOAF, 2, 0.14);                       // blink
                if (rnd.NextDouble() < 0.35) yield return Hold(R_LOAF, rnd.Next(2) == 0 ? 1 : 3, Rand(0.6, 1.5));
                if (rnd.NextDouble() < 0.25 && (Cursor.Position.X >= x ? 1 : -1) != facing) yield return TurnLying();
            }
        }

        IEnumerator SleepB()
        {
            if (surf == IntPtr.Zero && favNap >= 0 && rnd.NextDouble() < 0.5)
                yield return WalkTo(tbMinX + favNap * (tbMaxX - tbMinX) + Rand(-40, 40) * k, false);
            if (surf == IntPtr.Zero)
            {
                double f = (x - tbMinX) / Math.Max(1, tbMaxX - tbMinX);
                favNap = favNap < 0 ? f : favNap * 0.8 + f * 0.2;
            }
            if (posture != Posture.Lie && posture != Posture.Sleep && rnd.NextDouble() < 0.6) yield return Yawn();
            if (posture != Posture.Sleep && rnd.NextDouble() < 0.35 * Personality.Kneader / 2) yield return Knead(6, 15, false);
            yield return ToSleep();
            bool onSide = rnd.NextDouble() < 0.5;
            double dur = (Rand(60, 150) + sleepiness * 60) * (onSide ? 1.3 : 1) * (SleepMul() >= 1.6 ? 1.3 : 1);
            double end = time + dur, nextZ = time + 0.8;
            Log("sleeping " + (int)dur + "s" + (onSide ? " on side" : ""));
            while (time < end)
            {
                if (onSide) SetPose(R_SIDESLEEP, ((int)(time / 0.9)) % 4);
                else SetPose(R_SLEEP, ((int)(time / 1.5)) % 2 == 0 ? 2 : 3);   // slow breathing
                if (time >= nextZ) { nextZ = time + (onSide ? 2.2 : 1.6); Zzz(); }
                sleepiness = Math.Max(0, sleepiness - dt / 60);
                yield return null;
            }
            sleepiness = 0;
            yield return ToLie();
            yield return Hold(R_LOAF, 2, 0.5);
            yield return Hold(R_LOAF, 0, 1.0);
            yield return Stretch();
            if (rnd.NextDouble() < 0.5) yield return Yawn();
        }

        IEnumerator Stretch()
        {
            yield return ToStand();
            yield return Play(R_STRETCH, new[] { 0, 1 }, 5);
            yield return Hold(R_STRETCH, 2, 1.3);
            yield return Play(R_STRETCH, new[] { 1 }, 5);
            yield return Hold(R_STRETCH, 3, 0.5);
            SetPose(R_SIT, 0);
        }

        IEnumerator Hop()
        {
            yield return ToStand();
            yield return Jump(facing * Rand(40, 150) * k, Rand(50, 120) * k, true);
            yield return Wait(Rand(0.4, 1));
        }

        IEnumerator Chase(double dur)
        {
            chasing = true;
            Mark();
            yield return ToStand();
            double end = time + dur, nextJump = 0;
            while (time < end)
            {
                if (!followMode && mouseIdle > 3) break;                   // lost interest
                Point c = Cursor.Position;
                if (surf != IntPtr.Zero && c.Y > groundY + S * 0.3) { yield return GoDown(c.X); continue; }
                fun = Clamp01(fun + dt * 0.02);
                double tx = Clamp(c.X), d = tx - x, h = groundY - c.Y;
                if (Math.Abs(d) > 30 * k)
                {
                    if (posture != Posture.Stand) yield return ToStand();
                    StepToward(tx, Math.Abs(d) > 140 * k);
                }
                else
                {
                    curSpeed = 0;
                    facing = c.X >= x ? 1 : -1;
                    if (h > 25 * k && h < S * 0.9 && time > nextJump && mouseIdle < 0.6)
                    {
                        yield return Swat(1);
                        nextJump = time + 0.4;
                        continue;
                    }
                    if (h >= S * 0.9 && h < 320 * k && time > nextJump && mouseIdle < 0.6)
                    {
                        yield return Jump(c.X - x, Math.Max(35 * k, h - S * 0.5), true);
                        nextJump = time + 0.7;
                        continue;
                    }
                    if (mouseIdle > 1.2 && posture == Posture.Stand) yield return ToSit();
                    if (posture == Posture.Stand) SetPose(R_SIT, 0);
                    else if (h > S * 1.2) SetPose(R_LOOKUP, ((int)(time * 1.5)) % 4);
                    else SetPose(R_SIT, 3);
                }
                yield return null;
            }
            chasing = false;
            curSpeed = 0;
            yield return ToSit();
            yield return Wait(Rand(1, 3));
        }

        IEnumerator ComeHere()
        {
            Point c = Cursor.Position;
            double tx = c.X;
            if (surf != IntPtr.Zero && (c.Y > groundY + S * 0.3 || tx < minX - S || tx > maxX + S)) yield return TravelTo(IntPtr.Zero, tx);
            yield return WalkTo(tx, Math.Abs(tx - x) > 250 * k);
            FaceCursor();
            yield return ToSit();
            Bubble("Mrrp?", 1.6);
            yield return Wait(2.5);
        }

        IEnumerator PlayWithBall()
        {
            if (surf != IntPtr.Zero) yield return TravelTo(IntPtr.Zero, x);
            playing = true;
            if (!ballActive) SpawnBall();
            yield return ToStand();
            int rounds = rnd.Next(3, 7);
            for (int i = 0; i < rounds && ballActive; i++)
            {
                // stalk / run to the ball
                double giveUp = time + 7;
                while (time < giveUp)
                {
                    double side = bx >= x ? 1 : -1;
                    double tx = Clamp(bx - side * S * 0.55);
                    bool settled = Math.Abs(bvx) < 50 * k && by >= floorY - 1;
                    if (Math.Abs(tx - x) < 6 * k)
                    {
                        curSpeed = 0; facing = (int)side; SetPose(R_SIT, 0);
                        if (settled) break;
                    }
                    else StepToward(tx, Math.Abs(tx - x) > S * 1.2);
                    yield return null;
                }
                curSpeed = 0;
                facing = bx >= x ? 1 : -1;
                if (Math.Abs(bx - x) < S * 0.75 && rnd.NextDouble() < 0.4)
                {
                    yield return Swat(1);
                    KickBall(facing * Rand(180, 380) * k, -Rand(60, 200) * k);
                    fun = Clamp01(fun + 0.08);
                    yield return Wait(Rand(0.2, 0.5));
                    continue;
                }
                // butt wiggle
                double crouchEnd = time + Rand(0.5, 1.1);
                while (time < crouchEnd)
                {
                    SetPose(R_JUMP, 0);
                    wiggle = (int)Math.Round(Math.Sin(time * 38) * 1.6 * k);
                    yield return null;
                }
                wiggle = 0;
                // pounce!
                yield return Jump((bx - x) - facing * S * 0.15, Rand(40, 95) * k, false);
                if (Math.Abs(bx - x) < S * 0.8)
                    KickBall(facing * Rand(250, 650) * k, -Rand(120, 420) * k);
                fun = Clamp01(fun + 0.12);
                yield return Wait(Rand(0.2, 0.6));
            }
            playing = false;
            ballIdleSince = time;
            yield return ToSit();
            if (rnd.NextDouble() < 0.6) yield return Groom();
        }

        IEnumerator Dragged()
        {
            posture = Posture.Stand;
            while (dragging)
            {
                SetPose(R_HELD, ((int)(time * 2.5)) % 4);
                if (Math.Abs(cursorVX) > 350 * k) facing = cursorVX > 0 ? 1 : -1;
                yield return null;
            }
            double topY = y;
            while (airborne) { topY = Math.Min(topY, y); AirPose(); yield return null; }
            yield return Hold(R_JUMP, 3, 0.25);
            posture = Posture.Stand;
            SetPose(R_SIT, 0);
            if (groundY - topY > 220 * k) { Mark(); yield return Wait(0.5); Bubble("Mrow!", 1.4); }
            yield return ToSit();
            yield return Groom();   // regain dignity
        }

        IEnumerator Petted()
        {
            petted = true;
            if (posture == Posture.Stand) yield return ToSit();
            Bubble("purr~", 1.6);
            double nextHeart = time;
            while (petIdle < 1.2)
            {
                if (posture == Posture.Sit) SetPose(R_GROOM, 3);
                else if (posture == Posture.Lie) SetPose(R_LOAF, 2);
                if (time >= nextHeart) { Heart(); nextHeart = time + 0.65; }
                social = Clamp01(social + dt * 0.06 * Personality.Cuddly);
                fun = Clamp01(fun + dt * 0.01);
                yield return null;
            }
            petDist = 0;
            petted = false;
            if (posture == Posture.Sit) SetPose(R_SIT, 3); else if (posture == Posture.Lie) SetPose(R_LOAF, 0);
            if (rnd.NextDouble() < 0.25 * Personality.Kneader) { yield return Knead(10, 30, rnd.NextDouble() < 0.4); yield break; }
            yield return Wait(Rand(1, 3));
        }

        IEnumerator MeowAt()
        {
            FaceCursor();
            if (posture == Posture.Stand) yield return ToSit();
            Bubble(rnd.Next(3) == 0 ? "Mew?" : "Meow!", 1.6);
            yield return Wait(Rand(1.6, 2.6));
        }

        IEnumerator Love()
        {
            FaceCursor();
            if (posture == Posture.Stand) yield return ToSit();
            for (int i = 0; i < 3; i++)
            {
                Heart();
                yield return Hold(posture == Posture.Sit ? R_GROOM : R_LOAF, posture == Posture.Sit ? 3 : 2, 0.35);
            }
            yield return Wait(1);
        }

        IEnumerator StartleHop()
        {
            Mark();
            yield return ToStand();
            yield return Jump(0, 70 * k, false);
            double away = Cursor.Position.X >= x ? -1 : 1;
            yield return WalkTo(x + away * Rand(150, 350) * k, true);
            facing = (int)-away;
            yield return ToSit();
            yield return Wait(Rand(1, 2));
        }

        IEnumerator Annoyed()
        {
            FaceCursor();
            Bubble("Hsss!", 1.5);
            if (posture == Posture.Stand) yield return Hold(R_JUMP, 0, 0.6);
            yield return ToStand();
            double away = Cursor.Position.X >= x ? -1 : 1;
            double tx = Clamp(x + away * Rand(350, 700) * k);
            if (Math.Abs(tx - x) < 150 * k) tx = Clamp(x - away * Rand(350, 700) * k);
            yield return WalkTo(tx, true);
            yield return ToSit();
            yield return Groom();
        }

        IEnumerator WakeStartled()
        {
            Mark();
            yield return ToLie();
            Bubble("Mrrp?", 1.5);
            yield return Hold(R_LOAF, 0, 1.0);
            yield return Stretch();
            FaceCursor();
            yield return ToSit();
            yield return Wait(Rand(1.5, 3));
        }

        // =====================================================================
        //  Yarn ball
        // =====================================================================
        void SpawnBall()
        {
            int side = facing;
            double px = x + side * S * 1.6;
            if (px < minX || px > maxX) px = x - side * S * 1.6;
            bx = Clamp(px);
            by = floorY - 280 * k;
            bvx = 0; bvy = 0; bangle = 0; balpha = 1;
            ballActive = true;
            ballIdleSince = time;
            if (!ballWin.Visible) ballWin.Show();
            lastBallKey = null;
        }

        void KickBall(double kvx, double kvy) { bvx = kvx; bvy = kvy; ballIdleSince = time; }

        void KickBallByUser()
        {
            int dir = Cursor.Position.X < bx ? 1 : -1;
            KickBall(dir * Rand(350, 650) * k, -Rand(250, 450) * k);
            if (!playing && !dragging && posture != Posture.Sleep && rnd.NextDouble() < 0.75) Interrupt(PlayWithBall());
        }

        void UpdateBall()
        {
            if (!ballActive) return;
            double minB = mon.Left + B, maxB = mon.Right - B;
            if (by < floorY || bvy < 0) bvy += G() * dt;
            bx += bvx * dt;
            by += bvy * dt;
            if (by >= floorY)
            {
                by = floorY;
                if (bvy > 150 * k) bvy = -bvy * 0.45; else bvy = 0;
                bvx *= Math.Max(0, 1 - 1.6 * dt);
                if (Math.Abs(bvx) < 4) bvx = 0;
            }
            if (bx < minB) { bx = minB; bvx = -bvx * 0.6; }
            if (bx > maxB) { bx = maxB; bvx = -bvx * 0.6; }
            bangle += bvx * dt / (B * 0.5);

            // the cat bumps the ball when walking into it
            if (!playing && !airborne && surf == IntPtr.Zero && curSpeed > 20 * k && Math.Abs(x + facing * S * 0.3 - bx) < B && by >= floorY - 2)
                bvx = facing * Math.Max(Math.Abs(bvx), curSpeed * 1.6);

            if (!playing && time - ballIdleSince > 12)
            {
                balpha -= dt * 1.2;
                if (balpha <= 0) { ballActive = false; ballWin.Hide(); }
            }
        }

        void RenderBall()
        {
            if (!ballActive || hidden) return;
            int wx = (int)Math.Round(bx) - (B + 4) / 2, wy = (int)Math.Round(by) - (B + 2);
            int deg = (int)(bangle * 180 / Math.PI) % 360;
            string key = wx + "," + wy + "," + deg / 10 + "," + (int)(balpha * 50);
            if (key == lastBallKey) return;
            lastBallKey = key;

            using (var g = Graphics.FromImage(ballSmall))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.None;
                g.TranslateTransform(8, 8);
                g.RotateTransform((float)(bangle * 180 / Math.PI));
                using (var b = new SolidBrush(Color.FromArgb(214, 72, 96))) g.FillEllipse(b, -7, -7, 14, 14);
                using (var p = new Pen(Color.FromArgb(150, 38, 62)))
                {
                    g.DrawArc(p, -5, -7, 10, 14, 200, 140);
                    g.DrawArc(p, -7, -3, 14, 10, 20, 140);
                    g.DrawLine(p, -5, 2, 4, -5);
                }
                using (var p = new Pen(Color.FromArgb(246, 140, 160))) g.DrawArc(p, -4, -5, 8, 8, 200, 70);
                using (var p = new Pen(Color.FromArgb(90, 22, 40))) g.DrawEllipse(p, -7, -7, 14, 14);
            }
            using (var g = Graphics.FromImage(ballCanvas))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(ballSmall, new Rectangle(2, 2, B, B));
            }
            ballWin.Present(ballCanvas, wx, wy, (byte)(255 * Math.Max(0, Math.Min(1, balpha))));
        }

        // =====================================================================
        //  Particles (hearts, Zzz, speech bubbles)
        // =====================================================================
        PointF HeadPoint()
        {
            double above = HeadAbove[row];
            if (row == R_SIT) above = 150 + frame * 8;
            if (row == R_SLEEP && frame >= 2) above = 90;
            float hx = (float)(W / 2.0 + facing * S * 0.30);
            return new PointF(hx, (float)(padTop + footY[row * 4 + frame] - above * scale * RowMul[row] + bobY));
        }

        void AddPart(int kind, string text, double life, double pvx, double pvy, double ox, double oy)
        {
            PointF hp = HeadPoint();
            parts.Add(new Particle { Kind = kind, Text = text, Life = life, VX = pvx, VY = pvy, X = hp.X + ox, Y = hp.Y + oy });
        }

        void Heart() { AddPart(0, null, 1.6, Rand(-10, 10) * k, -38 * k, facing * Rand(-4, 10) * k, -S * 0.12); }
        void Zzz() { AddPart(1, rnd.Next(2) == 0 ? "z" : "Z", 2.6, facing * 12 * k, -20 * k, facing * S * 0.04, -S * 0.1); }
        void Mark() { parts.RemoveAll(p => p.Kind == 3); AddPart(3, "!", 0.9, 0, 0, 0, 0); }
        void Bubble(string text, double life) { parts.RemoveAll(p => p.Kind == 2 || p.Kind == 4); AddPart(2, text, life, 0, 0, 0, 0); if (IsMeow(text)) meowStart = time; }

        void UpdateParticles()
        {
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                var p = parts[i];
                p.Age += dt;
                p.X += p.VX * dt + (p.Kind == 0 ? Math.Sin(p.Age * 6) * 8 * k * dt : 0);
                p.Y += p.VY * dt;
                if (p.Age >= p.Life) parts.RemoveAt(i);
            }
        }

        Font GetFont(int px)
        {
            Font f;
            if (!fonts.TryGetValue(px, out f))
            {
                f = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
                fonts[px] = f;
            }
            return f;
        }

        static readonly string[] HeartPix = { ".XX.XX.", "XXXXXXX", "XXXXXXX", ".XXXXX.", "..XXX..", "...X..." };

        void DrawParticles(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            Color ink = Color.FromArgb(70, 44, 30);
            foreach (var p in parts)
            {
                double t = p.Age / p.Life;
                int a = (int)(255 * Math.Max(0, Math.Min(1, t < 0.75 ? 1 : (1 - t) / 0.25)));
                if (p.Kind == 0)
                {
                    int px = Math.Max(2, (int)Math.Round(S / 42.0));
                    float ox = (float)p.X - 3.5f * px, oy = (float)p.Y - 3f * px;
                    using (var dark = new SolidBrush(Color.FromArgb(a, 120, 30, 60)))
                    using (var pink = new SolidBrush(Color.FromArgb(a, 255, 102, 150)))
                    using (var shine = new SolidBrush(Color.FromArgb(a, 255, 200, 220)))
                    {
                        for (int r = 0; r < HeartPix.Length; r++)
                            for (int c = 0; c < 7; c++)
                                if (HeartPix[r][c] == 'X') g.FillRectangle(dark, ox + c * px - 1, oy + r * px - 1, px + 2, px + 2);
                        for (int r = 0; r < HeartPix.Length; r++)
                            for (int c = 0; c < 7; c++)
                                if (HeartPix[r][c] == 'X') g.FillRectangle(pink, ox + c * px, oy + r * px, px, px);
                        g.FillRectangle(shine, ox + 1 * px, oy + 1 * px, px, px);
                    }
                }
                else if (p.Kind == 1)
                {
                    float size = (float)(S * 0.11 * (0.8 + p.Age * 0.35));
                    OutlinedText(g, p.Text, (float)p.X, (float)p.Y, size, Color.FromArgb(a, 235, 240, 255), Color.FromArgb(a, 40, 50, 90));
                }
                else if (p.Kind == 4) DrawFishBubble(g, p, a);
                else if (p.Kind == 5)
                {
                    OutlinedText(g, p.Text, (float)p.X, (float)p.Y, (float)(S * 0.09), Color.FromArgb(a, 255, 230, 190), Color.FromArgb(a, 110, 60, 30));
                }
                else if (p.Kind == 3)
                {
                    PointF hp = HeadPoint();
                    float pop = (float)Math.Min(1, p.Age * 8);
                    OutlinedText(g, "!", hp.X, hp.Y - S * 0.2f, (float)(S * 0.2 * (0.6 + 0.4 * pop)), Color.FromArgb(a, 255, 220, 80), Color.FromArgb(a, 90, 40, 10));
                }
                else if (p.Kind == 2)
                {
                    PointF hp = HeadPoint();
                    Font f = GetFont(Math.Max(10, (int)(S * 0.12)));
                    SizeF ts = g.MeasureString(p.Text, f);
                    float bw = ts.Width + 6, bh = ts.Height + 2;
                    float cx = Math.Max(bw / 2 + 1, Math.Min(W - bw / 2 - 1, hp.X + facing * S * 0.05f));
                    float bottom = Math.Max(bh + 6, hp.Y - S * 0.14f);
                    var rect = new RectangleF(cx - bw / 2, bottom - bh, bw, bh);
                    using (var path = RoundRect(rect, bh * 0.45f))
                    using (var fill = new SolidBrush(Color.FromArgb(a, 255, 252, 245)))
                    using (var pen = new Pen(Color.FromArgb(a, ink), 1.6f))
                    using (var txt = new SolidBrush(Color.FromArgb(a, ink)))
                    {
                        float tx = Math.Max(rect.Left + 6, Math.Min(rect.Right - 6, hp.X));
                        var tail = new[] { new PointF(tx - 4, bottom - 1), new PointF(tx + 4, bottom - 1), new PointF(tx, bottom + 6) };
                        g.FillPath(fill, path);
                        g.DrawPath(pen, path);
                        g.FillPolygon(fill, tail);
                        g.DrawLine(pen, tail[0], tail[2]);
                        g.DrawLine(pen, tail[1], tail[2]);
                        g.DrawString(p.Text, f, txt, rect.Left + 3, rect.Top + 1);
                    }
                }
            }
        }

        static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void OutlinedText(Graphics g, string text, float cx, float cy, float size, Color fill, Color outline)
        {
            using (var path = new GraphicsPath())
            using (var fam = new FontFamily("Segoe UI"))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                path.AddString(text, fam, (int)FontStyle.Bold, size, new PointF(cx, cy), sf);
                using (var pen = new Pen(outline, Math.Max(2f, size / 7)) { LineJoin = LineJoin.Round })
                    g.DrawPath(pen, path);
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            }
        }

        // =====================================================================
        //  Rendering
        // =====================================================================
        void Render()
        {
            CheckDragStart();
            if (hidden) return;
            int wx = (int)Math.Round(x) - W / 2;
            int drow = row, dframe = frame;
            IdleOverlay(ref drow, ref dframe);
            int wy = (int)Math.Round(y) - padTop - footY[drow * 4 + dframe] + SinkPx(drow);
            string key = drow + "," + dframe + "," + facing + "," + wiggle + "," + bobY + "," + wx + "," + wy;
            if (parts.Count == 0 && key == lastKey) return;
            lastKey = parts.Count == 0 ? key : null;
            curWX = wx; curWY = wy;

            using (var g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.DrawImage(frames[facing > 0 ? 0 : 1, drow * 4 + dframe], new Rectangle(padX + wiggle, padTop + bobY, FW, FH));
                if (parts.Count > 0) DrawParticles(g);
            }
            Win.Present(canvas, wx, wy, 255);
        }

        // =====================================================================
        //  Debug / tuning mode: cat stands still and loops one animation in place
        // =====================================================================
        public void SetDebug(bool on)
        {
            if (on == Debug) { if (on && dbgPanel != null) dbgPanel.Activate(); return; }
            Debug = on;
            stack.Clear();
            parts.Clear();
            wiggle = 0;
            airborne = dragging = mouseDownL = false;
            petted = playing = chasing = false;
            curSpeed = 0;
            if (on)
            {
                ballActive = false; ballWin.Hide();
                surf = IntPtr.Zero; minX = tbMinX; maxX = tbMaxX;
                x = Clamp((mon.Left + mon.Right) / 2.0);
                dbgNext = time;
                dbgPanel = new DebugPanel(this);
                dbgPanel.Show();
            }
            else
            {
                posture = Posture.Stand;
                SetPose(R_SIT, 0);
                if (dbgPanel != null) { var p = dbgPanel; dbgPanel = null; if (!p.IsClosing) p.Close(); }
            }
            lastKey = null;
        }

        void DebugTick()
        {
            y = floorY;
            if (DbgPlay && time >= dbgNext)
            {
                DbgFrame = (DbgFrame + 1) % 4;
                dbgNext = time + 1.0 / Math.Max(0.5, DbgFps[DbgRow]);
                if (dbgPanel != null) dbgPanel.RefreshStatus();
            }
            SetPose(DbgRow, DbgFrame);
            Render();
        }

        public void SetFacing(int f) { facing = f; lastKey = null; }
        public int Facing { get { return facing; } }

        public string ValuesRowMul()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var s = new string[NROWS];
            for (int i = 0; i < NROWS; i++) s[i] = RowMul[i].ToString("0.00", inv);
            return string.Join(",", s);
        }

        public string ValuesRowSink()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var s = new string[NROWS];
            for (int i = 0; i < NROWS; i++) s[i] = RowSink[i].ToString("0", inv);
            return string.Join(",", s);
        }

        public string ValuesText()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return "RowMul=" + ValuesRowMul() + "  RowSink=" + ValuesRowSink() + "  Scale=" + scale.ToString("0.00", inv)
                + "  (row order as in the debug list)";
        }

        public void ResetTuning()
        {
            RowMul = (double[])DefaultRowMul.Clone();
            RowSink = (double[])DefaultRowSink.Clone();
            ApplyTuning();
        }

        public void SinkChanged() { lastKey = null; SaveSettings(); }

        public void ApplyTuning()
        {
            Rebuild();
            UpdateFloor();
            SaveSettings();
        }

        // =====================================================================
        //  Menu, tray, settings
        // =====================================================================
        void BuildMenu()
        {
            menu = new ContextMenuStrip();
            menu.Items.Add("Play with yarn", null, delegate { Interrupt(PlayWithBall()); });
            menu.Items.Add("Chase my cursor", null, delegate { Interrupt(Chase(15)); });
            menu.Items.Add("Come here", null, delegate { Interrupt(ComeHere()); });
            menu.Items.Add("Take a nap", null, delegate { Interrupt(SleepB()); });
            menu.Items.Add("Feed Gianni", null, delegate { Feed(); });
            menu.Items.Add("Put the bowl away", null, delegate { bowlShown = false; foodX = -1; bowlWin.Hide(); SaveMemory(); });
            menu.Items.Add("How is Gianni?", null, delegate { ShowStatus(); });
            menu.Items.Add(new ToolStripSeparator());

            var follow = new ToolStripMenuItem("Always follow cursor");
            follow.Click += delegate { followMode = !followMode; SaveSettings(); Interrupt(followMode ? Chase(1e9) : SitAWhile()); };
            menu.Items.Add(follow);

            var size = new ToolStripMenuItem("Size");
            var sizes = new[] { new KeyValuePair<string, double>("Small", 0.36), new KeyValuePair<string, double>("Medium", DefaultScale),
                                new KeyValuePair<string, double>("Large", 0.62), new KeyValuePair<string, double>("Huge", 0.85) };
            foreach (var s in sizes)
            {
                double v = s.Value;
                var it = new ToolStripMenuItem(s.Key);
                it.Tag = v;
                it.Click += delegate { scale = v; Rebuild(); UpdateFloor(); SaveSettings(); };
                size.DropDownItems.Add(it);
            }
            menu.Items.Add(size);

            var hideFs = new ToolStripMenuItem("Hide during fullscreen apps");
            hideFs.Click += delegate { hideFullscreen = !hideFullscreen; SaveSettings(); };
            menu.Items.Add(hideFs);

            var startup = new ToolStripMenuItem("Start with Windows");
            startup.Click += delegate { SetStartup(!GetStartup()); };
            menu.Items.Add(startup);

            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Send Gianni away", null, delegate { SendAway(); });
            menu.Items.Add("Quit completely", null, delegate { Quit(); });

            menu.Opening += delegate
            {
                follow.Checked = followMode;
                hideFs.Checked = hideFullscreen;
                startup.Checked = GetStartup();
                foreach (ToolStripMenuItem it in size.DropDownItems) it.Checked = Math.Abs((double)it.Tag - scale) < 0.001;
            };

            tray = new NotifyIcon();
            try { tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { tray.Icon = SystemIcons.Application; }
            tray.Text = "Pixel Gianni";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { if (!away) Interrupt(ComeHere()); };
            tray.Visible = true;
            BuildAwayMenu();
        }

        public void Quit()
        {
            timer.Stop();
            SaveMemory();
            tray.Visible = false;
            tray.Dispose();
            Application.Exit();
        }

        const string SettingsKey = @"Software\PixelGianni";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        void LoadSettings()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(SettingsKey))
                {
                    if (key == null) return;
                    double s;
                    if (double.TryParse(Convert.ToString(key.GetValue("Scale", "0.47")), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out s) && s >= 0.2 && s <= 2) scale = s;
                    followMode = Convert.ToInt32(key.GetValue("Follow", 0)) != 0;
                    hideFullscreen = Convert.ToInt32(key.GetValue("HideFullscreen", 1)) != 0;
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    // "RowMul"/"RowSink" were the 8-row format (sizes are now baked into the atlas)
                    var rm = Convert.ToString(key.GetValue("RowMul24", "")).Split(',');
                    if (rm.Length > 8 && rm.Length <= NROWS)
                        for (int i = 0; i < rm.Length; i++) { double v; if (double.TryParse(rm[i], System.Globalization.NumberStyles.Float, inv, out v) && v > 0.3 && v < 2) RowMul[i] = v; }
                    double sk;
                    if (double.TryParse(Convert.ToString(key.GetValue("Sink", "")), System.Globalization.NumberStyles.Float, inv, out sk))
                        { }                                                       // old single value: ignore
                    var sp = Convert.ToString(key.GetValue("RowSink24", "")).Split(',');
                    if (sp.Length > 8 && sp.Length <= NROWS)
                        for (int i = 0; i < sp.Length; i++) { double v; if (double.TryParse(sp[i], System.Globalization.NumberStyles.Float, inv, out v)) RowSink[i] = v; }
                }
            }
            catch { }
        }

        public void SaveSettings()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    key.SetValue("Scale", scale.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    key.SetValue("Follow", followMode ? 1 : 0);
                    key.SetValue("HideFullscreen", hideFullscreen ? 1 : 0);
                    key.SetValue("RowMul24", ValuesRowMul());
                    key.SetValue("RowSink24", ValuesRowSink());
                    try { key.DeleteValue("Sink", false); } catch { }
                }
            }
            catch { }
        }

        internal static bool GetStartup()
        {
            try { using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key != null && key.GetValue("PixelGianni") != null; }
            catch { return false; }
        }

        internal static void SetStartup(bool on)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) key.SetValue("PixelGianni", "\"" + Application.ExecutablePath + "\"");
                    else key.DeleteValue("PixelGianni", false);
                }
            }
            catch { }
        }
    }

    /// <summary>Temporary tuning window for debug mode.</summary>
    class DebugPanel : Form
    {
        readonly Cat cat;
        readonly ListBox list = new ListBox();
        readonly NumericUpDown mul = new NumericUpDown(), sink = new NumericUpDown(), fps = new NumericUpDown();
        readonly Label status = new Label();
        readonly Button play = new Button();
        bool loading;

        public DebugPanel(Cat cat)
        {
            this.cat = cat;
            Text = "Pixel Gianni - debug";
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            var wa = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(330, 560);
            Location = new Point(wa.Left + 40, wa.Top + 40);
            Font = new Font("Segoe UI", 9f);

            int yy = 10;
            Controls.Add(new Label { Text = "Animation (Up/Down)", Left = 10, Top = yy, Width = 300 }); yy += 22;
            list.SetBounds(10, yy, 310, 300);
            for (int i = 0; i < Cat.RowNames.Length; i++) list.Items.Add(i + "  " + Cat.RowNames[i]);
            list.SelectedIndexChanged += delegate { if (loading) return; cat.DbgRow = list.SelectedIndex; cat.DbgFrame = 0; LoadRow(); };
            Controls.Add(list); yy += 308;

            var prev = new Button { Text = "< Frame", Left = 10, Top = yy, Width = 72 };
            play.SetBounds(88, yy, 72, 26);
            var next = new Button { Text = "Frame >", Left = 166, Top = yy, Width = 72 };
            var flip = new Button { Text = "Flip", Left = 244, Top = yy, Width = 76 };
            prev.Click += delegate { Step(-1); };
            next.Click += delegate { Step(1); };
            play.Click += delegate { cat.DbgPlay = !cat.DbgPlay; RefreshStatus(); };
            flip.Click += delegate { cat.SetFacing(-cat.Facing); };
            Controls.AddRange(new Control[] { prev, play, next, flip }); yy += 36;

            AddRow("Speed (fps)", fps, 1, 20, 0, 1, ref yy);
            fps.ValueChanged += delegate { if (loading) return; cat.DbgFps[cat.DbgRow] = (double)fps.Value; };

            AddRow("Size of this animation (x)", mul, 0.6m, 1.3m, 2, 0.01m, ref yy);
            mul.ValueChanged += delegate { if (loading) return; cat.RowMul[cat.DbgRow] = (double)mul.Value; cat.ApplyTuning(); RefreshStatus(); };

            AddRow("Sink into taskbar (px)", sink, -30, 60, 0, 1, ref yy);
            sink.ValueChanged += delegate { if (loading) return; cat.RowSink[cat.DbgRow] = (double)sink.Value; cat.SinkChanged(); RefreshStatus(); };

            status.SetBounds(10, yy, 310, 40); Controls.Add(status); yy += 44;

            var copy = new Button { Text = "Copy values", Left = 10, Top = yy, Width = 100 };
            var reset = new Button { Text = "Reset all", Left = 115, Top = yy, Width = 90 };
            var exit = new Button { Text = "Exit debug", Left = 210, Top = yy, Width = 110 };
            copy.Click += delegate { try { Clipboard.SetText(cat.ValuesText()); status.Text = "Copied to clipboard."; } catch { } };
            reset.Click += delegate { cat.ResetTuning(); LoadRow(); };
            exit.Click += delegate { Close(); };
            Controls.AddRange(new Control[] { copy, reset, exit });

            KeyDown += OnKey;
            FormClosing += delegate { IsClosing = true; };
            FormClosed += delegate { cat.SetDebug(false); };
            loading = true; list.SelectedIndex = cat.DbgRow; loading = false;
            LoadRow();
        }

        void AddRow(string label, NumericUpDown n, decimal min, decimal max, int dec, decimal inc, ref int yy)
        {
            Controls.Add(new Label { Text = label, Left = 10, Top = yy + 3, Width = 190 });
            n.Minimum = min; n.Maximum = max; n.DecimalPlaces = dec; n.Increment = inc;
            n.SetBounds(210, yy, 110, 24);
            Controls.Add(n);
            yy += 32;
        }

        void LoadRow()
        {
            loading = true;
            mul.Value = (decimal)Math.Max(0.6, Math.Min(1.3, cat.RowMul[cat.DbgRow]));
            sink.Value = (decimal)Math.Max(-30, Math.Min(60, cat.RowSink[cat.DbgRow]));
            fps.Value = (decimal)Math.Max(1, Math.Min(20, cat.DbgFps[cat.DbgRow]));
            loading = false;
            RefreshStatus();
        }

        void Step(int d)
        {
            cat.DbgPlay = false;
            cat.DbgFrame = (cat.DbgFrame + d + 4) % 4;
            RefreshStatus();
        }

        public void RefreshStatus()
        {
            play.Text = cat.DbgPlay ? "Pause" : "Play";
            status.Text = "Row " + cat.DbgRow + " (" + Cat.RowNames[cat.DbgRow] + "), frame " + cat.DbgFrame
                + "\nsize x" + cat.RowMul[cat.DbgRow].ToString("0.00") + ", sink " + cat.RowSink[cat.DbgRow].ToString("0") + " px";
        }

        public bool IsClosing;

        void OnKey(object s, KeyEventArgs e)
        {
            if (ActiveControl is NumericUpDown) return;
            e.SuppressKeyPress = e.KeyCode == Keys.Space;
            if (e.KeyCode == Keys.Left) { Step(-1); e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { Step(1); e.Handled = true; }
            else if (e.KeyCode == Keys.Space) { cat.DbgPlay = !cat.DbgPlay; RefreshStatus(); e.Handled = true; }
            else if (e.KeyCode == Keys.F) { cat.SetFacing(-cat.Facing); e.Handled = true; }
            else if (e.KeyCode == Keys.Up && list.SelectedIndex > 0 && !list.Focused) { list.SelectedIndex--; e.Handled = true; }
            else if (e.KeyCode == Keys.Down && list.SelectedIndex < Cat.RowNames.Length - 1 && !list.Focused) { list.SelectedIndex++; e.Handled = true; }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { if (!Native.SetProcessDpiAwarenessContext(new IntPtr(-4))) Native.SetProcessDPIAware(); }
            catch { try { Native.SetProcessDPIAware(); } catch { } }

            using (var mutex = new Mutex(false, Installer.MutexName))
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, Installer.WakeEvent))
            using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, Installer.QuitEvent))
            {
                // already running (same/older version) or handed over to the installed copy: leave
                if (!Installer.Claim(mutex, args)) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var cat = new Cat();
                Cat.LogOn = Array.IndexOf(args, "--log") >= 0;
                if (Array.IndexOf(args, "--explore") >= 0) cat.TestExplore();
                if (Array.IndexOf(args, "--feed") >= 0) cat.Win.Shown += delegate { cat.Feed(); };
                if (Array.IndexOf(args, "--debug") >= 0) cat.Win.Shown += delegate { cat.SetDebug(true); };
                if (Array.IndexOf(args, "--away") >= 0) cat.Win.Shown += delegate { cat.Win.BeginInvoke((MethodInvoker)cat.StartAway); };
                ThreadPool.RegisterWaitForSingleObject(wake, delegate
                {
                    try { cat.Win.BeginInvoke((MethodInvoker)cat.Wake); } catch { }
                }, null, -1, false);
                // a newer version was started: save and make room for it
                ThreadPool.RegisterWaitForSingleObject(quit, delegate
                {
                    try { cat.Win.BeginInvoke((MethodInvoker)cat.Quit); } catch { }
                }, null, -1, true);
                Application.Run(cat.Win);
            }
        }
    }
}
