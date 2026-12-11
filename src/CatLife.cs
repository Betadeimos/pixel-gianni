// Gianni's inner life: needs, memory, daily rhythm, reacting to the user,
// travelling between windows, and the food bowl.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PixelGianni
{
    /// <summary>Personality knobs (1.0 = average cat). Tune these to match the real Gianni.</summary>
    static class Personality
    {
        public const double Energy = 0.8;       // how much he walks around (daytime; evenings are boosted by the rhythm)
        public const double Playful = 1.0;      // yarn ball, chasing the cursor
        public const double Cuddly = 1.0;       // how much he wants attention and enjoys pets
        public const double Vocal = 1.0;        // how often he meows
        public const double Curious = 1.0;      // climbing onto windows
        public const double Lazy = 1.5;         // naps a lot (but each nap is minutes, not hours)
        public const double Kneader = 2.0;      // heavy kneader: often, and for a long time
        public const double HeavySleeper = 0.75; // chance he sleeps through a click (food always wakes him)
    }

    partial class Cat
    {
        // ---- surfaces: the taskbar (Hwnd = Zero) or the top edge of a window ----
        readonly World world = new World();
        double nextWorld;
        IntPtr surf = IntPtr.Zero;
        int surfLeft;                 // last seen left edge of the window he stands on
        double displacedUntil;
        int groundY;
        double tbMinX, tbMaxX, scrMinX, scrMaxX;

        // ---- needs (0..1) ----
        double hunger = 0.2, social = 0.7, fun = 0.6;
        bool eating, seeking;
        int bobY;

        // ---- the user ----
        uint lastInputTick;
        double typingScore, userIdle, prevUserIdle, nextAttentionOk = 180;
        bool cursorMovedThisTick;

        // ---- memory ----
        double favNap = -1, foodX = -1, missedHours;
        double nextSave = 60, nextTooltip;

        // ---- food bowl ----
        readonly LayeredWindow bowlWin = new LayeredWindow();
        Bitmap bowlCanvas;
        double food;
        bool bowlShown, bowlDown, bowlDragging;
        Point bowlDownPt;
        string lastBowlKey;

        // Realistic jumps reach ~5.5 body lengths. Until there is a climbing animation, a big
        // cartoon leap gets him onto tall windows too.
        double MaxJump() { return Math.Max(5.5 * S, (floorY - mon.Top) * 0.9); }

        // optional trace for testing: PixelGianni.exe --log  ->  %TEMP%\PixelGianni.log
        public static bool LogOn;
        IntPtr lastLoggedSurf = (IntPtr)(-1);
        void Log(string msg)
        {
            if (!LogOn) return;
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PixelGianni.log"),
                DateTime.Now.ToString("HH:mm:ss.f") + "  " + msg + Environment.NewLine); } catch { }
        }
        void LogSurface()
        {
            if (!LogOn || surf == lastLoggedSurf || airborne) return;
            lastLoggedSurf = surf;
            Log(surf == IntPtr.Zero ? "on taskbar x=" + (int)x : "on window " + surf + " y=" + groundY + " x=" + (int)x);
        }
        static double Clamp01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        // =====================================================================
        //  Surfaces
        // =====================================================================
        void RefreshWorld()
        {
            if (time < nextWorld) return;
            nextWorld = time + 0.3;
            world.Refresh(mon, floorY, (int)(S * 0.8), (int)(S * 0.75));
            LogSurface();
        }

        /// <summary>Keeps the grounded cat on its surface; rides along when the window moves.</summary>
        void UpdateSurface()
        {
            if (surf == IntPtr.Zero)
            {
                groundY = floorY;
                y = floorY;
                minX = tbMinX; maxX = tbMaxX;
                x = Math.Max(minX, Math.Min(maxX, x));
                return;
            }
            Rectangle r;
            if (!WinApi.Usable(surf) || !WinApi.GetFrame(surf, out r) || r.Top < mon.Top + S * 0.6) {
                Rectangle rr; bool fr = WinApi.GetFrame(surf, out rr);
                Log("fall: window unusable win=" + WinApi.IsWindow(surf) + " vis=" + WinApi.IsWindowVisible(surf) + " min=" + WinApi.IsIconic(surf)
                    + " max=" + WinApi.IsZoomed(surf) + " cloak=" + WinApi.IsCloaked(surf) + " frame=" + fr + " " + rr);
                FallOff(); return;
            }
            x += r.Left - surfLeft;            // ride along when the window is dragged
            surfLeft = r.Left;
            int shift;
            Platform p = world.Find(surf, x, r.Left, out shift);
            if (p == null)
            {
                y = groundY = r.Top;
                if (time < displacedUntil) return;      // already reacting, hold position
                // the spot got covered by another window: hop onto it if close, else fall
                Platform up = world.Above(x, r.Top, MaxJump() * 0.6);
                if (up != null) { displacedUntil = time + 1.5; Log("displaced: hop up"); Interrupt(Displaced(up)); return; }
                Log("fall: spot not on a visible edge, x=" + (int)x);
                FallOff();
                return;
            }
            groundY = r.Top;
            y = r.Top;
            double m = S * 0.35;
            minX = p.L + shift + m; maxX = p.R + shift - m;
            if (minX > maxX) minX = maxX = (p.L + p.R) / 2.0 + shift;
            x = Math.Max(minX, Math.Min(maxX, x));
        }

        void LandOn(Platform p)
        {
            Rectangle r;
            if (WinApi.GetFrame(p.Hwnd, out r)) { surfLeft = r.Left; y = r.Top; }
            else { surfLeft = p.WinLeft; y = p.Y; }
            surf = p.Hwnd;
            groundY = (int)y;
            airborne = false;
            vx = vy = 0;
        }

        void LandOnTaskbar()
        {
            surf = IntPtr.Zero;
            y = floorY;
            groundY = floorY;
            airborne = false;
            vx = vy = 0;
        }

        /// <summary>Airborne physics with landing on window tops or the taskbar.</summary>
        void Fly()
        {
            double prevY = y;
            vy += G() * dt;
            x += vx * dt;
            y += vy * dt;
            if (x < scrMinX) { x = scrMinX; vx = -vx * 0.4; }
            if (x > scrMaxX) { x = scrMaxX; vx = -vx * 0.4; }
            if (y - S * 0.8 < mon.Top) { y = mon.Top + S * 0.8; if (vy < 0) vy = 0; }
            if (vy >= 0)
            {
                Platform p = world.Landing(x, prevY, y);
                if (p != null && p.Y < floorY) { LandOn(p); return; }
                if (y >= floorY) LandOnTaskbar();
            }
        }

        void Launch(double nvx, double nvy)
        {
            vx = nvx; vy = nvy;
            airborne = true;
            surf = IntPtr.Zero;
        }

        void FallOff()
        {
            if (airborne) return;
            Launch(0, 0);
            Mark();
            Interrupt(AfterFall());
        }

        IEnumerator AfterFall()
        {
            // WaitLanded runs first (pushed by Interrupt)
            yield return Wait(0.3);
            if (rnd.NextDouble() < 0.5) Bubble("Mrow!", 1.3);
            yield return ToSit();
            yield return Groom();
        }

        IEnumerator Displaced(Platform up)
        {
            Mark();
            yield return JumpOnto(x, up.Y);
        }

        List<Platform> Reachable()
        {
            var list = new List<Platform>();
            foreach (var p in world.Plats)
            {
                double rise = groundY - p.Y;
                if (p.Hwnd != surf && rise > S * 0.4 && rise <= MaxJump() && p.R - p.L >= S * 0.8) list.Add(p);
            }
            return list;
        }

        /// <summary>Jump that lands exactly at (landX, targetY), up or down.</summary>
        IEnumerator JumpOnto(double landX, double targetY)
        {
            if (posture != Posture.Stand) yield return ToStand();
            facing = landX >= x ? 1 : -1;
            double h = y - targetY;                      // > 0 when going up
            Log("jump to y=" + (int)targetY + " rise=" + (int)h);
            // big jumps get a longer wind-up with a butt wiggle
            double crouchEnd = time + (h > 3 * S ? 0.8 : 0.3);
            while (time < crouchEnd)
            {
                SetPose(R_JUMP, 0);
                if (h > 3 * S) wiggle = (int)Math.Round(Math.Sin(time * 38) * 1.4 * k);
                yield return null;
            }
            wiggle = 0;
            double g = G();
            double apex = Math.Max(h, 0) + S * 0.35;
            double vy0 = Math.Sqrt(2 * g * apex);
            double disc = Math.Max(0, vy0 * vy0 - 2 * g * h);
            double t = (vy0 + Math.Sqrt(disc)) / g;
            Launch((landX - x) / t, -vy0);
            while (airborne) { SetPose(R_JUMP, vy < -vy0 * 0.3 ? 1 : 2); yield return null; }
            yield return Hold(R_JUMP, 3, 0.2);
            posture = Posture.Stand;
            SetPose(R_SIT, 0);
        }

        /// <summary>Walk to the edge of the current window and hop off toward towardX.</summary>
        IEnumerator GoDown(double towardX)
        {
            if (surf == IntPtr.Zero) yield break;
            double side = towardX < x ? -1 : 1;
            if (towardX >= minX && towardX <= maxX) side = (x - minX < maxX - x) ? -1 : 1;
            yield return WalkTo(side < 0 ? minX : maxX, false);
            if (surf == IntPtr.Zero) yield break;
            facing = (int)side;
            yield return Hold(R_SIT, 0, 0.4);             // peek over the edge
            yield return Hold(R_JUMP, 0, 0.2);
            double g = G(), vy0 = Math.Sqrt(2 * g * S * 0.25), T = 2 * vy0 / g;
            Launch(side * S * 0.6 / T, -vy0);
            while (airborne) { AirPose(); yield return null; }
            yield return Hold(R_JUMP, 3, 0.22);
            posture = Posture.Stand;
            SetPose(R_SIT, 0);
        }

        /// <summary>Get to x on the given surface (Zero = taskbar), jumping between windows.</summary>
        IEnumerator TravelTo(IntPtr target, double tx)
        {
            for (int step = 0; step < 6; step++)
            {
                if (surf == target && !airborne) { yield return WalkTo(tx, Math.Abs(tx - x) > 300 * k); yield break; }
                if (target == IntPtr.Zero) { yield return GoDown(tx); continue; }

                Platform p = world.Nearest(target, tx);
                Rectangle r;
                if (p == null || !WinApi.Usable(target) || !WinApi.GetFrame(target, out r)) yield break;
                int shift = r.Left - p.WinLeft;
                double L = p.L + shift + S * 0.35, R = p.R + shift - S * 0.35;
                double landX = L > R ? (L + R) / 2 : Math.Max(L, Math.Min(R, tx));
                double rise = groundY - r.Top;
                if (rise > MaxJump())
                {
                    if (surf != IntPtr.Zero) { yield return GoDown(landX); continue; }
                    yield break;                                       // too high to reach
                }
                if (rise > 3.2 * S)
                {
                    bool? left = ClimbSide(p, r);
                    if (left.HasValue) { yield return Climb(target, left.Value); continue; }
                }
                double side = landX >= x ? 1 : -1;
                double tox = Clamp(landX);
                if (rise > 0 && Math.Abs(landX - tox) < S * 0.5)
                {
                    double alt = Clamp(landX - side * S * 0.9);
                    if (Math.Abs(alt - landX) > Math.Abs(tox - landX)) tox = alt;
                }
                yield return WalkTo(tox, Math.Abs(tox - x) > 300 * k);
                if (!WinApi.GetFrame(target, out r)) yield break;
                landX += r.Left - p.WinLeft - shift;
                yield return JumpOnto(landX, r.Top);
            }
        }

        // =====================================================================
        //  Needs, rhythm, user activity
        // =====================================================================
        // Gianni's day: sleeps through most of the day, wakes up toward evening and gets
        // zoomies at night.
        static double SleepMul()
        {
            int h = DateTime.Now.Hour;
            if (h < 2) return 0.6;      // night: still zoomy
            if (h < 8) return 1.6;
            if (h < 17) return 2.0;     // daytime: mostly napping
            if (h < 19) return 1.1;     // waking up
            return 0.5;                 // evening/night: active
        }

        static double ActiveMul()
        {
            int h = DateTime.Now.Hour;
            if (h < 2) return 2.2;
            if (h < 8) return 0.7;
            if (h < 17) return 0.6;
            if (h < 19) return 1.2;
            return 2.5;
        }

        void UpdateNeeds()
        {
            double hr = dt / 3600.0;
            bool asleep = posture == Posture.Sleep;
            hunger = Clamp01(hunger + (asleep ? 0.12 : 0.3) * hr);
            social = Clamp01(social - (asleep ? 0.05 : 0.35) * hr * Personality.Cuddly);
            fun = Clamp01(fun - (asleep ? 0 : 0.45) * hr * Personality.Playful);
            if (!asleep) sleepiness = Math.Min(1, sleepiness + dt / 1500 * SleepMul() * Personality.Lazy);

            if (time >= nextSave) { nextSave = time + 60; SaveMemory(); }
            if (time >= nextTooltip && tray != null)
            {
                nextTooltip = time + 3;
                string t = "Gianni - " + Mood();
                tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
            }
        }

        string Mood()
        {
            if (posture == Posture.Sleep) return "sleeping";
            if (eating) return "eating";
            if (hunger > 0.7) return "hungry";
            if (sleepiness > 0.8) return "sleepy";
            if (social < 0.3) return "lonely";
            if (fun < 0.3) return "bored";
            if (social > 0.75 && fun > 0.5) return "happy";
            return "content";
        }

        static string Bar(double v)
        {
            int n = (int)Math.Round(Clamp01(v) * 5);
            return new string('●', n) + new string('○', 5 - n);
        }

        StatusPopup statusPopup;

        /// <summary>Small card next to Gianni (Windows notifications get muted by Focus Assist).</summary>
        void ShowStatus()
        {
            if (statusPopup == null || statusPopup.IsDisposed) statusPopup = new StatusPopup();
            int px = (int)Math.Round(x), py = (int)Math.Round(y - S * 1.4);
            statusPopup.ShowAt("Mood: " + Mood(), new[] { "Full", "Energy", "Love", "Fun" },
                new[] { 1 - hunger, 1 - sleepiness, social, fun }, px, py, mon);
        }

        bool Busy { get { return petted || playing || chasing || dragging || airborne || eating || seeking || climbing || Debug; } }

        /// <summary>Keyboard activity (from input timing only, no keys are read) and away detection.</summary>
        void UpdateUser()
        {
            var li = new WinApi.LASTINPUTINFO();
            li.cbSize = 8;
            if (!WinApi.GetLastInputInfo(ref li)) return;
            prevUserIdle = userIdle;
            userIdle = unchecked((uint)Environment.TickCount - li.dwTime) / 1000.0;
            bool input = li.dwTime != lastInputTick;
            lastInputTick = li.dwTime;
            bool keyboard = input && !cursorMovedThisTick && Control.MouseButtons == MouseButtons.None;
            typingScore = typingScore * Math.Exp(-dt / 10) + (keyboard ? 1 : 0);

            // back after being away
            if (prevUserIdle > 600 && userIdle < 2 && !Busy && !hidden)
            {
                if (posture != Posture.Sleep || rnd.NextDouble() > Personality.HeavySleeper) Interrupt(Greet(prevUserIdle));
            }

            // busy typing and he feels ignored: comes to ask for attention
            if (typingScore > 25 && social < 0.55 && time > nextAttentionOk && !Busy && !hidden && posture != Posture.Sleep)
            {
                nextAttentionOk = time + 600;
                if (rnd.NextDouble() < 0.5 * Personality.Cuddly) Interrupt(AttentionSeek());
            }
        }

        // =====================================================================
        //  Memory (survives restarts)
        // =====================================================================
        const string MemoryKey = @"Software\PixelGianni\Memory";

        void LoadMemory()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(MemoryKey))
                {
                    if (key == null) return;
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    Func<string, double, double> get = (n, d) =>
                    {
                        double v;
                        return double.TryParse(Convert.ToString(key.GetValue(n, "")), System.Globalization.NumberStyles.Float, inv, out v) ? v : d;
                    };
                    hunger = Clamp01(get("Hunger", hunger));
                    social = Clamp01(get("Social", social));
                    fun = Clamp01(get("Fun", fun));
                    sleepiness = Clamp01(get("Sleepiness", sleepiness));
                    favNap = get("FavNap", -1);
                    foodX = get("FoodX", -1);
                    food = Clamp01(get("Food", 0));
                    double last = get("LastSeen", 0);
                    if (last > 0)
                    {
                        double hours = Math.Min(48, (DateTime.UtcNow - new DateTime((long)last, DateTimeKind.Utc)).TotalHours);
                        if (hours > 0)
                        {
                            missedHours = hours;
                            hunger = Clamp01(hunger + 0.3 * hours);
                            social = Clamp01(social - 0.3 * hours);
                            fun = Clamp01(fun - 0.3 * hours);
                            if (hours > 1) sleepiness = 0.1;    // he napped while you were gone
                        }
                    }
                    bowlShown = foodX >= 0;
                }
            }
            catch { }
        }

        void SaveMemory()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(MemoryKey))
                {
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    key.SetValue("Hunger", hunger.ToString("0.###", inv));
                    key.SetValue("Social", social.ToString("0.###", inv));
                    key.SetValue("Fun", fun.ToString("0.###", inv));
                    key.SetValue("Sleepiness", sleepiness.ToString("0.###", inv));
                    key.SetValue("FavNap", favNap.ToString("0.###", inv));
                    key.SetValue("FoodX", foodX.ToString("0", inv));
                    key.SetValue("Food", food.ToString("0.###", inv));
                    key.SetValue("LastSeen", DateTime.UtcNow.Ticks.ToString(inv));
                }
            }
            catch { }
        }

        // =====================================================================
        //  New behaviours
        // =====================================================================
        IEnumerator ExploreWindow()
        {
            var opts = Reachable();
            if (opts.Count == 0) { yield return Wander(); yield break; }
            // prefer the window you are working in, then higher perches
            IntPtr fg = WinApi.GetForegroundWindow();
            Platform pick = null;
            foreach (var p in opts) if (p.Hwnd == fg && rnd.NextDouble() < 0.5) pick = p;
            if (pick == null) pick = opts[rnd.Next(opts.Count)];
            double tx = Rand(pick.L + S * 0.4, Math.Max(pick.L + S * 0.4, pick.R - S * 0.4));
            yield return TravelTo(pick.Hwnd, tx);
            if (surf != pick.Hwnd) yield break;
            FaceCursor();
            yield return Hold(R_SIT, 0, Rand(0.8, 2));      // admire the view
            if (rnd.NextDouble() < 0.5) yield return SitAWhile();
        }

        public void TestExplore() { stack.Clear(); stack.Push(ExploreWindow()); stack.Push(WaitLanded()); }

        IEnumerator JumpDown()
        {
            yield return GoDown(rnd.Next(2) == 0 ? minX - 1 : maxX + 1);
            yield return Wait(Rand(0.3, 1));
        }

        IEnumerator Greet(double awaySec)
        {
            Mark();
            if (posture == Posture.Sleep)
            {
                yield return ToLie();
                yield return Hold(R_LOAF, 2, 0.4);
                yield return Hold(R_LOAF, 0, 0.6);
                yield return Stretch();
            }
            double cx = Cursor.Position.X;
            if (surf != IntPtr.Zero && (cx < minX - S || cx > maxX + S)) yield return TravelTo(IntPtr.Zero, cx);
            else yield return WalkTo(cx, Math.Abs(cx - x) > 300 * k);
            FaceCursor();
            yield return ToSit();
            Bubble(awaySec > 3 * 3600 ? "Mrrrow!!" : "Mrrp!", 1.8);
            if (social < 0.6) { Heart(); yield return Wait(0.4); Heart(); }
            yield return Wait(Rand(2, 3));
        }

        IEnumerator AttentionSeek()
        {
            seeking = true;
            IntPtr fg = WinApi.GetForegroundWindow();
            Platform target = null;
            foreach (var p in Reachable()) if (p.Hwnd == fg && (target == null || p.R - p.L > target.R - target.L)) target = p;
            if (target == null && surf == fg) { /* already on it */ }
            else if (target != null) yield return TravelTo(fg, (target.L + target.R) / 2.0 + Rand(-S, S));
            else yield return TravelTo(IntPtr.Zero, Cursor.Position.X);
            FaceCursor();
            yield return ToSit();
            double start = time, end = time + Rand(40, 90), nextMeow = time + 0.5;
            while (time < end && social < 0.75)
            {
                if (time >= nextMeow)
                {
                    string[] m = { "Mew?", "Mrrp?", "Meow!", "Mraow?" };
                    Bubble(m[rnd.Next(m.Length)], 1.5);
                    nextMeow = time + Rand(6, 12) / Personality.Vocal;
                }
                if (time > start + 30 && posture == Posture.Sit) yield return ToLie();   // fine, I'll just lie here
                else if (posture == Posture.Sit) SetPose(R_SIT, 3);
                yield return null;
            }
            seeking = false;
        }

        IEnumerator AskForFood()
        {
            if (bowlShown && food > 0.05) { yield return GoEat(); yield break; }
            if (bowlShown)
            {
                double side = foodX >= x ? 1 : -1;
                yield return TravelTo(IntPtr.Zero, foodX - side * S * 0.55);
                facing = foodX >= x ? 1 : -1;
            }
            else
            {
                yield return TravelTo(IntPtr.Zero, Cursor.Position.X);
                FaceCursor();
            }
            yield return ToSit();
            double end = time + Rand(20, 40), nextMeow = time;
            while (time < end)
            {
                if (bowlShown && food > 0.05) { yield return GoEat(); yield break; }
                if (time >= nextMeow) { FishBubble(); nextMeow = time + Rand(5, 9) / Personality.Vocal; }
                SetPose(R_SIT, 3);
                yield return null;
            }
        }

        IEnumerator GoEat()
        {
            eating = true;
            double side = foodX >= x ? 1 : -1;
            yield return TravelTo(IntPtr.Zero, foodX - side * 92 * scale * RowMul[R_EAT]);   // mouth over the dish centre
            facing = foodX >= x ? 1 : -1;
            yield return ToStand();
            hurry = false;
            yield return Hold(R_EAT, 0, 0.25);
            int[] chew = { 1, 2, 3, 2 };
            double start = time, end = time + Rand(6, 10), nextNom = time + 0.8;
            while (time < end && food > 0)
            {
                SetPose(R_EAT, chew[((int)((time - start) * 5)) % 4]);
                if (bowlShown) bowlWin.KeepOnTop();
                food = Math.Max(0, food - dt / 8);
                hunger = Math.Max(0, hunger - dt / 5);
                if (time >= nextNom) { nextNom = time + Rand(1.2, 2.2); AddPart(5, "nom", 1.2, facing * 8 * k, -22 * k, facing * S * 0.1, 0); }
                yield return null;
            }
            bobY = 0;
            eating = false;
            if (food <= 0) hunger = Math.Min(hunger, 0.1);
            yield return ToSit();
            yield return Groom();                          // lick lips, wash face
        }

        public void Feed()
        {
            if (!bowlShown)
            {
                double bx0 = surf == IntPtr.Zero ? x + facing * S * 1.2 : Cursor.Position.X;
                foodX = Math.Max(tbMinX, Math.Min(tbMaxX, bx0));
                bowlShown = true;
            }
            food = 1;
            lastBowlKey = null;
            SaveMemory();
            if (!Debug && !dragging)
            {
                Interrupt(ComeForFood());
            }
        }

        IEnumerator ComeForFood()
        {
            // food is the one thing that always wakes him up, and he runs for it
            Mark();
            if (posture == Posture.Sleep) yield return ToLie();
            if (rnd.NextDouble() < 0.6) Bubble("Mrrp!!", 1.2);
            hurry = true;
            yield return GoEat();
        }

        // =====================================================================
        //  Food bowl window
        // =====================================================================
        static readonly string[] BowlPix =
        {
            // low dish: the rim sits at mouth height when Gianni eats with his chin down
            "...kkkkkkkkkkkkkk...",
            "..kkkkkkkkkkkkkkkk..",
            "OOOOOOOOOOOOOOOOOOOO",
            ".OLLWLLLLLLLLLLLLLO.",
            "..OOOOOOOOOOOOOOOO..",
        };

        void InitBowl()
        {
            bowlWin.Cursor = Cursors.Hand;
            bowlWin.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { bowlDown = true; bowlDragging = false; bowlDownPt = Cursor.Position; } };
            bowlWin.MouseUp += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (bowlDown && !bowlDragging) Feed();
                    if (bowlDragging) SaveMemory();
                    bowlDown = bowlDragging = false;
                }
                else if (e.Button == MouseButtons.Right)
                {
                    Native.SetForegroundWindow(bowlWin.Handle);
                    menu.Show(Cursor.Position);
                }
            };
        }

        void UpdateBowl()
        {
            if (!bowlShown) return;
            if (bowlDown)
            {
                Point c = Cursor.Position;
                if ((Control.MouseButtons & MouseButtons.Left) == 0) { if (bowlDragging) SaveMemory(); bowlDown = bowlDragging = false; }
                else if (bowlDragging || Math.Abs(c.X - bowlDownPt.X) > 5)
                {
                    bowlDragging = true;
                    foodX = Math.Max(tbMinX, Math.Min(tbMaxX, c.X));
                }
            }
            if (hidden) return;
            int px = Math.Max(2, (int)Math.Round(S / 38.0));
            int bw = BowlPix[0].Length * px, bh = BowlPix.Length * px;
            int wx = (int)Math.Round(foodX) - bw / 2;
            int wy = floorY + SinkPx(R_WALK) - bh;
            int kib = (int)Math.Ceiling(food * 14);
            string key = wx + "," + wy + "," + kib + "," + px;
            if (key == lastBowlKey) return;
            lastBowlKey = key;
            if (bowlCanvas == null || bowlCanvas.Width != bw || bowlCanvas.Height != bh)
            {
                if (bowlCanvas != null) bowlCanvas.Dispose();
                bowlCanvas = new Bitmap(bw, bh, PixelFormat.Format32bppArgb);
            }
            using (var g = Graphics.FromImage(bowlCanvas))
            using (var o = new SolidBrush(Color.FromArgb(46, 36, 66)))
            using (var l = new SolidBrush(Color.FromArgb(170, 214, 240)))
            using (var b = new SolidBrush(Color.FromArgb(84, 140, 204)))
            using (var w = new SolidBrush(Color.FromArgb(220, 240, 255)))
            using (var k1 = new SolidBrush(Color.FromArgb(166, 104, 48)))
            using (var k2 = new SolidBrush(Color.FromArgb(120, 72, 32)))
            {
                g.Clear(Color.Transparent);
                for (int r = 0; r < BowlPix.Length; r++)
                    for (int c = 0; c < BowlPix[0].Length; c++)
                    {
                        char ch = BowlPix[r][c];
                        Brush br = null;
                        if (ch == 'O') br = o; else if (ch == 'L') br = l; else if (ch == 'B') br = b; else if (ch == 'W') br = w;
                        else if (ch == 'k')
                        {
                            // kibble fills from the middle outward as food increases
                            int half = BowlPix[0].Length / 2;
                            int fromMid = Math.Abs(c * 2 - (BowlPix[0].Length - 1)) / 2;
                            int fill = kib * half / 14;
                            if (kib > 0 && fromMid < (r == 0 ? fill - 2 : fill)) br = (r + c) % 2 == 0 ? k1 : k2;
                        }
                        if (br != null) g.FillRectangle(br, c * px, r * px, px, px);
                    }
            }
            if (!bowlWin.Visible) bowlWin.Show();
            bowlWin.Present(bowlCanvas, wx, wy, 255);
        }

        // =====================================================================
        //  Extra particles
        // =====================================================================
        static readonly string[] FishPix = { "..XXXX..X", ".XXXXXXXX", "XOXXXXXX.", ".XXXXXXXX", "..XXXX..X" };

        void FishBubble() { parts.RemoveAll(p => p.Kind == 2 || p.Kind == 4); AddPart(4, null, 1.8, 0, 0, 0, 0); meowStart = time; }

        void DrawFishBubble(Graphics g, Particle p, int a)
        {
            PointF hp = HeadPoint();
            int px = Math.Max(2, (int)Math.Round(S / 45.0));
            float bw = 9 * px + 10, bh = 5 * px + 8;
            float cx = Math.Max(bw / 2 + 1, Math.Min(W - bw / 2 - 1, hp.X));
            float bottom = Math.Max(bh + 6, hp.Y - S * 0.14f);
            var rect = new RectangleF(cx - bw / 2, bottom - bh, bw, bh);
            Color ink = Color.FromArgb(a, 70, 44, 30);
            using (var path = RoundRect(rect, bh * 0.4f))
            using (var fill = new SolidBrush(Color.FromArgb(a, 255, 252, 245)))
            using (var pen = new Pen(ink, 1.6f))
            using (var fish = new SolidBrush(Color.FromArgb(a, 110, 160, 205)))
            using (var eye = new SolidBrush(ink))
            {
                var tail = new[] { new PointF(cx - 4, bottom - 1), new PointF(cx + 4, bottom - 1), new PointF(cx, bottom + 6) };
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
                g.FillPolygon(fill, tail);
                g.DrawLine(pen, tail[0], tail[2]);
                g.DrawLine(pen, tail[1], tail[2]);
                float ox = rect.Left + 5, oy = rect.Top + 4;
                for (int r = 0; r < FishPix.Length; r++)
                    for (int c = 0; c < 9; c++)
                    {
                        char ch = FishPix[r][c];
                        if (ch == 'X') g.FillRectangle(fish, ox + c * px, oy + r * px, px, px);
                        else if (ch == 'O') g.FillRectangle(eye, ox + c * px, oy + r * px, px, px);
                    }
            }
        }
    }

    /// <summary>Borderless, non-activating card that shows Gianni's needs for a few seconds.</summary>
    class StatusPopup : Form
    {
        readonly Timer timer = new Timer();
        readonly Font titleFont = new Font("Segoe UI Semibold", 10.5f);
        readonly Font font = new Font("Segoe UI", 10f);
        string mood = "";
        string[] names = new string[0];
        double[] values = new double[0];
        int rowH, labelW, dot;

        public StatusPopup()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(255, 250, 240);
            DoubleBuffered = true;
            timer.Interval = 6000;
            timer.Tick += delegate { timer.Stop(); Hide(); };
            Click += delegate { Hide(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80 | 0x08000000 | 0x8;   // tool window, no-activate, topmost
                return cp;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            var ink = Color.FromArgb(60, 45, 30);
            using (var b = new SolidBrush(ink))
            using (var fill = new SolidBrush(Color.FromArgb(200, 130, 60)))
            using (var ring = new Pen(Color.FromArgb(200, 170, 130), 1.5f))
            {
                int pad = 12, yy = 10;
                g.DrawString("Gianni", titleFont, b, pad, yy); yy += rowH;
                g.DrawString(mood, font, b, pad, yy); yy += rowH + 4;
                for (int i = 0; i < names.Length; i++)
                {
                    g.DrawString(names[i], font, b, pad, yy);
                    int n = (int)Math.Round(Math.Max(0, Math.Min(1, values[i])) * 5);
                    for (int d = 0; d < 5; d++)
                    {
                        var rc = new RectangleF(pad + labelW + d * (dot + 5), yy + (rowH - dot) / 2f, dot, dot);
                        if (d < n) g.FillEllipse(fill, rc); else g.DrawEllipse(ring, rc);
                    }
                    yy += rowH;
                }
            }
            using (var pen = new Pen(Color.FromArgb(150, 110, 70), 2))
                g.DrawRectangle(pen, 1, 1, Width - 2, Height - 2);
        }

        public void ShowAt(string mood, string[] names, double[] values, int cx, int bottom, Rectangle mon)
        {
            this.mood = mood; this.names = names; this.values = values;
            using (var g = CreateGraphics())
            {
                rowH = (int)Math.Ceiling(g.MeasureString("Ag", font).Height) + 2;
                labelW = 0;
                foreach (var nm in names) labelW = Math.Max(labelW, (int)Math.Ceiling(g.MeasureString(nm, font).Width));
                labelW += 10;
                dot = (int)Math.Round(rowH * 0.5);
                int w = Math.Max(12 + labelW + 5 * (dot + 5) + 8, (int)g.MeasureString(mood, font).Width + 30);
                Size = new Size(w, 10 + rowH * (names.Length + 2) + 4 + 10);
            }
            int lx = Math.Max(mon.Left + 4, Math.Min(mon.Right - Width - 4, cx - Width / 2));
            int ly = Math.Max(mon.Top + 4, bottom - Height);
            Location = new Point(lx, ly);
            if (!Visible) Show();
            Invalidate();
            timer.Stop(); timer.Start();
        }
    }
}
