using System.Text.Json;
using WidgetCore;

static class Cards
{
    public static Recipe Create(Reading? claude, Reading? codex, DateTimeOffset now, Machine? pc = null)
    {
        var png = PanelImage.Render(claude, codex, now, pc);
        var stamp = new[] { claude, codex }.Min(r => r?.At) ?? now;
        var text = $"IA {stamp:HH:mm} · PC {now:HH:mm:ss}";
        var card = new
        {
            version = 2, id = "agent-quotas", title = "PC de dev", kind = "note",
            card = new
            {
                type = "AdaptiveCard", version = "1.5",
                body = new object[]
                {
                    new { type = "Image", url = "data:image/png;base64," + Convert.ToBase64String(png),
                        size = "Stretch", altText = "Quotas IA, stockage, RAM, CPU et GPU" },
                    new { type = "TextBlock", text, size = "Small", isSubtle = true, wrap = true }
                }
            }
        };
        return Recipe.Parse(JsonSerializer.Serialize(card, Recipe.Json), allowPreview: false);
    }

    public static void Publish(Recipe recipe, bool install)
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
            if (!install) return;
            shelf.Replace(shelf.Find(recipe.Id) with { Dark = true });
            var group = shelf.Show(recipe.Id);
            group.Width = 372;
            group.Height = 450;
            group.FixedHeight = true;
        });
    }
}
