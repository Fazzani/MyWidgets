using System.Runtime.InteropServices;

sealed class Awake
{
    const uint Continuous = 0x80000000;
    const uint SystemRequired = 1;

    [DllImport("kernel32.dll")]
    static extern uint SetThreadExecutionState(uint state);

    public bool Active { get; private set; }
    public DateTimeOffset? Until { get; private set; }

    // The WinForms thread owns both the request and its release.
    public bool Set(bool enabled, DateTimeOffset? until = null)
    {
        if (SetThreadExecutionState(enabled ? Continuous | SystemRequired : Continuous) == 0) return false;
        Active = enabled;
        Until = enabled ? until : null;
        return true;
    }

    public void Tick(DateTimeOffset now)
    {
        if (Active && Until <= now) Set(false);
    }

    public string Label(DateTimeOffset now)
    {
        if (!Active) return Ui.Pick("Éveil", "Awake");
        if (Until is not {} end) return "∞";
        var seconds = Math.Max(0, (int)Math.Ceiling((end - now).TotalSeconds));
        if (seconds < 60) return $"{seconds} s";
        int minutes = (seconds + 59) / 60;
        return minutes < 60 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60:00}";
    }
}
