// Behaviours that use the animations from sheets 2 and 3: kneading, yawning, belly up,
// paw swats, turning around, climbing windows, falling, being held, eating, meowing.
using System;
using System.Collections;
using System.Drawing;
using System.Windows.Forms;

namespace PixelGianni
{
    partial class Cat
    {
        double meowStart = -10, blinkUntil, nextBlink = 3;
        bool climbing, hurry;

        static bool IsMeow(string t)
        {
            string l = t.ToLowerInvariant();
            return l.StartsWith("m") || l.StartsWith("hs");     // Meow, Mew, Mrrp, Mrow, Mraow, Hsss
        }

        /// <summary>Small automatic touches on top of whatever pose is set: mouth moves while
        /// a meow bubble is up, and occasional blinks while sitting or loafing.</summary>
        void IdleOverlay(ref int r, ref int f)
        {
            if (Debug) return;
            bool sitting = posture == Posture.Sit && ((r == R_SIT && f == 3) || r == R_SITIDLE || r == R_LOOKUP);
            double mt = time - meowStart;
            if (sitting && mt >= 0 && mt < 0.7)
            {
                r = R_MEOW;
                f = mt < 0.12 ? 1 : mt < 0.5 ? 2 : mt < 0.62 ? 1 : 3;
                return;
            }
            if (time >= nextBlink) { nextBlink = time + Rand(2.5, 6); blinkUntil = time + 0.16; }
            if (time < blinkUntil)
            {
                if (r == R_SIT && f == 3 && posture == Posture.Sit) { r = R_SITIDLE; f = 2; }
                else if (r == R_SITIDLE && f == 0) f = 2;
                else if (r == R_LOAF && f == 0) f = 2;
            }
        }

        bool CursorAbove()
        {
            Point c = Cursor.Position;
            return c.Y < groundY - S * 1.2 && c.Y > groundY - S * 7 && Math.Abs(c.X - x) < S * 2.5;
        }

        /// <summary>Pose while in the air: jumping up, gliding, or tumbling on a long fall.</summary>
        void AirPose()
        {
            if (vy < 0) SetPose(R_JUMP, 1);
            else if (vy > 650 * k) SetPose(R_FALL, ((int)(time * 7)) % 4);
            else SetPose(R_JUMP, 2);
        }

        // =====================================================================
        //  Small actions
        // =====================================================================
        IEnumerator Yawn()
        {
            yield return ToSit();
            yield return Play(R_YAWN, new[] { 0, 1 }, 6);
            yield return Hold(R_YAWN, 2, 0.9);
            yield return Play(R_YAWN, new[] { 1, 3 }, 6);
            SetPose(R_SIT, 3);
        }

        IEnumerator Swat(int times)
        {
            yield return ToStand();
            for (int i = 0; i < times; i++)
            {
                yield return Play(R_SWAT, new[] { 0, 1, 2 }, 12);
                yield return Hold(R_SWAT, 2, 0.08);
                yield return Play(R_SWAT, new[] { 3, 0 }, 10);
            }
            SetPose(R_SIT, 0);
        }

        /// <summary>Turn around while lying (there are only lying turn frames).</summary>
        IEnumerator TurnLying()
        {
            if (posture != Posture.Lie) { facing = -facing; yield break; }
            yield return Play(R_TURN, new[] { 0, 1, 2, 3 }, 6);
            facing = -facing;
            SetPose(R_LOAF, 0);
        }

        // =====================================================================
        //  Longer behaviours
        // =====================================================================
        /// <summary>Gianni is a heavy kneader: once he starts he goes to town.</summary>
        IEnumerator Knead(double minDur, double maxDur, bool thenSleep)
        {
            yield return ToLie();
            if ((Cursor.Position.X >= x ? 1 : -1) != facing && rnd.NextDouble() < 0.5) yield return TurnLying();
            double end = time + Rand(minDur, maxDur);
            double nextHeart = time + 1.5;
            if (rnd.NextDouble() < 0.5) Bubble("purr~", 1.6);
            int i = 0;
            while (time < end)
            {
                SetPose(R_KNEAD, i++ & 3);
                double step = time + 1.0 / 5.5;
                while (time < step) yield return null;
                if (time >= nextHeart) { Heart(); nextHeart = time + Rand(1.5, 3); }
                social = Clamp01(social + 0.002);
            }
            SetPose(R_LOAF, 0);
            if (thenSleep) yield return SleepB();
        }

