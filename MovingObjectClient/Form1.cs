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
using System.Windows.Forms;

namespace MovingObjectClient
{
    public partial class Form1 : Form
    {
        private TextBox tbIP;
        private Button btnConnect;
        private PictureBox picture;
        private Label lbl;

        private TcpClient client;
        private readonly CancellationTokenSource cts = new CancellationTokenSource();
        private const int PORT = 5000;

        public Form1()
        {
            Text = "MovingObject Client";
            ClientSize = new Size(720, 420);
            DoubleBuffered = true;

            tbIP = new TextBox { Left = 12, Top = 12, Width = 140, Text = "127.0.0.1" };
            btnConnect = new Button { Left = 160, Top = 10, Width = 90, Text = "Connect" };
            lbl = new Label { Left = 260, Top = 14, AutoSize = true, Text = $"Port {PORT}" };
            picture = new PictureBox { Left = 12, Top = 44, Width = 696, Height = 360, BorderStyle = BorderStyle.FixedSingle, SizeMode = PictureBoxSizeMode.Zoom };

            Controls.Add(tbIP);
            Controls.Add(btnConnect);
            Controls.Add(lbl);
            Controls.Add(picture);

            btnConnect.Click += btnConnect_Click;
            FormClosing += Form1_FormClosing;
        }

        private async void btnConnect_Click(object sender, EventArgs e)
        {
            try
            {
                btnConnect.Enabled = false;
                client = new TcpClient();
                await client.ConnectAsync(IPAddress.Parse(tbIP.Text), PORT);
                Text = "Connected. Receiving...";

                _ = Task.Run(() => ReceiveLoop(cts.Token));
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Connect failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                btnConnect.Enabled = true;
            }
        }

        private async Task ReceiveLoop(CancellationToken token)
        {
            try
            {
                var ns = client.GetStream();
                var lenBuf = new byte[4];

                while (!token.IsCancellationRequested)
                {
                    // 1) baca panjang (4 byte)
                    await ReadExact(ns, lenBuf, 4, token).ConfigureAwait(false);
                    int len = BitConverter.ToInt32(lenBuf, 0);
                    if (len <= 0 || len > 50_000_000) throw new IOException("Invalid frame length");

                    // 2) baca payload
                    var buf = new byte[len];
                    await ReadExact(ns, buf, len, token).ConfigureAwait(false);

                    // 3) decode & tampilkan
                    using (var ms = new MemoryStream(buf))
                    using (var img = Image.FromStream(ms))
                    {
                        // clone agar bisa Dispose img
                        var frame = (Image)img.Clone();
                        BeginInvoke((Action)(() =>
                        {
                            var old = picture.Image;
                            picture.Image = frame;
                            old?.Dispose();
                        }));
                    }
                }
            }
            catch (Exception ex)
            {
                BeginInvoke((Action)(() =>
                {
                    Text = "Disconnected";
                    MessageBox.Show(ex.Message, "Receive error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    btnConnect.Enabled = true;
                }));
            }
        }

        private static async Task ReadExact(NetworkStream ns, byte[] buffer, int size, CancellationToken token)
        {
            int off = 0;
            while (off < size)
            {
                int n = await ns.ReadAsync(buffer, off, size - off, token).ConfigureAwait(false);
                if (n <= 0) throw new IOException("Remote closed");
                off += n;
            }
        }

        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            cts.Cancel();
            try { client?.Close(); } catch { }
        }
    }
}
