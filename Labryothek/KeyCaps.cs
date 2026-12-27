using Godot;

namespace Labryothek;

/// <summary>
/// A dark panel that says what which key does, with the keys drawn as keys and the mouse as a mouse.
/// </summary>
public partial class KeyCaps : PanelContainer
{
    private readonly BoxContainer lines;
    private readonly int size;
    private string shown = "";

    /// <param name="across">All beside each other instead of below each other.</param>
    public KeyCaps(int size, bool across = false)
    {
        this.size = size;
        lines = new BoxContainer { Vertical = !across };
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        AddThemeStyleboxOverride("panel", Box(new Color(0.07f, 0.045f, 0.03f, 0.72f), new Color(0.62f, 0.53f, 0.35f, 0.45f), 1, 10, size * 0.6f, size * 0.4f));
        lines.AddThemeConstantOverride("separation", across ? size * 4 / 3 : size / 4);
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
        bool list = content.Length > 1 && lines.Vertical;
        foreach (var (keys, text) in content)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", size / 2);
            var caps = new HBoxContainer { CustomMinimumSize = new Vector2(list ? size * 6.6f : 0, 0) }; // below each other
            caps.AddThemeConstantOverride("separation", size / 6);
            foreach (string key in keys)
            {
                if (key.StartsWith("Mouse "))
                {
                    caps.AddChild(new MouseIcon(key[6..], size));
                    continue;
                }
                if (key.StartsWith("Touch "))
                {
                    caps.AddChild(Touch.Icon(key[6..], size * 1.9f));
                    continue;
                }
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

    /// <summary>
    /// A mouse with the button in gold that is meant: "left", "right", "middle" (pressed) or "wheel" (turned); "look" = moved.
    /// </summary>
    private partial class MouseIcon : Control
    {
        private readonly string part;

        public MouseIcon(string part, int size)
        {
            this.part = part;
            CustomMinimumSize = new Vector2(size * 1.15f, size * 1.6f);
            (MouseFilter, SizeFlagsVertical) = (MouseFilterEnum.Ignore, SizeFlags.ShrinkCenter);
        }

        public override void _Draw()
        {
            Color bone = new("efe0bd"), edge = new("8d744a"), gold = new("e8a21c");
            float w = Size.X, h = Size.Y, half = h * 0.42f;
            void Part(Rect2 at, Color color, int leftTop, int rightTop, int bottom)
            {
                var box = new StyleBoxFlat { BgColor = color, CornerRadiusTopLeft = leftTop, CornerRadiusTopRight = rightTop, CornerRadiusBottomLeft = bottom, CornerRadiusBottomRight = bottom };
                DrawStyleBox(box, at);
            }
            int round = (int)(w / 2);
            Part(new Rect2(0, 0, w, h), edge, round, round, round);
            Part(new Rect2(1.5f, half + 1, w - 3, h - half - 2.5f), bone, 0, 0, round);
            Part(new Rect2(1.5f, 1.5f, w / 2 - 2.2f, half - 2), part == "left" ? gold : bone, round, 0, 0);
            Part(new Rect2(w / 2 + 0.7f, 1.5f, w / 2 - 2.2f, half - 2), part == "right" ? gold : bone, 0, round, 0);
            bool wheel = part is "wheel" or "middle";
            float wide = w * (wheel ? 0.3f : 0.2f), high = h * (wheel ? 0.34f : 0.24f);
            Part(new Rect2((w - wide) / 2 - 1.5f, h * 0.23f - high / 2 - 1.5f + 2, wide + 3, high + 3), new Color("2a1a10"), 4, 4, 4);
            Part(new Rect2((w - wide) / 2, h * 0.23f - high / 2 + 2, wide, high), wheel ? gold : edge, 3, 3, 3);
            if (part == "look") // to both sides
                foreach (int way in new[] { -1, 1 })
                {
                    var tip = new Vector2(w / 2 + way * w * 0.36f, h * 0.68f);
                    DrawColoredPolygon(new[] { tip, tip + new Vector2(-way * w * 0.2f, -h * 0.11f), tip + new Vector2(-way * w * 0.2f, h * 0.11f) }, new Color("2a1a10"));
                }
            if (part == "wheel") // up and down
                foreach (int way in new[] { -1, 1 })
                {
                    var tip = new Vector2(w / 2, h * 0.73f + way * h * 0.17f);
                    DrawColoredPolygon(new[] { tip, tip + new Vector2(-w * 0.2f, -way * h * 0.12f), tip + new Vector2(w * 0.2f, -way * h * 0.12f) }, new Color("2a1a10"));
                }
        }
    }

    private static StyleBoxFlat Box(Color fill, Color border, int width, int round, float beside, float above)
    {
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = border, ContentMarginLeft = beside, ContentMarginRight = beside, ContentMarginTop = above, ContentMarginBottom = above };
        box.SetBorderWidthAll(width);
        box.SetCornerRadiusAll(round);
        return box;
    }
}
