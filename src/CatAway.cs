// "Send Gianni away": the cat leaves but the tray icon stays (greyed out), so he can be
// brought back with one click. Running the exe again also brings him back.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace PixelGianni
{
    partial class Cat
    {
        bool away;
        Icon trayIcon, awayIcon;
        ContextMenuStrip awayMenu;

        void BuildAwayMenu()
        {
            trayIcon = tray.Icon;
            awayIcon = MakeAwayIcon(trayIcon);
            awayMenu = new ContextMenuStrip();
            var back = new ToolStripMenuItem("Bring Gianni back");
            back.Font = new Font(back.Font, FontStyle.Bold);
            back.Click += delegate { ComeBack(); };
            awayMenu.Items.Add(back);
            var startup = new ToolStripMenuItem("Start with Windows");
            startup.Click += delegate { SetStartup(!GetStartup()); };
            awayMenu.Items.Add(startup);
            awayMenu.Items.Add(new ToolStripSeparator());
            awayMenu.Items.Add("Quit completely", null, delegate { Quit(); });
            awayMenu.Opening += delegate { startup.Checked = GetStartup(); };

            tray.MouseClick += (s, e) => { if (away && e.Button == MouseButtons.Left) ComeBack(); };
        }

        static Icon MakeAwayIcon(Icon src)
        {
            try
            {
                using (var bmp = src.ToBitmap())
                using (var grey = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppArgb))
                {
                    var cm = new ColorMatrix(new[]
                    {
                        new float[] { 0.3f, 0.3f, 0.3f, 0, 0 },
                        new float[] { 0.59f, 0.59f, 0.59f, 0, 0 },
                        new float[] { 0.11f, 0.11f, 0.11f, 0, 0 },
                        new float[] { 0, 0, 0, 0.55f, 0 },
                        new float[] { 0, 0, 0, 0, 1 },
                    });
                    using (var ia = new ImageAttributes())
                    using (var g = Graphics.FromImage(grey))
                    {
                        ia.SetColorMatrix(cm);
                        g.DrawImage(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height), 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel, ia);
                    }
                    return Icon.FromHandle(grey.GetHicon());
                }
            }
            catch { return src; }
        }

        /// <summary>Hide everything and stop ticking. Needs drift as if the app was closed.</summary>
        void SendAway()
        {
            if (away) return;
            if (Debug) SetDebug(false);
            stack.Clear();
            parts.Clear();
            dragging = airborne = climbing = false;
            petted = playing = chasing = eating = seeking = hurry = false;
            SaveMemory();
            timer.Stop();
            away = true;
            Win.Hide();
            ballActive = false; ballWin.Hide();
            bowlWin.Hide();
            if (statusPopup != null && !statusPopup.IsDisposed) statusPopup.Hide();
            tray.Icon = awayIcon;
            tray.Text = "Gianni is away - click to bring him back";
            tray.ContextMenuStrip = awayMenu;
        }

        void ComeBack()
        {
            if (!away) return;
            away = false;
            LoadMemory();                                     // applies the time he was away
            tray.Icon = trayIcon;
            tray.Text = "Pixel Gianni";
            tray.ContextMenuStrip = menu;
            UpdateFloor();
            surf = IntPtr.Zero; minX = tbMinX; maxX = tbMaxX;
            x = minX + rnd.NextDouble() * (maxX - minX);
            y = floorY - 320 * k;
            vx = vy = 0;
            airborne = true;
            groundY = floorY;
            posture = Posture.Stand;
            hidden = false;
            lastKey = null; lastBowlKey = null;
            Win.Show();
            stack.Push(Entrance());
            timer.Start();
        }

        /// <summary>Start with only the tray icon (--away).</summary>
        public void StartAway() { SendAway(); }

        /// <summary>Someone ran the exe again: bring him back, or call him over if he's here.</summary>
        public void Wake()
        {
            if (away) ComeBack();
            else Interrupt(ComeHere());
        }
    }
}
