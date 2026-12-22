using Godot;

namespace Labryothek;

/// <summary>
/// The frame rate as a small plate, dark with a brass rim like the map and its N.
/// </summary>
public partial class FrameRate : PanelContainer
{
    private readonly Label number = Line(28, "f5deb3"), unit = Line(17, "c9ab74");

    public FrameRate()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var plate = new StyleBoxFlat { BgColor = new Color("1a120be0"), BorderColor = new Color("9f8858"), ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 3, ContentMarginBottom = 3, ShadowColor = new Color(0, 0, 0, 0.35f), ShadowSize = 4 };
        plate.SetBorderWidthAll(2);
        plate.SetCornerRadiusAll(10);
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
        label.AddThemeColorOverride("font_color", new Color(color));
        return label;
    }

    public void Show(double rate) => number.Text = $"{rate:0}";
}
