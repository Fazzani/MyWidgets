using WidgetCore;

static class Checks
{
    public static void Run()
    {
        foreach (var invalidPort in new[] { "0", "65536", "-1", "80 & exit", "", "1.2" })
        {
            try { Ports.Parse(invalidPort); }
            catch (InvalidDataException) { continue; }
            throw new InvalidDataException("Invalid TCP port accepted");
        }
        if (Ports.Parse("1") != 1 || Ports.Parse("65535") != 65535 ||
            Ports.PublicUrl("INF | https://sample-test.trycloudflare.com |") != "https://sample-test.trycloudflare.com" ||
            Ports.PublicUrl("https://sample.trycloudflare.com.example.com") != null)
            throw new InvalidDataException("Port boundary or unexpected public URL");
        bool french = System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("fr-");
        if (Ui.French != french || new Awake().Label(DateTimeOffset.Now) != (french ? "Éveil" : "Awake"))
            throw new InvalidDataException("Windows display language fallback");
        using (var bar = (Form)Activator.CreateInstance(typeof(PortBar), nonPublic: true)!)
        {
            var labels = bar.Controls.Cast<Control>().Select(c => c.AccessibleName).ToArray();
            if (bar.Text != (french ? "Ports de Dev Pulse" : "Dev Pulse ports") ||
                !labels.Contains(french ? "Arrêter le processus" : "Stop process") ||
                !labels.Contains(french ? "Créer un tunnel public" : "Create public tunnel") ||
                !labels.Contains(french ? "Port TCP" : "TCP port"))
                throw new InvalidDataException("Localized controls");
        }
        if (BatteryGauge.Percent(0, BatteryChargeStatus.Low) != 0 ||
            BatteryGauge.Percent(0.73f, BatteryChargeStatus.High | BatteryChargeStatus.Charging) != 73 ||
            BatteryGauge.Percent(1, BatteryChargeStatus.High) != 100 ||
            BatteryGauge.Percent(1, BatteryChargeStatus.NoSystemBattery) != null ||
            BatteryGauge.Percent(1, BatteryChargeStatus.Unknown) != null ||
            BatteryGauge.Percent(-1, BatteryChargeStatus.Low) != null)
            throw new InvalidDataException("Battery level or missing battery");
        var now = DateTimeOffset.Now;
        Cards.Create(null, null, now);
        var awake = new Awake();
        try
        {
            if (!awake.Set(true, now.AddMinutes(1))) throw new InvalidDataException("Power request failed");
            awake.Tick(now.AddSeconds(59));
            if (!awake.Active || awake.Label(now.AddSeconds(59)) != "1 s")
                throw new InvalidDataException("Wake request ended early");
            awake.Tick(now.AddMinutes(1));
            if (awake.Active) throw new InvalidDataException("Timed wake did not expire");
            if (!awake.Set(true)) throw new InvalidDataException("Unlimited wake failed");
            awake.Tick(now.AddDays(100));
            if (!awake.Active || awake.Label(now) != "∞" || !awake.Set(false) || awake.Active)
                throw new InvalidDataException("Unlimited wake or manual cancellation");
        }
        finally { awake.Set(false); }

        foreach (var (visible, height) in new[] { (Sections.All, 664), (Sections.Ai, 460),
            (Sections.Hardware, 204), (Sections.None, 1) })
        {
            Cards.Create(null, null, now, null, visible);
            using var png = new MemoryStream(PanelImage.Render(null, null, now, null, visible));
            using var view = new Bitmap(png);
            if (view.Height != height || (visible != Sections.None && view.GetPixel(100, height - 37).A == 0 && visible != Sections.Ai))
                throw new InvalidDataException("Folded panel height or missing gauges");
        }
        var engines = new[] { ("pid_1_luid_a_eng_0", 30d), ("pid_2_luid_a_eng_0", 40d),
            ("pid_3_luid_b_eng_0", 50d), ("pid_4_luid_b_eng_1", 60d) };
        if (Machine.Peak(engines) != 70 || Machine.Peak([]) != null ||
            Machine.Peak([("pid_1_luid_a_eng_0", 101)]) != 100 || new Disk(25, 100).FreePercent != 25)
            throw new InvalidDataException("GPU engine aggregation or free space");
        if (Machine.AdapterLoad(engines, "luid_b_") != 60 || Machine.AdapterLoad(engines, "luid_a_") != 70 ||
            Machine.AdapterLoad(engines, null) != null || Machine.AdapterLoad(engines, "luid_c_") != null ||
            Machine.AdapterLoad([("pid_2_luid_b_eng_0", 0)], "luid_b_") != 0)
            throw new InvalidDataException("Independent GPU counters, unavailable or idle adapter");
        using var image = new MemoryStream(PanelImage.Render(null, null, now));
        using var bitmap = new Bitmap(image);
        if (bitmap.GetPixel(0, 0).A != 0 || bitmap.GetPixel(320, 251).A is 0 or 255)
            throw new InvalidDataException("Transparent canvas or translucent divider");
        var boundary = new DateTimeOffset(2027, 1, 31, 23, 45, 0, TimeSpan.Zero);
        var reset = boundary.AddMinutes(30);
        var weekly = boundary.AddDays(6);
        if (new Window(300, 30, reset).ResetLabel() != reset.ToLocalTime().ToString(french ? "dd/MM  HH:mm" : "MMM dd  HH:mm", System.Globalization.CultureInfo.CurrentUICulture) ||
            new Window(10080, 30, weekly).ResetLabel() != weekly.ToLocalTime().ToString(french ? "dd/MM  HH:mm" : "MMM dd  HH:mm", System.Globalization.CultureInfo.CurrentUICulture) ||
            new Window(300, 20, null).ResetLabel() != (french ? "Date inconnue" : "Unknown date"))
            throw new InvalidDataException("Local reset date");
        foreach (var used in new double[] { 0, 85, 85.1, 100 })
        {
            var w = new Window(300, used, now.AddHours(4));
            var reading = new Reading([w], now);
            if (w.Remaining(now) != 100-used || w.Delay(now) != "4 h 00" ||
                reading.Status(now) != null || reading.Status(now.AddMinutes(10)) == null ||
                PanelImage.Render(reading, reading, now, new Machine(new Disk(125, 500), new Disk(150, 300), 79, 43, 25, 100)).Length > WidgetCore.Cards.MaxImageBytes)
                throw new InvalidDataException("Quota calculation, freshness or PNG size");
        }
        foreach (var invalid in new Window[] { new(300, 101, null), new(300, -1, null), new(300, 1, now) })
        {
            try { invalid.Remaining(now); }
            catch (InvalidDataException) { continue; }
            throw new InvalidDataException("Invalid or expired window");
        }
        if (new Reading([], now).Status(now) == null ||
            new Reading([], now, "Session à renouveler").Status(now) != "Session à renouveler")
            throw new InvalidDataException("Missing quota or session");
    }
}
