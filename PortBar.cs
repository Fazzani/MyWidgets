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

    readonly Button ai = new();
    readonly Button pc = new();
    readonly Button wake = new() { AccessibleName = Ui.Pick("Maintenir le PC éveillé", "Keep PC awake") };
    readonly ContextMenuStrip durations = new() { ShowImageMargin = false };
    readonly Awake awake = new();
    readonly BatteryGauge battery = new();
    readonly PortInput port = new() { MaxLength = 5, AccessibleName = Ui.Pick("Port TCP", "TCP port") };
    readonly Button stop = new() { Text = "\uE71A", AccessibleName = Ui.Pick("Arrêter le processus", "Stop process") };
    readonly Button share = new() { Text = "\uE71B", AccessibleName = Ui.Pick("Créer un tunnel public", "Create public tunnel") };
    readonly System.Windows.Forms.Timer follow = new() { Interval = 350 };
    static readonly string ShareHelp = Ui.Pick("Créer un tunnel public et copier le lien HTTPS", "Create a public tunnel and copy the HTTPS link");
    readonly ToolTip hint = new()
    {
        ShowAlways = true,
        InitialDelay = 350,
        ReshowDelay = 100,
        AutoPopDelay = 8000
    };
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

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int w = ai.Left, h = ai.Height;
        if (w <= 0 || h <= 0) return;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var pen = new Pen(Color.FromArgb(255, 67, 78), Math.Max(2, h * .09f))
        {
            LineJoin = System.Drawing.Drawing2D.LineJoin.Round,
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Round
        };
        PointF P(float x, float y) => new(x * w, y * h);
        e.Graphics.DrawLines(pen, new PointF[] {
            P(.04f,.55f), P(.22f,.55f), P(.28f,.38f), P(.34f,.55f), P(.4f,.55f),
            P(.46f,.86f), P(.52f,.09f), P(.59f,.72f), P(.64f,.55f), P(.73f,.55f),
            P(.79f,.35f), P(.85f,.55f), P(.94f,.55f)
        });
    }

    PortBar()
    {
        DoubleBuffered = true;
        Text = Ui.Pick("Ports de Dev Pulse", "Dev Pulse ports");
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
        Controls.AddRange([ai, pc, wake, port, stop, share, battery]);
        foreach (var button in new[] { ai, pc, wake })
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.BackColor = Color.FromArgb(39, 44, 54);
            button.ForeColor = Color.White;
            button.Cursor = Cursors.Hand;
            button.Padding = Padding.Empty;
            button.Margin = Padding.Empty;
        }
        ai.Click += (_, _) => Toggle(Sections.Ai);
        pc.Click += (_, _) => Toggle(Sections.Hardware);
        UpdateSections();
        foreach (int minutes in new[] { 15, 30, 60, 120, 240 })
        {
            string name = minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h";
            durations.Items.Add(name, null, (_, _) => ChangeWake(true, DateTimeOffset.Now.AddMinutes(minutes)));
        }
        durations.Items.Add(Ui.Pick("Autre durée…", "Custom duration…"), null, (_, _) => CustomDuration());
        durations.Items.Add(Ui.Pick("Sans limite", "Indefinitely"), null, (_, _) => ChangeWake(true));
        durations.Items.Add(new ToolStripSeparator());
        var cancel = durations.Items.Add(Ui.Pick("Arrêter le maintien en éveil", "Stop keeping PC awake"), null, (_, _) => ChangeWake(false));
        durations.Opening += (_, _) => cancel.Enabled = awake.Active;
        wake.Paint += (_, e) =>
        {
            if (awake.Active) return;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float scale = wake.Height / 24f;
            g.TranslateTransform(wake.Width / 2f, wake.Height / 2f);
            g.ScaleTransform(scale, scale);
            using var pen = new Pen(wake.ForeColor, 1.55f)
            {
                StartCap = System.Drawing.Drawing2D.LineCap.Round,
                EndCap = System.Drawing.Drawing2D.LineCap.Round
            };
            g.DrawArc(pen, 4, -3, 6, 6, -90, 180);
            g.DrawLine(pen, -8, -3, 4, -3);
            g.DrawLine(pen, -8, -3, -8, 2);
            g.DrawLine(pen, 4, -3, 4, 2);
            g.DrawArc(pen, -8, -2, 12, 8, 0, 180);
            g.DrawLine(pen, -9, 9, 7, 9);
            for (int x = -6; x <= 2; x += 4)
                g.DrawBezier(pen, x, -6, x + 2, -8, x - 2, -8, x, -10);
        };
        wake.Click += (_, _) => durations.Show(wake, new Point(0, wake.Height));
        UpdateWake();
        hint.SetToolTip(stop, Ui.Pick("Arrêter le processus qui utilise ce port TCP", "Stop the process listening on this TCP port"));
        hint.SetToolTip(port, Ui.Pick("Port TCP de 1 à 65535", "TCP port from 1 to 65535"));
        hint.SetToolTip(share, ShareHelp);
        stop.Click += (_, _) => Run(false);
        share.Click += (_, _) => Run(true);
        follow.Tick += (_, _) => Follow();
    }

    void Toggle(Sections section)
    {
        try
        {
            Cards.Toggle(section);
            UpdateSections();
        }
        catch (Exception)
        {
            MessageBox.Show(this, Ui.Pick("Impossible de modifier la carte. Vérifie que Widget Canvas est ouvert.", "Cannot update the card. Check that Widget Canvas is open."), "Dev Pulse");
        }
    }

    void UpdateSections()
    {
        void UpdateButton(Button button, Sections section, string name, string description)
        {
            bool visible = Cards.Visible.HasFlag(section);
            button.Text = name + (visible ? " ▾" : " ▸");
            button.AccessibleName = (visible ? Ui.Pick("Replier ", "Collapse ") : Ui.Pick("Afficher ", "Expand ")) + description;
            hint.SetToolTip(button, button.AccessibleName);
            button.ForeColor = visible ? Color.White : Color.LightSteelBlue;
        }
        UpdateButton(ai, Sections.Ai, Ui.Pick("IA", "AI"), Ui.Pick("les quotas IA", "AI quotas"));
        UpdateButton(pc, Sections.Hardware, "PC", Ui.Pick("les ressources du PC", "PC resources"));
    }

    void CustomDuration()
    {
        using var dialog = new Form
        {
            Text = Ui.Pick("Maintenir le PC éveillé", "Keep PC awake"), FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
            ClientSize = new Size(302, 122), BackColor = BackColor, ForeColor = Color.White,
            ShowInTaskbar = false, AutoScaleMode = AutoScaleMode.Dpi
        };
        var label = new Label { Text = Ui.Pick("Durée en minutes", "Duration in minutes"), AutoSize = true, Location = new Point(14, 19) };
        var minutes = new NumericUpDown { Minimum = 1, Maximum = 10080, Value = 45,
            AccessibleName = label.Text, Bounds = new Rectangle(172, 15, 110, 32) };
        var accept = new Button { Text = Ui.Pick("Activer", "Start"), DialogResult = DialogResult.OK,
            Bounds = new Rectangle(156, 68, 126, 40), BackColor = share.BackColor, FlatStyle = FlatStyle.Flat };
        var cancel = new Button { Text = Ui.Pick("Annuler", "Cancel"), DialogResult = DialogResult.Cancel,
            Bounds = new Rectangle(14, 68, 126, 40), FlatStyle = FlatStyle.Flat };
        dialog.AcceptButton = accept;
        dialog.CancelButton = cancel;
        dialog.Controls.AddRange([label, minutes, accept, cancel]);
        if (dialog.ShowDialog(this) == DialogResult.OK)
            ChangeWake(true, DateTimeOffset.Now.AddMinutes((double)minutes.Value));
    }

    void ChangeWake(bool enabled, DateTimeOffset? until = null)
    {
        if (!awake.Set(enabled, until))
            MessageBox.Show(this, Ui.Pick("Windows a refusé le changement du mode éveil.", "Windows could not change the wake setting."), "Dev Pulse");
        UpdateWake();
    }

    void UpdateWake()
    {
        var now = DateTimeOffset.Now;
        awake.Tick(now);
        string label = awake.Active ? awake.Label(now) : string.Empty;
        if (wake.Text == label && wake.Tag is true) return;
        wake.Tag = true;
        wake.Text = label;
        wake.BackColor = awake.Active ? Color.FromArgb(27, 83, 73) : share.BackColor;
        wake.ForeColor = awake.Active ? Color.FromArgb(157, 255, 218) : share.ForeColor;
        wake.AccessibleName = !awake.Active ? Ui.Pick("Maintenir le PC éveillé", "Keep PC awake") : awake.Until is {} end
            ? Ui.Pick($"PC éveillé jusqu’au {end:dd/MM à HH:mm}", $"Awake until {end:MMM dd HH:mm}") : Ui.Pick("PC éveillé sans limite", "Keeping PC awake indefinitely");
        hint.SetToolTip(wake, wake.AccessibleName);
    }

    void Follow()
    {
        UpdateWake();
        battery.RefreshPower(hint);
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
        int left = bounds.Left + width * 5 / 100;
        int pulse = bounds.Left + width * 36 / 100 - left;
        int top = bounds.Top + width * 46 / 1000;
        int footer = bounds.Bottom - width * 163 / 1000 - top;
        int length = width * 38 / 100;
        int offset = width * 10 / 100 - (left - bounds.Left);
        int footerWidth = width * 92 / 100 - (left - bounds.Left);
        int header = width * 44 / 100;
        int wakeWidth = awake.Active ? header * 44 / 100 : header * 26 / 100;
        var layout = new Rectangle(left, top, footerWidth, footer + height);
        if (Bounds != layout || wake.Width != wakeWidth)
        {
            SetBounds(left, top, layout.Width, layout.Height);
            ai.SetBounds(pulse, 0, header * 26 / 100, height);
            pc.SetBounds(pulse + header * 28 / 100, 0, header * 26 / 100, height);
            wake.SetBounds(pulse + header * 56 / 100, 0, wakeWidth, height);
            port.SetBounds(offset, footer + (height - port.PreferredHeight) / 2, length * 43 / 100, port.PreferredHeight);
            stop.SetBounds(offset + length * 45 / 100, footer, length * 26 / 100, height);
            share.SetBounds(offset + length * 73 / 100, footer, length * 27 / 100, height);
            int batteryWidth = width * 16 / 100;
            battery.SetBounds(footerWidth - batteryWidth, footer, batteryWidth, height);
            // Let clicks on the gauges and the title pass through to Widget Canvas.
            var region = new Region(new Rectangle(0, 0, wake.Right, height));
            region.Union(new Rectangle(offset, footer, length, height));
            region.Union(battery.Bounds);
            Region = region;
            Invalidate();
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
                ? Ui.Pick($"Rendre http://127.0.0.1:{number} accessible sur Internet via Cloudflare ?\n\n{name}\nToute personne disposant du lien pourra accéder au service.", $"Expose http://127.0.0.1:{number} publicly via Cloudflare?\n\n{name}\nAnyone with this link can access the service.")
                : Ui.Pick($"Arrêter {name} sur le port {number} ?\n\nLes travaux non enregistrés de ce processus seront perdus.", $"Stop {name} on port {number}?\n\nUnsaved work in this process will be lost.");
            if (MessageBox.Show(this, question, publish ? Ui.Pick("Tunnel public", "Public tunnel") : Ui.Pick("Arrêter le processus", "Stop process"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            Ports.Verify(process, number, publish);
            if (!publish)
            {
                process.Kill();
                if (!process.WaitForExit(3000)) throw new InvalidDataException(Ui.Pick("Arrêt en attente.", "Waiting for the process to stop."));
                hint.Show(Ui.Pick($"Port {number} · {name} arrêté", $"Port {number} · {name} stopped"), stop, 0, -34, 3500);
                return;
            }
            await OpenTunnel(number, process);
        }
        catch (InvalidDataException ex) { MessageBox.Show(this, ex.Message, "Dev Pulse"); }
        catch (Exception) { MessageBox.Show(this, Ui.Pick("Action impossible. Vérifie le port et les droits du processus.", "Check the port and process permissions."), "Dev Pulse"); }
    }

    async Task OpenTunnel(int number, Process confirmed)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        try
        {
            connection = timeout;
            target = Ports.Inspect(number, true);
            if (confirmed.HasExited || target.Id != confirmed.Id) throw new InvalidDataException(Ui.Pick("Le processus a changé.", "The process has changed."));
            activePort = number;
            tunnel = Ports.StartTunnel(number);
            lifetime = TunnelLifetime.Bind(tunnel);
            stop.Enabled = false;
            share.Text = "\uE8BB";
            share.AccessibleName = Ui.Pick($"Fermer le tunnel du port {number}", $"Close tunnel on port {number}");
            hint.SetToolTip(share, Ui.Pick($"Fermer le tunnel du port {number}", $"Close tunnel on port {number}"));
            var url = await Ports.WaitForLink(tunnel, timeout.Token);
            if (connection != timeout) return;
            Ports.Verify(target, number, true);
            await Ports.CheckPublicResponse(url, timeout.Token);
            if (connection != timeout) return;
            Ports.Verify(target, number, true);
            Clipboard.SetText(url);
            connection = null;
            hint.Show(Ui.Pick("Lien public copié", "Public link copied"), share, 0, -34, 3500);
        }
        catch (InvalidDataException ex) when (connection == timeout)
        {
            CloseTunnel();
            MessageBox.Show(this, ex.Message, "Dev Pulse");
        }
        catch (OperationCanceledException) when (connection != timeout) { return; }
        catch (Exception)
        {
            if (connection != timeout) return;
            CloseTunnel();
            MessageBox.Show(this, Ui.Pick("Le lien public n’a pas pu être créé ou copié. Tunnel fermé.", "Could not create or copy the link. Tunnel closed."), "Dev Pulse");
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
        share.AccessibleName = Ui.Pick("Créer un tunnel public", "Create public tunnel");
        hint.SetToolTip(share, ShareHelp);
    }
}
