using Godot;

namespace Labryothek;

/// <summary>
/// The frame rate as a small plate, dark with a brass rim like the map and its N.
/// </summary>
public partial class FrameRate : PanelContainer
{
    private readonly Label number = Line(28, "hud_text"), unit = Line(17, "notice_quiet");

    public FrameRate()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var plate = Skin.Box(Skin.Tint("map_ground") with { A = 0.88f }, Skin.Tint("map_edge"), round: 10);
        (plate.ContentMarginLeft, plate.ContentMarginRight, plate.ContentMarginTop, plate.ContentMarginBottom, plate.ShadowColor, plate.ShadowSize) = (14, 14, 3, 3, new Color(0, 0, 0, 0.35f), 4);
        AddThemeStyleboxOverride("panel", plate);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 7);
        AddChild(row);
        number.HorizontalAlignment = HorizontalAlignment.Right;
        number.CustomMinimumSize = new Vector2(48, 0); // three digits: the plate keeps its size
        unit.Text = "FPS";
        row.AddChild(number);
        row.AddChild(unit);
    }

    private static Label Line(int size, string color)
    {
        var label = new Label { VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.Fill };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", Skin.Tint(color));
        return label;
    }

    public void Show(double rate) => number.Text = $"{rate:0}";
}