        IEnumerator KneadB() { return Knead(12 * Personality.Kneader / 2, 35 * Personality.Kneader / 2, rnd.NextDouble() < 0.5 * Personality.Lazy); }

        IEnumerator BellyUp()
        {
            yield return ToLie();
            double end = time + Rand(4, 10);
            int[] seq = { 0, 1, 2, 3, 2, 1 };
            int i = 0;
            while (time < end) yield return Hold(R_BELLY, seq[i++ % seq.Length], Rand(0.25, 0.5));
            SetPose(R_LOAF, 0);
            yield return Wait(Rand(1, 3));
        }

        // =====================================================================
        //  Climbing tall windows
        // =====================================================================
        /// <summary>Which side of the window to climb (true = left side), or null if neither works.</summary>
        bool? ClimbSide(Platform p, Rectangle r)
        {
            if (r.Bottom < groundY - S * 1.5) return null;           // window ends too high above the floor
            int shift = r.Left - p.WinLeft;
            double lx = r.Left - S * 0.22, rx = r.Right + S * 0.22;
            bool leftOk = p.L + shift <= r.Left + 3 && lx >= minX && lx <= maxX;
            bool rightOk = p.R + shift >= r.Right - 3 && rx >= minX && rx <= maxX;
            if (leftOk && rightOk) return Math.Abs(x - lx) <= Math.Abs(x - rx);
            if (leftOk) return true;
            if (rightOk) return false;
            return null;
        }

        IEnumerator Climb(IntPtr target, bool leftSide)
        {
            Rectangle r;
            if (!WinApi.GetFrame(target, out r)) yield break;
            int side = leftSide ? 1 : -1;                              // facing the window
            double sx = leftSide ? r.Left - S * 0.22 : r.Right + S * 0.22;
            yield return WalkTo(sx, Math.Abs(sx - x) > 300 * k);
            if (Math.Abs(x - sx) > 6) yield break;
            facing = side;
            yield return ToStand();
            yield return Play(R_REACH, new[] { 0, 1 }, 6);
            climbing = true;
            surf = IntPtr.Zero;
            Log("climb up " + (int)(groundY - r.Top) + "px");
            double speed = 170 * k, phase = 0;
            while (true)
            {
                if (!WinApi.Usable(target) || !WinApi.GetFrame(target, out r)) { climbing = false; Launch(0, 0); yield break; }
                int f = (int)phase & 1, i = R_CLIMB * 4 + f;
                SetPose(R_CLIMB, f);
                // body flat against the window's side (follows the window if it moves)
                x = leftSide ? r.Left - padX - rightX[i] + W / 2
                             : r.Right - padX - (FW - rightX[i]) + W / 2;
                double reachTop = r.Top + footY[i] - topY[i] - SinkPx(R_CLIMB);   // paws at the top edge
                if (y <= reachTop) break;
                y = Math.Max(reachTop, y - speed * dt);
                phase += dt * 4;
                yield return null;
            }
            // pull up over the edge
            for (int f = 0; f < 4; f++)
            {
                double end = time + (f == 3 ? 0.35 : 0.22);
                while (time < end)
                {
                    if (!WinApi.Usable(target) || !WinApi.GetFrame(target, out r)) { climbing = false; Launch(0, 0); yield break; }
                    y = r.Top;
                    x = (leftSide ? r.Left : r.Right) + side * S * (0.12 * f - 0.1);
                    SetPose(R_LEDGE, f);
                    yield return null;
                }
            }
            climbing = false;
            if (!WinApi.GetFrame(target, out r)) { Launch(0, 0); yield break; }
            surf = target; surfLeft = r.Left; groundY = r.Top; y = r.Top;
            posture = Posture.Lie;
            SetPose(R_LOAF, 0);
        }
    }
}
