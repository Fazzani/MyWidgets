using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;


if (args.Contains("--test"))
{
    var original = System.Globalization.CultureInfo.CurrentUICulture;
    try
    {
        foreach (var code in new[] { "en-US", "de-DE", "fr-FR", "fr-CA" })
        {
            System.Globalization.CultureInfo.CurrentUICulture = new(code);
            Checks.Run();
        }
    }
    finally { System.Globalization.CultureInfo.CurrentUICulture = original; }
    return;
}
using var gate = new Mutex(true, @"Local\MyWidgets.AgentQuotas", out var first);
if (!first) return;
bool install = args.Contains("--install");
if (args.Contains("--desktop"))
{
    _ = Glass.Maintain();
    PortBar.Start();
}
async Task<Reading> Read(Func<CancellationToken, Task<List<Window>>> fetch)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
    try
    {
        return new Reading(await fetch(timeout.Token), DateTimeOffset.Now);
    }
    catch (Exception ex)
    {
        string message = ex switch
        {
            UnauthorizedAccessException or HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden }
                => Ui.Pick("Session à renouveler", "Sign in again"),
            HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } => Ui.Pick("Trop de requêtes", "Too many requests"),
            _ => Ui.Pick("Source indisponible", "Source unavailable")
        };
        return new Reading([], DateTimeOffset.Now, message);
    }
}

using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
Reading[]? values = null;
Task<Reading[]>? refresh = null;
var next = DateTimeOffset.MinValue;
do
{
    if (refresh == null && DateTimeOffset.Now >= next)
    {
        refresh = Task.WhenAll(Read(Sources.Claude), Read(Sources.Codex));
        next = DateTimeOffset.Now.AddMinutes(5);
    }
    var pc = Machine.Capture();
    if (refresh != null && (refresh.IsCompleted || values == null))
    {
        values = await refresh;
        refresh = null;
    }
    bool preview = args.Contains("--preview");
    Cards.Update(values![0], values[1], DateTimeOffset.Now, pc, install, preview);
    if (preview) return;
    if (install) return;
    if (args.Contains("--desktop") && Process.GetProcessesByName("WidgetHost").Length == 0)
        Process.Start(new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\WindowsWidgetsWithAI.WidgetHost_qm13sbsk50jee!App"));
} while (await timer.WaitForNextTickAsync());

record Window(int Minutes, double Used, DateTimeOffset? Reset)
{
    public double Remaining(DateTimeOffset now)
    {
        if (!double.IsFinite(Used) || Used < 0 || Used > 100 || Reset <= now)
            throw new InvalidDataException();
        return 100 - Used;
    }

    public string ResetLabel() => Reset?.ToLocalTime().ToString(Ui.Pick("dd/MM  HH:mm", "MMM dd  HH:mm"), System.Globalization.CultureInfo.CurrentUICulture) ?? Ui.Pick("Date inconnue", "Unknown date");

    public string Delay(DateTimeOffset now)
    {
        if (Reset is not {} end) return "—";
        var span = end - now;
        if (span.TotalDays >= 1) return $"{span.Days} {Ui.Pick("j", "d")} {span.Hours} h";
        return span.TotalMinutes < 1 ? "< 1 min" : $"{span.Hours} h {span.Minutes:00}";
    }
}

record Reading(List<Window> Windows, DateTimeOffset At, string? Error = null)
{
    public string? Status(DateTimeOffset now)
    {
        if (Error != null) return Error;
        if (now - At >= TimeSpan.FromMinutes(10) || now < At) return Ui.Pick("Données périmées", "Stale data");
        return Windows.Any(w => w.Minutes is 300 or 10080) ? null : Ui.Pick("Quota indisponible", "Quota unavailable");
    }
}

static class Sources
{
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false });
    public static async Task<List<Window>> Claude(CancellationToken token)
    {
        var home = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        var file = Path.Combine(home, ".credentials.json");
        if (!File.Exists(file)) throw new UnauthorizedAccessException();
        var auth = JsonNode.Parse(await File.ReadAllTextAsync(file, token))?["claudeAiOauth"];
        if (auth?["accessToken"] == null || auth["expiresAt"]?.GetValue<long>() <= DateTimeOffset.Now.ToUnixTimeMilliseconds())
            throw new UnauthorizedAccessException();
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.anthropic.com/api/oauth/usage");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth["accessToken"]!.GetValue<string>());
        request.Headers.Add("anthropic-beta", "oauth-2025-04-20");
        using var response = await Client.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        var usage = JsonNode.Parse(await response.Content.ReadAsStringAsync(token))!;
        List<Window> windows = [];
        foreach (var (key, minutes) in new[] { ("five_hour", 300), ("seven_day", 10080) })
            if (usage[key] is JsonObject w && w["utilization"] is {} value)
                windows.Add(new(minutes, value.GetValue<double>(), w["resets_at"]?.GetValue<DateTimeOffset>()));
        return windows;
    }

    public static async Task<List<Window>> Codex(CancellationToken token)
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"npm\node_modules\@openai\codex\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin\codex.exe");
        using var process = Process.Start(new ProcessStartInfo(File.Exists(path) ? path : "codex.exe", "app-server")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        })!;
        process.BeginErrorReadLine();
        try
        {
            await process.StandardInput.WriteLineAsync("""{"id":1,"method":"initialize","params":{"clientInfo":{"name":"quota","version":"1"}}}""");
            await process.StandardInput.WriteLineAsync("""{"method":"initialized"}""");
            await process.StandardInput.WriteLineAsync("""{"id":2,"method":"account/rateLimits/read","params":{}}""");
            while (await process.StandardOutput.ReadLineAsync(token) is {} line)
            {
                var reply = JsonNode.Parse(line)!;
                if (reply["id"]?.ToString() != "2") continue;
                if (reply["error"] is {} error)
                {
                    if (error.ToString().Contains("401") || error.ToString().Contains("login", StringComparison.OrdinalIgnoreCase))
                        throw new UnauthorizedAccessException();
                    throw new InvalidDataException();
                }
                var limits = reply["result"]!["rateLimitsByLimitId"]?["codex"] ?? reply["result"]!["rateLimits"]!;
                List<Window> windows = [];
                foreach (var key in new[] { "primary", "secondary" })
                    if (limits[key] is JsonObject w && w["windowDurationMins"] is {} minutes && w["usedPercent"] is {} used)
                        windows.Add(new(minutes.GetValue<int>(), used.GetValue<double>(),
                            w["resetsAt"] is {} reset ? DateTimeOffset.FromUnixTimeSeconds(reset.GetValue<long>()) : null));
                return windows;
            }
            throw new InvalidDataException();
        }
        finally
        {
            process.StandardInput.Close();
            if (!process.WaitForExit(1500)) process.Kill(true);
        }
    }
}
