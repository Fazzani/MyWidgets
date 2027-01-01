# MyWidgets · Dev Pulse

MyWidgets brings Claude Code and Codex quotas, PC resource usage, and TCP port controls together in a single Windows desktop widget. Widget Canvas displays the card. MyWidgets collects the readings and adds interactive controls to the window.

![Dev Pulse in French, showing Claude Code and Codex quotas, disk space, system load, and port controls](docs/images/image.png)

## Languages

MyWidgets reads the Windows display language at startup. It supports **English** and **French**. All French locales use French. English is the default for every other locale. Restart MyWidgets after changing the Windows display language.

## Install

Use Windows 11 x64, PowerShell 7, and the .NET 11 SDK. Sign in to the Claude Code and Codex CLIs under your Windows account. From the repository root, run:

```powershell
pwsh -NoProfile -File .\Install.ps1
```

The script downloads Widget Canvas and cloudflared, checks their SHA-256 hashes and signatures, then builds and tests MyWidgets. It installs Widget Canvas if needed, registers the card, and creates a shortcut in the Windows Startup folder. It also replaces the two older prototype cards if present.

The shortcut points to the build directory. Run the installer again if you move the repository. MyWidgets uses WidgetCore from the Widget Canvas package. Check compatibility before changing the pinned version in the installer.

## Customize the card

- **AI** shows or hides Claude Code and Codex quotas. **PC** shows or hides storage and hardware readings. The card resizes and saves both preferences in `%LOCALAPPDATA%\MyWidgets\sections.txt`. The port controls stay available in every layout.
- **Awake** prevents automatic sleep. Choose 15 minutes, 30 minutes, 1 hour, 2 hours, 4 hours, or **Custom duration…** for 1 to 10,080 minutes. The button shows the time remaining. **Indefinitely** displays ∞.
- To release the request, click the countdown or ∞ and select **Stop keeping PC awake**. Closing MyWidgets also releases the request. Each launch starts with Awake off.

The display can still turn off and Windows can lock the session. You can put the PC to sleep manually.

## Read the gauges

| Indicator | What it shows | Refresh |
| --- | --- | --- |
| Claude Code and Codex | Quota remaining for each available 5-hour and 7-day window, time to reset, and local reset date and time | 5 min |
| C: and D: | Free space in GB and the fraction of each drive available | 15 s |
| RAM and CPU | Physical memory in use and processor load | 15 s |
| Intel and NVIDIA | Load on the busiest engine of each GPU | 15 s |

Below 15% remaining, the quota ring turns red and shows an exclamation mark. A dash marks a missing reading. Some Codex sessions report only the weekly window. If a session expires, sign in again through the relevant CLI. The last image stays visible when MyWidgets stops. Check the timestamps at the bottom of the card for freshness.

MyWidgets matches Windows GPU counters to adapters by DXGI identifier and sums process loads per engine. The widget runs at 80% opacity. The control bar follows the card and stays hidden from Alt+Tab.

## Manage a TCP port

Enter a port from 1 to 65535. Before stopping a process or sharing a service, check the process name and PID in the confirmation dialog.

- **Red square** forces the process to stop. This closes its other connections and may discard unsaved work.
- **Blue link** creates a public Cloudflare HTTPS tunnel to the local HTTP service. MyWidgets sends the local service a Host header of `localhost` with the selected port. It checks the public response before copying the URL to the Windows clipboard.
- **Cross** closes the active tunnel. Hover over it to see which port is shared. Close the current tunnel before sharing another port.

Anyone with the link can reach the service. The URL may appear in clipboard history. MyWidgets monitors the local process and port. Windows stops the associated cloudflared process when MyWidgets exits.

## Sessions and privacy

MyWidgets requests quota data through the local Codex app server and uses the local Claude Code session to retrieve usage from Anthropic. The CLIs manage sign-in. The Claude usage interface is internal and may change.

Widget Canvas stores readings in an image in its local library. The installer also writes a snapshot to `quotas.widgetcanvas`. You can skip manual import because the installer registers the card directly. Subsequent updates go to the local library.

Git ignores card exports, session files, downloaded tools, and build outputs. The Claude and Codex icons come from [Lobe Icons](https://github.com/lobehub/lobe-icons).

## Test

After installation, run the offline checks for calculations, rendering, and language selection:

```powershell
dotnet bin/Release/net11.0-windows/MyWidgets.dll --test
```

For the desktop test, keep the card visible and the port field empty. Leave the keyboard and mouse idle while the script types a port, waits for a refresh, minimizes the window, and restores it.

```powershell
.\Test-PortBar.ps1
```

## Stop and uninstall

Close any active tunnel and stop MyWidgets in Task Manager. Remove the MyWidgets shortcut from `shell:startup` to disable automatic launch. Remove the card from Widget Canvas.
