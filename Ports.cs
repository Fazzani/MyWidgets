using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

static class Ports
{
    public static int Parse(string input)
    {
        if (!ushort.TryParse(input.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port == 0)
            throw new InvalidDataException("Saisis un port TCP entre 1 et 65535.");
        return port;
    }

    public static int Owner(int port, bool localOnly)
    {
        dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
        dynamic service = locator.ConnectServer(".", @"root\StandardCimv2");
        var owners = new HashSet<int>();
        foreach (dynamic row in service.ExecQuery($"SELECT * FROM MSFT_NetTCPConnection WHERE LocalPort={port} AND State=2"))
        {
            string address = row.Properties_.Item("LocalAddress").Value;
            if (localOnly && address != "127.0.0.1" && address != "0.0.0.0") continue;
            owners.Add(Convert.ToInt32(row.Properties_.Item("OwningProcess").Value));
        }
        if (owners.Count == 0)
            throw new InvalidDataException(localOnly ? $"Aucun service sur 127.0.0.1:{port}." : $"Aucun service TCP sur le port {port}.");
        if (owners.Count != 1) throw new InvalidDataException("Plusieurs processus écoutent ce port.");
        return owners.Single();
    }

    public static Process Inspect(int port, bool publish)
    {
        int pid = Owner(port, publish);
        if (pid <= 4 || pid == Environment.ProcessId)
            throw new InvalidDataException("Ce processus est protégé.");
        var process = Process.GetProcessById(pid);
        try
        {
            if (process.SessionId != Process.GetCurrentProcess().SessionId ||
                process.ProcessName is "WidgetHost" or "explorer" or "winlogon" or "csrss" or "dwm" or "lsass")
                throw new InvalidDataException("Ce processus est protégé.");
            _ = process.Handle;
            return process;
        }
        catch { process.Dispose(); throw; }
    }

    public static void Verify(Process process, int port, bool publish)
    {
        if (process.HasExited || Owner(port, publish) != process.Id || process.HasExited)
            throw new InvalidDataException("Le propriétaire du port a changé. Vérifie à nouveau.");
    }

    public static string? PublicUrl(string line) =>
        Regex.Match(line, @"(?<!\S)https://[a-z0-9-]+\.trycloudflare\.com(?=\s|$)", RegexOptions.CultureInvariant) is { Success: true } match
            ? match.Value : null;

    public static Process StartTunnel(int port)
    {
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "cloudflared.exe"))
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true
        };
        foreach (var arg in new[] { "tunnel", "--no-autoupdate", "--metrics", "127.0.0.1:0",
            "--http-host-header", $"localhost:{port}", "--url", $"http://127.0.0.1:{port}" })
            info.ArgumentList.Add(arg);
        return Process.Start(info)!;
    }

    static readonly HttpClient Probe = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = TimeSpan.FromSeconds(6) };

    public static async Task CheckPublicResponse(string url, CancellationToken token)
    {
        if (PublicUrl(url) != url) throw new InvalidDataException("Adresse du tunnel invalide.");
        for (int attempt = 1; attempt <= 6; attempt++)
        {
            try
            {
                using var response = await Probe.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
                var code = (int)response.StatusCode;
                if (response.IsSuccessStatusCode || code is 401 or 403) return;
                if (code >= 300 && code < 400 && response.Headers.Location is {} location)
                {
                    var destination = new Uri(new Uri(url), location);
                    if (destination.IsLoopback)
                        throw new InvalidDataException("Le service redirige vers localhost. Tunnel fermé.");
                    return;
                }
                if (code is 400 or 404 || attempt == 6)
                    throw new InvalidDataException($"Le lien public renvoie HTTP {code}. Tunnel fermé.");
            }
            catch (HttpRequestException) when (attempt < 6) { }
            catch (TaskCanceledException) when (!token.IsCancellationRequested && attempt < 6) { }
            await Task.Delay(1250, token);
        }
    }

    public static async Task<string> WaitForLink(Process process, CancellationToken token)
    {
        var link = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var connected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void InspectLine(object sender, DataReceivedEventArgs args)
        {
            if (args.Data is not string line) return;
            if (PublicUrl(line) is {} url) link.TrySetResult(url);
            if (line.Contains("Registered tunnel connection", StringComparison.Ordinal)) connected.TrySetResult();
        }
        process.OutputDataReceived += InspectLine;
        process.ErrorDataReceived += InspectLine;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        var ready = Task.WhenAll(link.Task, connected.Task);
        var exit = process.WaitForExitAsync(token);
        if (await Task.WhenAny(ready, exit) != ready || process.HasExited)
            throw new InvalidDataException("Connexion au tunnel impossible. Vérifie le réseau et Cloudflare.");
        return await link.Task;
    }
}
