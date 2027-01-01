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
    readonly Button wake = new() { Text = "Éveil", AccessibleName = "Maintenir le PC éveillé" };
    readonly ContextMenuStrip durations = new() { ShowImageMargin = false };
    readonly Awake awake = new();
    readonly PortInput port = new() { MaxLength = 5, AccessibleName = "Port TCP" };
    readonly Button stop = new() { Text = "\uE71A", AccessibleName = "Arrêter le processus" };
    readonly Button share = new() { Text = "\uE71B", AccessibleName = "Créer un tunnel public" };
    readonly System.Windows.Forms.Timer follow = new() { Interval = 350 };
    const string ShareHelp = "Créer un tunnel public et copier le lien HTTPS";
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
        Controls.AddRange([ai, pc, wake, port, stop, share]);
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
        durations.Items.Add("Autre durée…", null, (_, _) => CustomDuration());
        durations.Items.Add("Sans limite", null, (_, _) => ChangeWake(true));
        durations.Items.Add(new ToolStripSeparator());
        var cancel = durations.Items.Add("Arrêter le maintien en éveil", null, (_, _) => ChangeWake(false));
        durations.Opening += (_, _) => cancel.Enabled = awake.Active;
        wake.Click += (_, _) => durations.Show(wake, new Point(0, wake.Height));
        UpdateWake();
        hint.SetToolTip(stop, "Arrêter le processus qui utilise ce port TCP");
        hint.SetToolTip(port, "Port TCP de 1 à 65535");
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
            MessageBox.Show(this, "Impossible de modifier la carte. Vérifie que Widget Canvas est ouvert.", "PC de dev");
        }
    }

    void UpdateSections()
    {
        void UpdateButton(Button button, Sections section, string name, string description)
        {
            bool visible = Cards.Visible.HasFlag(section);
            button.Text = name + (visible ? " ▾" : " ▸");
            button.AccessibleName = (visible ? "Replier " : "Afficher ") + description;
            hint.SetToolTip(button, button.AccessibleName);
            button.ForeColor = visible ? Color.White : Color.LightSteelBlue;
        }
        UpdateButton(ai, Sections.Ai, "IA", "les quotas IA");
        UpdateButton(pc, Sections.Hardware, "PC", "les ressources du PC");
    }

    void CustomDuration()
    {
        using var dialog = new Form
        {
            Text = "Maintenir le PC éveillé", FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
            ClientSize = new Size(302, 122), BackColor = BackColor, ForeColor = Color.White,
            ShowInTaskbar = false, AutoScaleMode = AutoScaleMode.Dpi
        };
        var label = new Label { Text = "Durée en minutes", AutoSize = true, Location = new Point(14, 19) };
        var minutes = new NumericUpDown { Minimum = 1, Maximum = 10080, Value = 45,
            AccessibleName = label.Text, Bounds = new Rectangle(172, 15, 110, 32) };
        var accept = new Button { Text = "Activer", DialogResult = DialogResult.OK,
            Bounds = new Rectangle(156, 68, 126, 40), BackColor = share.BackColor, FlatStyle = FlatStyle.Flat };
        var cancel = new Button { Text = "Annuler", DialogResult = DialogResult.Cancel,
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
            MessageBox.Show(this, "Windows a refusé le changement du mode éveil.", "PC de dev");
        UpdateWake();
    }

    void UpdateWake()
    {
        var now = DateTimeOffset.Now;
        awake.Tick(now);
        string label = awake.Label(now);
        if (wake.Text == label && wake.Tag is true) return;
        wake.Tag = true;
        wake.Text = label;
        wake.BackColor = awake.Active ? Color.FromArgb(27, 83, 73) : share.BackColor;
        wake.ForeColor = awake.Active ? Color.FromArgb(157, 255, 218) : share.ForeColor;
        wake.AccessibleName = !awake.Active ? "Maintenir le PC éveillé" : awake.Until is {} end
            ? $"PC éveillé jusqu’au {end:dd/MM à HH:mm}" : "PC éveillé sans limite";
        hint.SetToolTip(wake, wake.AccessibleName);
    }

    void Follow()
    {
        UpdateWake();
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
        int left = bounds.Left + width * 36 / 100;
        int top = bounds.Top + width * 46 / 1000;
        int footer = bounds.Bottom - width * 163 / 1000 - top;
        int length = width * 38 / 100;
        int offset = width * 54 / 100 - (left - bounds.Left);
        int header = width * 44 / 100;
        var layout = new Rectangle(left, top, offset + length, footer + height);
        if (Bounds != layout)
        {
            SetBounds(left, top, layout.Width, layout.Height);
            ai.SetBounds(0, 0, header * 26 / 100, height);
            pc.SetBounds(header * 28 / 100, 0, header * 26 / 100, height);
            wake.SetBounds(header * 56 / 100, 0, header * 44 / 100, height);
            port.SetBounds(offset, footer + (height - port.PreferredHeight) / 2, length * 43 / 100, port.PreferredHeight);
            stop.SetBounds(offset + length * 45 / 100, footer, length * 26 / 100, height);
            share.SetBounds(offset + length * 73 / 100, footer, length * 27 / 100, height);
            // Let clicks on the gauges and the title pass through to Widget Canvas.
            var region = new Region(new Rectangle(0, 0, header, height));
            region.Union(new Rectangle(offset, footer, length, height));
            Region = region;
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
            share.AccessibleName = $"Fermer le tunnel du port {number}";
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
        hint.SetToolTip(share, ShareHelp);
    }
}
