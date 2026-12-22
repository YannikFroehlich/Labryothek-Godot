using Godot;

namespace Labryothek;

/// <summary>
/// A dark panel that says what which key does, with the keys drawn as keys.
/// </summary>
public partial class KeyCaps : PanelContainer
{
    private readonly VBoxContainer lines = new();
    private readonly int size;
    private string shown = "";

    public KeyCaps(int size)
    {
        this.size = size;
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddThemeStyleboxOverride("panel", Box(new Color(0.07f, 0.045f, 0.03f, 0.72f), new Color(0.62f, 0.53f, 0.35f, 0.45f), 1, 10, size * 0.6f, size * 0.4f));
        lines.AddThemeConstantOverride("separation", size / 4);
        AddChild(lines);
    }

    /// <summary>
    /// Each line: its keys (none = only text) and what they do. No lines = hidden.
    /// </summary>
    public void Show(params (string[] keys, string text)[] content)
    {
        string now = string.Join("\n", content.Select(line => $"{string.Join("+", line.keys)} {line.text}"));
        if (now == shown)
            return;
        shown = now;
        Visible = content.Length > 0;
        foreach (var line in lines.GetChildren())
        {
            line.Free();
        }
        bool list = content.Length > 1;
        foreach (var (keys, text) in content)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", size / 2);
            var caps = new HBoxContainer { CustomMinimumSize = new Vector2(list ? size * 6.6f : 0, 0) }; // below each other
            caps.AddThemeConstantOverride("separation", size / 6);
            foreach (string key in keys)
            {
                var cap = new Label { Text = key, CustomMinimumSize = new Vector2(size * 1.5f, 0), HorizontalAlignment = HorizontalAlignment.Center };
                var look = Box(new Color("efe0bd"), new Color("8d744a"), 0, 6, size * 0.4f, size * 0.08f);
                look.BorderWidthBottom = Math.Max(2, size / 8); // seen a little from above, like a real key
                cap.AddThemeStyleboxOverride("normal", look);
                cap.AddThemeColorOverride("font_color", new Color("2a1a10"));
                cap.AddThemeFontSizeOverride("font_size", size);
                caps.AddChild(cap);
            }
            caps.Visible = keys.Length > 0;
            row.AddChild(caps);
            var label = new Label { Text = text };
            label.AddThemeFontSizeOverride("font_size", size);
            row.AddChild(label);
            lines.AddChild(row);
        }
    }

    /// <summary>
    /// What is written on it, for the check.
    /// </summary>
    public string Shown => shown;

    private static StyleBoxFlat Box(Color fill, Color border, int width, int round, float beside, float above)
    {
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = border, ContentMarginLeft = beside, ContentMarginRight = beside, ContentMarginTop = above, ContentMarginBottom = above };
        box.SetBorderWidthAll(width);
        box.SetCornerRadiusAll(round);
        return box;
    }
}
