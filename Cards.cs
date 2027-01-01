using System.Text.Json;
using WidgetCore;

[Flags]
enum Sections { None = 0, Ai = 1, Hardware = 2, All = Ai | Hardware }

static class Cards
{
    static readonly string Settings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MyWidgets", "sections.txt");
    static readonly object Sync = new();
    static (Reading? Claude, Reading? Codex, DateTimeOffset At, Machine? Pc)? latest;
    public static Sections Visible { get; private set; } = LoadSections();

    static Sections LoadSections()
    {
        try
        {
            if (File.Exists(Settings) && Enum.TryParse<Sections>(File.ReadAllText(Settings), out var value) &&
                (value & ~Sections.All) == 0) return value;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return Sections.All;
    }

    public static void Toggle(Sections section)
    {
        lock (Sync)
        {
            var next = Visible ^ section;
            Directory.CreateDirectory(Path.GetDirectoryName(Settings)!);
            File.WriteAllText(Settings, next.ToString());
            Visible = next;
            if (latest is {} last)
                Publish(Create(last.Claude, last.Codex, last.At, last.Pc, next), false, true);
        }
    }

    public static void Update(Reading claude, Reading codex, DateTimeOffset now, Machine pc, bool install, bool preview)
    {
        lock (Sync)
        {
            latest = (claude, codex, now, pc);
            var recipe = Create(claude, codex, now, pc, Visible);
            if (install || preview) File.WriteAllText("quotas.widgetcanvas", recipe.Export());
            if (!install && preview) return;
            Publish(recipe, install, install);
        }
    }

    public static Recipe Create(Reading? claude, Reading? codex, DateTimeOffset now, Machine? pc = null, Sections visible = Sections.All)
    {
        var png = PanelImage.Render(claude, codex, now, pc, visible);
        var stamp = new[] { claude, codex }.Min(r => r?.At) ?? now;
        var text = Ui.Pick($"IA {stamp:HH:mm} · PC {now:HH:mm:ss}", $"AI {stamp:HH:mm} · PC {now:HH:mm:ss}");
        var card = new
        {
            version = 2, id = "agent-quotas", title = "Dev Pulse", kind = "note",
            card = new
            {
                type = "AdaptiveCard", version = "1.5",
                body = new object[]
                {
                    new { type = "Image", url = "data:image/png;base64," + Convert.ToBase64String(png),
                        size = "Stretch", altText = Ui.Pick("Quotas IA, stockage, RAM, CPU et GPU", "AI quotas, storage, RAM, CPU and GPU") },
                    new { type = "TextBlock", text, size = "Small", isSubtle = true, wrap = true }
                }
            }
        };
        return Recipe.Parse(JsonSerializer.Serialize(card, Recipe.Json), allowPreview: false);
    }

    public static void Publish(Recipe recipe, bool install, bool resize = false)
    {
        var storage = new Store(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages", "WindowsWidgetsWithAI.WidgetHost_qm13sbsk50jee", "LocalState"));
        storage.Change(shelf =>
        {
            if (!install && !shelf.Widgets.Any(w => w.Recipe.Id == recipe.Id)) return;
            if (install)
            {
                foreach (var id in new[] { "quota-claude", "quota-codex" })
                {
                    if (!shelf.Widgets.Any(w => w.Recipe.Id == id && w.Recipe.Field == "remaining")) continue;
                    shelf.Hide(id);
                    shelf.Widgets.Remove(shelf.Find(id));
                }
            }
            shelf.Apply(recipe);
            if (!resize) return;
            shelf.Replace(shelf.Find(recipe.Id) with { Dark = true });
            var group = shelf.Show(recipe.Id);
            if (install) group.Width = 372;
            int content = (Visible.HasFlag(Sections.Ai) ? 460 : 0) + (Visible.HasFlag(Sections.Hardware) ? 204 : 0);
            group.Height = Math.Max(160, 116 + (int)Math.Ceiling((group.Width - 50) * content / 640d));
            group.FixedHeight = true;
        });
    }
}
