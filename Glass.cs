using System.Runtime.InteropServices;
using System.Text;

static class Glass
{
    private const int ExtendedStyle = -20;
    private const int Layered = 0x80000;
    private const uint Alpha = 2;

    private delegate bool Callback(IntPtr window, IntPtr state);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(Callback visit, IntPtr state);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetStyle(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetStyle(IntPtr window, int index, int style);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte opacity, uint flags);

    public static IntPtr Widget { get; private set; }

    public static async Task Maintain()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        do
        {
            Apply(166); // 65% opacity on the 0–255 scale.
        } while (await timer.WaitForNextTickAsync());
    }

    private static void Apply(byte opacity)
    {

        IntPtr found = IntPtr.Zero;
        EnumWindows((window, _) =>
        {
            var title = new StringBuilder(100);
            GetWindowText(window, title, title.Capacity);
            if (title.ToString() != "PC de dev") return true;
            GetWindowThreadProcessId(window, out var pid);
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById((int)pid);
                if (process.ProcessName != "WidgetHost") return true;
            }
            catch (ArgumentException) { return true; }
            found = window;
            var style = GetStyle(window, ExtendedStyle);
            if ((style & Layered) == 0)
            {
                SetStyle(window, ExtendedStyle, style | Layered);
                if (Marshal.GetLastWin32Error() != 0) return true;
            }
            bool applied = SetLayeredWindowAttributes(window, 0, opacity, Alpha);
            if (!applied && (style & Layered) == 0) SetStyle(window, ExtendedStyle, style);
            return !applied;
        }, IntPtr.Zero);
        Widget = found;
    }
}
