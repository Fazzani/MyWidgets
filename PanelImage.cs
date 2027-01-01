using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

static class PanelImage
{
    public static byte[] Render(Reading? claude, Reading? codex, DateTimeOffset now, Machine? pc = null, Sections visible = Sections.All)
    {
        bool ai = visible.HasFlag(Sections.Ai);
        bool hardware = visible.HasFlag(Sections.Hardware);
        int height = (ai ? 460 : 0) + (hardware ? 204 : 0);
        using var bitmap = new Bitmap(640, Math.Max(1, height));
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Color.Transparent);
        var white = Color.FromArgb(248, 248, 251);
        var muted = Color.FromArgb(205, 211, 224);
        var track = Color.FromArgb(42, 235, 240, 255);
        var alert = Color.FromArgb(255, 103, 107);

        void Label(string text, float x, float y, int size, Color color, bool bold = false, bool center = true)
        {
            using var font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(color);
            using var format = new StringFormat
            {
                Alignment = center ? StringAlignment.Center : StringAlignment.Near,
                LineAlignment = StringAlignment.Center
            };
            g.DrawString(text, font, brush, x, y, format);
        }

        void Gauge(Window? window, int x, int y, Color accent)
        {
            if (window == null)
            {
                Label("—", x, y, 28, muted);
                return;
            }
            double left;
            try { left = window.Remaining(now); }
            catch (InvalidDataException)
            {
                Label(Ui.Pick("Indisponible", "Unavailable"), x, y, 19, muted);
                return;
            }
            var low = left < 15;
            var ink = low ? alert : accent;
            using var rail = new Pen(track, 10);
            using var arc = new Pen(ink, 10) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var bounds = new Rectangle(x - 52, y - 52, 104, 104);
            g.DrawEllipse(rail, bounds);
            if (left > 0) g.DrawArc(arc, bounds, -90, (float)(left * 3.6));
            Label($"{Math.Floor(left)}%", x, y, 29, low ? alert : white, true);
            Label((low ? "! " : "") + window.Delay(now), x, y + 76, 21, low ? alert : white, low);
            Label(window.ResetLabel(), x, y + 104, 20, muted);
        }

        void Row(string id, string title, Reading? reading, int y, Color accent)
        {
            using var icon = Image.FromFile(Path.Combine(AppContext.BaseDirectory, "assets", id + ".png"));
            g.DrawImage(icon, 18, y - 43, 50, 50);
            Label(title, 18, y + 32, 25, white, true, false);
            if (reading == null || reading.Status(now) != null)
            {
                Label(reading?.Status(now) ?? Ui.Pick("Actualisation…", "Refreshing…"), 438, y, 23, muted);
                return;
            }
            Gauge(reading.Windows.FirstOrDefault(w => w.Minutes == 300), 324, y, accent);
            Gauge(reading.Windows.FirstOrDefault(w => w.Minutes == 10080), 535, y, accent);
        }

        using var divider = new Pen(track, 2);
        if (ai)
        {
            Label(Ui.Pick("5 heures", "5 hours"), 324, 22, 21, muted, true);
            Label(Ui.Pick("7 jours", "7 days"), 535, 22, 21, muted, true);
            Row("claude", "Claude Code", claude, 112, Color.FromArgb(255, 142, 88));

            g.DrawLine(divider, 18, 251, 622, 251);
            Row("codex", "Codex", codex, 323, Color.FromArgb(91, 166, 255));
        }
        void Meter(string name, double? percent, string value, int x, int y, Color ink, int width)
        {
            Label(name, x, y, width < 160 ? 21 : 23, white, true, false);
            using var valueFont = new Font("Segoe UI", 21, GraphicsUnit.Pixel);
            using var valueInk = new SolidBrush(percent == null ? muted : white);
            using var right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
            g.DrawString(value, valueFont, valueInk, x + width + 3, y, right);
            using var background = new Pen(track, 9) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(background, x + 4, y + 29, x + width - 4, y + 29);
            if (percent is > 0 and <= 100)
            {
                using var fill = new Pen(ink, 9) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(fill, x + 4, y + 29, x + 4 + (float)percent * (width - 8) / 100, y + 29);
            }
        }

        void Storage(string name, Disk? disk, int x)
        {
            string free = disk == null ? "—" : $"{disk.Free / (1L << 30):0.#} {Ui.Pick("Go", "GB")}";
            Meter(name, disk?.FreePercent, free, x, 508, Color.FromArgb(86, 214, 182), 278);
        }

        void Load(string name, double? load, int x, int y)
        {
            Meter(name, load, load == null ? "—" : $"{load:0} %", x, y, Color.FromArgb(143, 174, 255), 136);
        }

        if (hardware)
        {
            if (ai) g.DrawLine(divider, 18, 461, 622, 461);
            else g.TranslateTransform(0, -460);
            Storage(Ui.Pick("C: libre", "C: free"), pc?.C, 18);
            Storage(Ui.Pick("D: libre", "D: free"), pc?.D, 342);
            Load("RAM", pc?.Ram, 18, 598);
            Load("CPU", pc?.Cpu, 174, 598);
            Load("Intel", pc?.Intel, 330, 598);
            Load("NVIDIA", pc?.Nvidia, 486, 598);
        }
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
