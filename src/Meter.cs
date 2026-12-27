using System;
using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class Meter
{
    // Use the most recent five valid Bluetooth battery samples.
    internal sealed class Filter
    {
        readonly int[] samples = new int[5], sorted = new int[5];
        int pos, count;
        internal int Level = -1;
        public void Observe(byte[] report)
        {
            if (report.Length != 11 || report[0] != 3 || report[10] > 100)
                return;
            samples[pos] = report[10];
            pos = (pos + 1) % 5;
            if (count < 5)
                count++;
            Array.Copy(samples, sorted, count);
            Array.Sort(sorted, 0, count);
            Level = sorted[count / 2];
        }
    }

    internal static volatile int Percent = -1;
    internal static volatile string Status = "Waiting for Bluetooth";
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);
    static Icon Draw(int n)
    {
        string text = n < 0 ? "BT" : n.ToString();
        using (var b = new Bitmap(64, 64))
        using (var g = Graphics.FromImage(b))
        using (var font = new Font("Segoe UI", text.Length > 2 ? 28 : 37, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        }

        )
        {
            g.Clear(n < 0 ? Color.DimGray : n <= 15 ? Color.Firebrick : Color.FromArgb(15, 104, 86));
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.DrawString(text, font, Brushes.White, new RectangleF(-3, 0, 70, 64), format);
            var raw = b.GetHicon();
            try
            {
                using (var icon = Icon.FromHandle(raw))
                    return (Icon)icon.Clone();
            }
            finally
            {
                DestroyIcon(raw);
            }
        }
    }

    internal static void Show(EventWaitHandle stop, Thread bridge)
    {
        using (var menu = new ContextMenuStrip())
        using (var tray = new NotifyIcon())
        using (var timer = new System.Windows.Forms.Timer())
        {
            menu.Items.Add("Exit", null, delegate
            {
                stop.Set();
            });
            tray.ContextMenuStrip = menu;
            int last = -2;
            Icon current = null;
            timer.Interval = 500;
            timer.Tick += delegate
            {
                if (stop.WaitOne(0) || !bridge.IsAlive)
                {
                    Application.ExitThread();
                    return;
                }

                int n = Percent;
                if (n != last)
                {
                    var previous = current;
                    current = Draw(n);
                    tray.Icon = current;
                    last = n;
                    if (previous != null)
                        previous.Dispose();
                    tray.Visible = true;
                }

                tray.Text = "8BitDo " + (n < 0 ? "" : n + "% | ") + Status;
            };
            try
            {
                timer.Start();
                Application.Run();
            }
            finally
            {
                tray.Visible = false;
                if (current != null)
                    current.Dispose();
                stop.Set();
            }
        }
    }
}
