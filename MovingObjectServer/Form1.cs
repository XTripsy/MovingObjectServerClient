using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Timer = System.Windows.Forms.Timer;
using System.Windows.Forms;

namespace MovingObjectServer
{
    public partial class Form1 : Form
    {
        // UI & render
        private readonly System.Windows.Forms.Timer timer;
        private Rectangle rect = new Rectangle(10, 40, 80, 60);
        private int vx = 5; // kecepatan horizontal
        private readonly Pen redPen = new Pen(Color.Red, 3f);
        private readonly Brush blueFill = new SolidBrush(Color.RoyalBlue);

        // Networking
        private TcpListener listener;
        private readonly List<TcpClient> clients = new List<TcpClient>();
        private readonly CancellationTokenSource cts = new CancellationTokenSource();
        private const int PORT = 5000;

        public Form1()
        {
            Text = "MovingObject Server (Data Push)";
            ClientSize = new Size(640, 360);
            DoubleBuffered = true; // kurangi flicker saat paint

            // Timer ~30 FPS
            timer = new Timer { Interval = 33, Enabled = true };
            timer.Tick += timer_Tick;

            Load += Form1_Load;
            FormClosing += Form1_FormClosing;
            Paint += Form1_Paint;
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            // Start listener
            listener = new TcpListener(IPAddress.Any, PORT);
            listener.Start();
            Text = $"Server listening on 0.0.0.0:{PORT}";

            // Loop terima klien
            _ = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    try
                    {
                        var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                        lock (clients) clients.Add(client);
                        BeginInvoke((Action)(() => Text = $"Client count: {clients.Count} | Port {PORT}"));
                    }
                    catch { /* ignore on closing */ }
                }
            }, cts.Token);
        }

        private void timer_Tick(object sender, EventArgs e)
        {
            // Update posisi
            rect.X += vx;
            if (rect.Right >= ClientSize.Width || rect.Left <= 0) vx = -vx;

            // Gambar ke layar
            Invalidate();

            // Render off-screen → PNG → broadcast
            using (var bmp = new Bitmap(ClientSize.Width, ClientSize.Height))
            using (var g = Graphics.FromImage(bmp))
            using (var ms = new MemoryStream())
            {
                g.Clear(Color.White);
                g.DrawRectangle(redPen, rect);
                g.FillRectangle(blueFill, rect);

                // encode PNG
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                var payload = ms.ToArray();
                Broadcast(payload);
            }
        }

        private void Broadcast(byte[] payload)
        {
            // length-prefix (4 byte, little endian)
            var len = BitConverter.GetBytes(payload.Length);

            List<TcpClient> dead = null;
            lock (clients)
            {
                foreach (var c in clients)
                {
                    try
                    {
                        var ns = c.GetStream();
                        ns.Write(len, 0, len.Length);
                        ns.Write(payload, 0, payload.Length);
                        ns.Flush();
                    }
                    catch
                    {
                        if (dead == null) dead = new List<TcpClient>();
                        dead.Add(c);
                    }
                }

                if (dead != null)
                {
                    foreach (var d in dead) { try { d.Close(); } catch { } clients.Remove(d); }
                    BeginInvoke((Action)(() => Text = $"Client count: {clients.Count} | Port {PORT}"));
                }
            }
        }

        private void Form1_Paint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(Color.White);
            g.DrawRectangle(redPen, rect);
            g.FillRectangle(blueFill, rect);
        }

        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            cts.Cancel();
            try { listener?.Stop(); } catch { }

            lock (clients)
            {
                foreach (var c in clients) { try { c.Close(); } catch { } }
                clients.Clear();
            }

            timer.Stop();
            redPen.Dispose();
            blueFill.Dispose();
        }
    }
}
