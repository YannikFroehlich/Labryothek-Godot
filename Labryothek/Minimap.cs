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
    public void Paint(GameLogic game, List<Cell>? hint, int level)
    {
        look.SetShaderParameter("map", Picture(game, hint, level));
        look.SetShaderParameter("fine", 1);
    }

    public void Paint(Plan plan, IReadOnlyList<Vector2> hint, Func<KeyColor, bool> held)
    {
        look.SetShaderParameter("map", Picture(plan, hint, held));
        look.SetShaderParameter("fine", Fine);
    }

    private const int Fine = 8; // pixels per unit
    private static (Plan? plan, byte[] pixels) drawn; // without the hint

    /// <summary>
    /// A ground plan from above.
    /// </summary>
    public static ImageTexture Picture(Plan plan, IReadOnlyList<Vector2>? hint = null, Func<KeyColor, bool>? held = null)
    {
        int wide = (int)(plan.Wide * Fine), deep = (int)(plan.Deep * Fine);
        void Draw(byte[] on, double x, double z, double radius, string color)
        {
            var (r, g, b) = (Convert.ToByte(color[..2], 16), Convert.ToByte(color[2..4], 16), Convert.ToByte(color[4..], 16));
            for (int row = Math.Max(0, (int)((z - radius) * Fine)); row <= Math.Min(deep - 1, (z + radius) * Fine); row++)
                for (int column = Math.Max(0, (int)((x - radius) * Fine)); column <= Math.Min(wide - 1, (x + radius) * Fine); column++)
                    if (new Vector2((column + 0.5f) / Fine - (float)x, (row + 0.5f) / Fine - (float)z).Length() < radius)
                        (on[(row * wide + column) * 4], on[(row * wide + column) * 4 + 1], on[(row * wide + column) * 4 + 2]) = (r, g, b);
        }
        if (drawn.plan != plan)
        {
            var fresh = new byte[wide * deep * 4];
            Color floor = new("b89f72"), hall = new("d0b888"), wall = new("2a1d14"), edge = new("6b4a2c");
            for (int row = 0; row < deep; row++)
                for (int column = 0; column < wide; column++)
                {
                    double x = (column + 0.5) / Fine, z = (row + 0.5) / Fine;
                    float away = (float)plan.Bare(x, z);
                    var color = away > 0.2f ? wall : wall.Lerp(edge, Mathf.Clamp((0.2f - away) * 6, 0, 1)).Lerp(away < -0.4f && plan.RoomAt(x, z) != null ? hall : floor, Mathf.Clamp(0.5f - away * Fine, 0, 1));
                    int at = (row * wide + column) * 4;
                    (fresh[at], fresh[at + 1], fresh[at + 2], fresh[at + 3]) = ((byte)color.R8, (byte)color.G8, (byte)color.B8, 255);
                }
            Draw(fresh, plan.Start.X, plan.Start.Z, 0.4, "5e9c4a");
            Draw(fresh, plan.Goal.X, plan.Goal.Z, 0.4, "e0b23a");
            foreach (var thing in plan.Things.Where(t => t.Block != null))
                for (double by = -thing.Block!.Wide; by <= thing.Block.Wide; by += 0.08)
                    Draw(fresh, thing.At.X - thing.Block.Way.Z * by, thing.At.Z + thing.Block.Way.X * by, thing.Block.Deep, thing.Kind switch { "palm" or "fern" or "bigleaf" or "shrub" => "6f8a4a", "column" or "bust" or "fireplace" => "6d6459", _ => "8a6238" });
            drawn = (plan, fresh);
        }
        var pixels = (byte[])drawn.pixels.Clone();
        void Line(Block block, string color, double thick)
        {
            Spot aside = new(-block.Way.Z, block.Way.X);
            for (double by = -block.Wide; by <= block.Wide; by += 0.1)
                Draw(pixels, block.At.X + aside.X * by, block.At.Z + aside.Z * by, thick, color);
        }
        foreach (var shelf in plan.Shelves.Values)
            Line(shelf, "2a1d14", 0.4);
        foreach (var wardrobe in plan.Wardrobes)
            Line(wardrobe, "7a5232", 0.22);
        foreach (var door in plan.Doors.Where(d => !d.Open))
            Line(door, door.Color switch { KeyColor.Gold => "9a6a1c", KeyColor.Blue => "2e5296", _ => "5e2c8c" }, 0.2);
        foreach (var (at, color) in plan.Keys.Where(k => held?.Invoke(k.Color) != true))
            Draw(pixels, at.X, at.Z, 0.38, color switch { KeyColor.Gold => "ffe08a", KeyColor.Blue => "9cc8ff", _ => "d2a8ff" });
        foreach (var at in hint ?? Array.Empty<Vector2>())
            Draw(pixels, at.X, at.Y, 0.14, "f2d45c");
        return ImageTexture.CreateFromImage(Image.CreateFromData(wide, deep, false, Image.Format.Rgba8, pixels));
    }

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
