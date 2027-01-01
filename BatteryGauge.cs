using System.Drawing.Drawing2D;

sealed class BatteryGauge : Control
{
    int? level;
    PowerLineStatus? power;
    bool sampled;

    public BatteryGauge()
    {
        DoubleBuffered = true;
        AccessibleRole = AccessibleRole.Indicator;
        ForeColor = Color.WhiteSmoke;
    }

    public static int? Percent(float fraction, BatteryChargeStatus status)
    {
        if (status == BatteryChargeStatus.Unknown || status.HasFlag(BatteryChargeStatus.NoSystemBattery) ||
            !(fraction is >= 0 and <= 1)) return null;
        return (int)Math.Round(fraction * 100);
    }

    public void RefreshPower(ToolTip hint)
    {
        var info = SystemInformation.PowerStatus;
        var percent = Percent(info.BatteryLifePercent, info.BatteryChargeStatus);
        var source = info.PowerLineStatus;
        if (sampled && level == percent && power == source) return;
        sampled = true;
        level = percent;
        power = source;
        Visible = level.HasValue;
        if (!Visible) return;
        var state = source switch
        {
            PowerLineStatus.Online => Ui.Pick("Sur secteur", "Plugged in"),
            PowerLineStatus.Offline => Ui.Pick("Sur batterie", "On battery"),
            _ => Ui.Pick("Alimentation inconnue", "Power source unknown")
        };
        AccessibleName = $"{state} · {level}%";
        hint.SetToolTip(this, AccessibleName);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (level is not int percent) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = Math.Min(Width / 96f, Height / 32f);
        g.TranslateTransform(13 * scale, Height / 2f);
        g.ScaleTransform(scale, scale);
        bool plugged = power == PowerLineStatus.Online;
        var color = plugged ? Color.FromArgb(94, 229, 188) :
            percent < 15 ? Color.Salmon : ForeColor;
        using var pen = new Pen(color, 1.8f) { LineJoin = LineJoin.Round };
        using var ink = new SolidBrush(color);
        g.DrawRoundedRectangle(pen, new RectangleF(0, -7, 24, 14), new SizeF(3, 3));
        g.FillRectangle(ink, 26, -3, 2, 6);
        if (plugged)
            g.FillPolygon(ink, new PointF[] { new(12,-5), new(6,1), new(12,1), new(10,6),
                new(18,-1), new(12,-1), new(15,-5) });
        else if (percent > 0)
            g.FillRectangle(ink, 3, -4, 18 * percent / 100f, 8);
        using var font = new Font("Segoe UI", 16, FontStyle.Bold, GraphicsUnit.Pixel);
        using var format = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };
        g.DrawString($"{percent}%", font, ink, 31, 0, format);
    }
}
