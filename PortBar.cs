using System.Diagnostics;
using System.Runtime.InteropServices;

sealed class PortBar : Form
{
    sealed class PortInput : TextBox
    {
        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg != 0x000F || TextLength != 0 || Focused) return;
            using var graphics = CreateGraphics();
            TextRenderer.DrawText(graphics, "Port", Font, ClientRectangle, Color.Gainsboro,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    readonly PortInput port = new() { MaxLength = 5, AccessibleName = "Port TCP" };
    readonly Button stop = new() { Text = "\uE71A", AccessibleName = "Arrêter le processus" };
    readonly Button share = new() { Text = "\uE71B", AccessibleName = "Créer un tunnel public" };
    readonly System.Windows.Forms.Timer follow = new() { Interval = 350 };
    readonly ToolTip hint = new();
    Process? tunnel;
    Process? target;
    CancellationTokenSource? connection;
    int activePort;
    Microsoft.Win32.SafeHandles.SafeFileHandle? lifetime;
    long nextCheck;
    const int ExtendedStyle = -20;
    const int AlwaysOnTop = 8;
    const int PreviousWindow = 3;
    const uint KeepBoundsAndFocus = 0x0013;
    static readonly IntPtr TopmostWindow = new(-1);
    static readonly IntPtr NormalWindow = new(-2);

    [StructLayout(LayoutKind.Sequential)]
    struct BoundsRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr window, out BoundsRect rect);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int WindowStyle(IntPtr window, int index);
    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr window, int command);
    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    public static void Start()
    {
        var thread = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            using var bar = new PortBar();
            bar.follow.Start();
            Application.Run();
        }) { IsBackground = true, Name = "Port controls" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var options = base.CreateParams;
            const int toolWindow = 0x80;
            const int appWindow = 0x40000;
            options.ExStyle = (options.ExStyle | toolWindow) & ~appWindow;
            return options;
        }
    }

    PortBar()
    {
        Text = "Ports du PC de dev";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.FromArgb(30, 33, 39);
        Font = new Font("Segoe UI", 9);
        port.BackColor = Color.FromArgb(46, 51, 60);
        port.ForeColor = Color.White;
        port.BorderStyle = BorderStyle.FixedSingle;
        port.TextAlign = HorizontalAlignment.Center;
        foreach (var button in new[] { stop, share })
        {
            button.Font = new Font("Segoe Fluent Icons", 11);
            button.Padding = Padding.Empty;
            button.UseCompatibleTextRendering = false;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.Cursor = Cursors.Hand;
        }
        stop.BackColor = Color.FromArgb(75, 44, 49);
        stop.ForeColor = Color.FromArgb(255, 194, 181);
        share.BackColor = Color.FromArgb(38, 61, 98);
        share.ForeColor = Color.FromArgb(197, 225, 255);
        Controls.AddRange([port, stop, share]);
        hint.SetToolTip(stop, "Arrêter le processus qui écoute sur ce port TCP");
        hint.SetToolTip(share, "Partager le service HTTP et copier son lien public");
        stop.Click += (_, _) => Run(false);
        share.Click += (_, _) => Run(true);
        follow.Tick += (_, _) => Follow();
    }

    void Follow()
    {
        var host = Glass.Widget;
        if (tunnel != null && (tunnel.HasExited || target!.HasExited || host == IntPtr.Zero))
            CloseTunnel();
        if (tunnel != null && Environment.TickCount64 >= nextCheck)
        {
            nextCheck = Environment.TickCount64 + 2000;
            try { Ports.Verify(target!, activePort, true); }
            catch (Exception) { CloseTunnel(); }
        }
        if (host == IntPtr.Zero || !IsWindowVisible(host) || IsIconic(host) || !GetWindowRect(host, out var bounds))
        {
            Hide();
            return;
        }

        int width = bounds.Right - bounds.Left;
        if (width < 300) { Hide(); return; }
        int height = Math.Max(port.PreferredHeight, width * 6 / 100);
        int left = bounds.Left + width * 54 / 100;
        int top = bounds.Bottom - width * 163 / 1000;
        int length = width * 38 / 100;
        if (Bounds != new Rectangle(left, top, length, height))
        {
            SetBounds(left, top, length, height);
            port.SetBounds(0, (height - port.PreferredHeight) / 2, length * 43 / 100, port.PreferredHeight);
            stop.SetBounds(length * 45 / 100, 0, length * 26 / 100, height);
            share.SetBounds(length * 73 / 100, 0, length * 27 / 100, height);
        }
        if (!Visible) Show();

        // Widget Canvas can change its z-order or replace the host during a refresh.
        bool pinned = (WindowStyle(host, ExtendedStyle) & AlwaysOnTop) != 0;
        if (TopMost != pinned) TopMost = pinned;
        if (((WindowStyle(Handle, ExtendedStyle) & AlwaysOnTop) != 0) != pinned)
            SetWindowPos(Handle, pinned ? TopmostWindow : NormalWindow, 0, 0, 0, 0, KeepBoundsAndFocus);
        var previous = GetWindow(host, PreviousWindow);
        if (previous == Handle) return;
        if (pinned)
        {
            // Only raise the controls if Widget Canvas has actually covered them.
            var seen = new HashSet<IntPtr>();
            for (var window = GetWindow(Handle, PreviousWindow); window != IntPtr.Zero && seen.Add(window);
                 window = GetWindow(window, PreviousWindow))
            {
                if (window != host) continue;
                SetWindowPos(Handle, TopmostWindow, 0, 0, 0, 0, KeepBoundsAndFocus);
                break;
            }
        }
        else if (!ContainsFocus)
        {
            SetWindowPos(Handle, previous, 0, 0, 0, 0, KeepBoundsAndFocus);
        }
    }

    async void Run(bool publish)
    {
        if (publish && tunnel != null) { CloseTunnel(); return; }
        try
        {
            int number = Ports.Parse(port.Text);
            using var process = Ports.Inspect(number, publish);
            string name = $"{process.ProcessName} (PID {process.Id})";
            string question = publish
                ? $"Rendre http://127.0.0.1:{number} accessible sur Internet via Cloudflare ?\n\n{name}\nToute personne disposant du lien pourra accéder au service."
                : $"Arrêter {name} sur le port {number} ?\n\nLes travaux non enregistrés de ce processus seront perdus.";
            if (MessageBox.Show(this, question, publish ? "Tunnel public" : "Arrêter le processus",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Ports.Verify(process, number, publish);
            if (!publish)
            {
                process.Kill();
                if (!process.WaitForExit(3000)) throw new InvalidDataException("Arrêt en attente.");
                hint.Show($"Port {number} · {name} arrêté", stop, 0, -34, 3500);
                return;
            }
            await OpenTunnel(number, process);
        }
        catch (InvalidDataException ex) { MessageBox.Show(this, ex.Message, "PC de dev"); }
        catch (Exception) { MessageBox.Show(this, "Action impossible. Vérifie le port et les droits du processus.", "PC de dev"); }
    }

    async Task OpenTunnel(int number, Process confirmed)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        try
        {
            connection = timeout;
            target = Ports.Inspect(number, true);
            if (confirmed.HasExited || target.Id != confirmed.Id) throw new InvalidDataException("Le processus a changé.");
            activePort = number;
            tunnel = Ports.StartTunnel(number);
            lifetime = TunnelLifetime.Bind(tunnel);
            stop.Enabled = false;
            share.Text = "\uE8BB";
            share.AccessibleName = "Fermer le tunnel";
            hint.SetToolTip(share, $"Fermer le tunnel du port {number}");
            var url = await Ports.WaitForLink(tunnel, timeout.Token);
            if (connection != timeout) return;
            Ports.Verify(target, number, true);
            await Ports.CheckPublicResponse(url, timeout.Token);
            if (connection != timeout) return;
            Ports.Verify(target, number, true);
            Clipboard.SetText(url);
            connection = null;
            hint.Show("Lien public copié", share, 0, -34, 3500);
        }
        catch (InvalidDataException ex) when (connection == timeout)
        {
            CloseTunnel();
            MessageBox.Show(this, ex.Message, "PC de dev");
        }
        catch (OperationCanceledException) when (connection != timeout) { return; }
        catch (Exception)
        {
            if (connection != timeout) return;
            CloseTunnel();
            MessageBox.Show(this, "Le lien public n’a pas pu être créé ou copié. Tunnel fermé.", "PC de dev");
        }
    }

    void CloseTunnel()
    {
        connection?.Cancel();
        connection = null;
        lifetime?.Dispose();
        lifetime = null;
        if (tunnel is { HasExited: false })
        {
            try { tunnel.Kill(); }
            catch (InvalidOperationException) { }
        }
        tunnel?.Dispose();
        target?.Dispose();
        tunnel = target = null;
        stop.Enabled = true;
        share.Text = "\uE71B";
        share.AccessibleName = "Créer un tunnel public";
        hint.SetToolTip(share, "Partager le service HTTP et copier son lien public");
    }
}
