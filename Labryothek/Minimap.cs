using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The round map in the corner: a few cells around the player, north up.
/// </summary>
public partial class Minimap : ColorRect
{
    private const float Diameter = 220;

    private readonly ShaderMaterial look = new() { Shader = GD.Load<Shader>("res://minimap.gdshader") };
    private readonly Node2D arrow = new() { Position = Vector2.One * Diameter / 2 };

    public Minimap()
    {
        Material = look;
        MouseFilter = MouseFilterEnum.Ignore;
        (AnchorLeft, AnchorRight) = (1, 1);
        (OffsetLeft, OffsetRight, OffsetTop, OffsetBottom) = (-Diameter - 20, -20, 26, 26 + Diameter);

        var shape = new Vector2[] { new(0, -13), new(12, 13), new(0, 6), new(-12, 13) };
        arrow.AddChild(new Polygon2D { Polygon = shape, Color = Colors.White });
        arrow.AddChild(new Line2D { Points = shape, Closed = true, Width = 1.5f, DefaultColor = Colors.Black, Antialiased = true });
        AddChild(arrow);

        var north = new Label { Text = "N", Position = new Vector2(Diameter / 2 - 15, -15), Size = new Vector2(30, 30) };
        (north.HorizontalAlignment, north.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        north.AddThemeColorOverride("font_color", new Color("e04a3a"));
        var badge = new StyleBoxFlat { BgColor = new Color("1a120b"), BorderColor = new Color("9f8858") };
        badge.SetCornerRadiusAll(15);
        badge.SetBorderWidthAll(3);
        north.AddThemeStyleboxOverride("normal", badge);
        AddChild(north);
    }

    /// <summary>
    /// Draws the map anew: after a key was found or when the hint path changed.
    /// </summary>
    public void Paint(GameLogic game, List<Cell>? hint, int level) => look.SetShaderParameter("map", Picture(game, hint, level));

    /// <summary>
    /// A maze from above, one pixel per cell.
    /// </summary>
    /// <param name="level">In a tower: what lies on other levels is dark. Null = all alike.</param>
    public static ImageTexture Picture(GameLogic game, List<Cell>? hint = null, int? level = null)
    {
        var image = Image.CreateEmpty(game.Map.Max(c => c.X) + 1, game.Map.Max(c => c.Y) + 1, false, Image.Format.Rgba8);
        foreach (var cell in game.Map)
            image.SetPixel(cell.X, cell.Y, cell.Type switch
            {
                CellType.Wall => new Color("2a1d1480"),
                CellType.Start => new Color("5e9c4a"),
                CellType.End => new Color("e0b23a"),
                CellType.Key when !game.HasKey(cell.KeyColor) => new Color(cell.KeyColor switch { KeyColor.Gold => "ffe08a", KeyColor.Blue => "9cc8ff", _ => "d2a8ff" }),
                CellType.Door when !game.IsPassable(cell) => new Color(cell.KeyColor switch { KeyColor.Gold => "9a6a1c", KeyColor.Blue => "2e5296", _ => "5e2c8c" }),
                _ when game.Furniture.TryGetValue((cell.X, cell.Y), out var piece) => new Color(piece == Furniture.Table ? "7a5232" : "4a3f36"), // a table hides like a wardrobe
                _ when game.HidingSpots.ContainsKey((cell.X, cell.Y)) => new Color("7a5232"), // a wardrobe
                _ when cell.Stairs is { } stairs => new Color("8f5f3a").Lerp(new Color("e8c48c"), stairs.Part / 2f), // lighter upwards
                _ => new Color("b89f72")
            });
        foreach (var cell in hint ?? new List<Cell>())
            if (cell.Type is CellType.Path or CellType.Door)
                image.SetPixel(cell.X, cell.Y, new Color("f2d45c"));
        foreach (var cell in game.Map)
            if (level != null && cell.Type != CellType.Wall && cell.Level != level && !(cell.Stairs != null && cell.Level == level - 1))
                image.SetPixel(cell.X, cell.Y, image.GetPixel(cell.X, cell.Y).Lerp(new Color("2a1d14"), cell.Type is CellType.Key or CellType.End ? 0.3f : 0.62f));
        return ImageTexture.CreateFromImage(image);
    }

    public void Follow(float x, float z, float yaw)
    {
        look.SetShaderParameter("centre", new Vector2(x, z));
        arrow.Rotation = yaw;
    }
}
