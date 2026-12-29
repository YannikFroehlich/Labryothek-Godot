using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The round map in the corner: a few cells around the player, north up.
/// </summary>
public partial class Minimap : ColorRect
{
    private const float Diameter = 220;

    private readonly ShaderMaterial look = Skin.Paint(new() { Shader = GD.Load<Shader>("res://minimap.gdshader") }, "map_ground", "map_edge", "map_wall", "map_rim");
    private readonly Node2D arrow = new() { Position = Vector2.One * Diameter / 2 };

    public Minimap()
    {
        Material = look;
        MouseFilter = MouseFilterEnum.Ignore;
        (AnchorLeft, AnchorRight) = (1, 1);
        (OffsetLeft, OffsetRight, OffsetTop, OffsetBottom) = (-Diameter - 20, -20, 26, 26 + Diameter);

        var shape = new Vector2[] { new(0, -11), new(9, 10), new(0, 5), new(-9, 10) };
        arrow.AddChild(new Polygon2D { Polygon = shape, Color = Skin.Tint("map_you") });
        arrow.AddChild(new Line2D { Points = shape, Closed = true, Width = 1.5f, DefaultColor = Colors.Black, Antialiased = true });
        AddChild(mate);
        AddChild(sign);
        AddChild(arrow);

        var north = new Label { Text = "N", Position = new Vector2(Diameter / 2 - 15, -15), Size = new Vector2(30, 30) };
        (north.HorizontalAlignment, north.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        north.AddThemeColorOverride("font_color", Skin.Tint("map_north"));
        var badge = new StyleBoxFlat { BgColor = Skin.Tint("map_ground"), BorderColor = Skin.Tint("map_edge") };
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

    /// <param name="level">In a tower: what lies on other levels is dark.</param>
    public void Paint(Plan plan, IReadOnlyList<Vector2> hint, Func<KeyColor, bool> held, int level)
    {
        var image = Drawn(plan, hint, held, forMinimap: true, level);
        if (map != null && map.GetSize() == image.GetSize())
            map.Update(image); // the same texture again: a new one each time would cost far more
        else
            map = ImageTexture.CreateFromImage(image);
        look.SetShaderParameter("map", map);
        look.SetShaderParameter("fine", Fine);
    }

    private ImageTexture? map;

    private const int Fine = 8; // pixels per unit
    private static (Plan? plan, byte[] pixels, byte[] levels) drawn; // without the hint; two levels for each pixel, the same one but on stairs
    private static (Plan? plan, string state, byte[] pixels) furnished; // with what moves, opens or is taken, as it was the last time

    /// <summary>
    /// A ground plan from above.
    /// </summary>
    /// <param name="forMinimap">Without its walls: alpha says how far away they are, so minimap.gdshader draws them sharp at any size.</param>
    public static ImageTexture Picture(Plan plan) => ImageTexture.CreateFromImage(Drawn(plan));

    public static Image Drawn(Plan plan, IReadOnlyList<Vector2>? hint = null, Func<KeyColor, bool>? held = null, bool forMinimap = false, int? level = null)
    {
        int wide = (int)(plan.Wide * Fine), deep = (int)(plan.Deep * Fine);
        // Everything has soft edges, one pixel wide
        void Paint(byte[] on, double x, double z, double reach, Func<Spot, double> distance, string color)
        {
            var (r, g, b) = (Convert.ToByte(color[..2], 16), Convert.ToByte(color[2..4], 16), Convert.ToByte(color[4..], 16));
            reach += 1.0 / Fine;
            for (int row = Math.Max(0, (int)((z - reach) * Fine)); row <= Math.Min(deep - 1, (z + reach) * Fine); row++)
                for (int column = Math.Max(0, (int)((x - reach) * Fine)); column <= Math.Min(wide - 1, (x + reach) * Fine); column++)
                {
                    double much = Math.Clamp(0.5 - distance(new((column + 0.5) / Fine, (row + 0.5) / Fine)) * Fine, 0, 1);
                    int at = (row * wide + column) * 4;
                    if (much > 0)
                        (on[at], on[at + 1], on[at + 2]) = (Mix(on[at], r, much), Mix(on[at + 1], g, much), Mix(on[at + 2], b, much));
                }
        }
        static byte Mix(byte from, byte to, double much) => (byte)(from + (to - from) * much + 0.5);
        void Dot(byte[] on, double x, double z, double radius, string color) => Paint(on, x, z, radius, p => (p - new Spot(x, z)).Length - radius, color);
        void Fill(byte[] on, Block block, string color) => Paint(on, block.At.X, block.At.Z, Math.Max(block.Wide, block.Deep) * 1.42, block.Distance, color);
        if (drawn.plan != plan)
        {
            var fresh = new byte[wide * deep * 4];
            var levels = new byte[plan.Storeys.Count > 0 ? wide * deep * 2 : 0];
            Color floor = Skin.Tint("map_floor"), hall = Skin.Tint("map_hall");
            Parallel.For(0, deep, row => // or the loading screen would stand still
            {
                for (int column = 0; column < wide; column++)
                {
                    double x = (column + 0.5) / Fine, z = (row + 0.5) / Fine;
                    float away = (float)plan.Bare(x, z);
                    var color = floor.Lerp(hall, away < 0.2f && plan.RoomAt(x, z) != null ? 1 : 0);
                    if (levels.Length > 0)
                    {
                        byte its = (byte)plan.LevelAt(x, z);
                        (levels[(row * wide + column) * 2], levels[(row * wide + column) * 2 + 1]) = (its, (byte)(plan.FlightAt(x, z) != null ? its + 1 : its));
                    }
                    if (plan.FlightAt(x, z) is { } flight) // every other step, lighter upwards
                        color = new Color("8f5f3a").Lerp(new Color("e8c48c"), (float)Math.Floor(Math.Clamp(flight.Along(new(x, z)), 0, 0.999) * 8) / 7);
                    int at = (row * wide + column) * 4;
                    (fresh[at], fresh[at + 1], fresh[at + 2], fresh[at + 3]) = ((byte)color.R8, (byte)color.G8, (byte)color.B8, (byte)Math.Clamp(127.5 + away * 127, 0, 255));
                }
            });
            Dot(fresh, plan.Start.X, plan.Start.Z, 0.4, "5e9c4a");
            Dot(fresh, plan.Goal.X, plan.Goal.Z, 0.4, "e0b23a");
            foreach (var thing in plan.Things.Where(t => t.Block != null))
                Fill(fresh, thing.Block!, thing.Kind switch { "palm" or "fern" or "bigleaf" or "shrub" or "snakeplant" or "ficus" or "ivystand" or "lily" or "dragontree" or "withered" => "6f8a4a", "column" or "bust" or "fireplace" => "6d6459", _ => "8a6238" });
            drawn = (plan, fresh, levels);
        }
        string state = $"{string.Join(",", plan.Shelves.Keys)} {string.Concat(plan.Doors.Select(d => d.Open ? 'o' : 'x'))} {string.Concat(plan.Keys.Select(k => held?.Invoke(k.Color) == true ? 'o' : 'x'))}";
        if (furnished.plan != plan || furnished.state != state)
        {
            var on = (byte[])drawn.pixels.Clone();
            foreach (var shelf in plan.Shelves.Values)
                Fill(on, shelf, Skin.Hex("map_wall"));
            foreach (var wardrobe in plan.Wardrobes)
                Fill(on, wardrobe, "7a5232");
            foreach (var door in plan.Doors.Where(d => !d.Open))
                Fill(on, new Block { At = door.At, Turn = door.Turn, Wide = door.Wide, Deep = 0.2 }, door.Color switch { KeyColor.Gold => "c98a1c", KeyColor.Blue => "2f62c4", _ => "7a35ba" });
            foreach (var (at, color) in plan.Keys.Where(k => held?.Invoke(k.Color) != true))
                Dot(on, at.X, at.Z, 0.42, color switch { KeyColor.Gold => "ffe08a", KeyColor.Blue => "9cc8ff", _ => "d2a8ff" });
            furnished = (plan, state, on);
        }
        var pixels = (byte[])furnished.pixels.Clone();
        foreach (var at in hint ?? Array.Empty<Vector2>())
            Dot(pixels, at.X, at.Y, 0.17, Skin.Hex("map_hint"));
        var (red, green, blue) = Skin.Tint("map_wall") is var stone ? ((byte)stone.R8, (byte)stone.G8, (byte)stone.B8) : default;
        if (level is { } here && plan.Storeys.Count > 0)
        {
            var levels = drawn.levels;
            for (int pixel = 0; pixel < wide * deep; pixel++)
                if (levels[pixel * 2] != here && levels[pixel * 2 + 1] != here && pixel * 4 is var at)
                    (pixels[at], pixels[at + 1], pixels[at + 2]) = ((byte)((pixels[at] * 3 + red * 5) / 8), (byte)((pixels[at + 1] * 3 + green * 5) / 8), (byte)((pixels[at + 2] * 3 + blue * 5) / 8));
            Dot(pixels, plan.Goal.X, plan.Goal.Z, 0.4, "e0b23a"); // seen from everywhere
        }
        if (!forMinimap)
            for (int at = 0; at < pixels.Length; at += 4) // the walls, as the shader does it
            {
                double wall = Math.Clamp(0.5 + (pixels[at + 3] - 127.5) / 127 * Fine, 0, 1);
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (Mix(pixels[at], red, wall), Mix(pixels[at + 1], green, wall), Mix(pixels[at + 2], blue, wall), 255);
            }
        return Image.CreateFromData(wide, deep, false, Image.Format.Rgba8, pixels);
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
                CellType.Wall => Skin.Tint("map_wall") with { A = 0.5f },
                CellType.Start => new Color("5e9c4a"),
                CellType.End => new Color("e0b23a"),
                CellType.Key when !game.HasKey(cell.KeyColor) => new Color(cell.KeyColor switch { KeyColor.Gold => "ffe08a", KeyColor.Blue => "9cc8ff", _ => "d2a8ff" }),
                CellType.Door when !game.IsPassable(cell) => new Color(cell.KeyColor switch { KeyColor.Gold => "9a6a1c", KeyColor.Blue => "2e5296", _ => "5e2c8c" }),
                _ when game.Furniture.TryGetValue((cell.X, cell.Y), out var piece) => new Color(piece == Furniture.Table ? "7a5232" : "4a3f36"), // a table hides like a wardrobe
                _ when game.HidingSpots.ContainsKey((cell.X, cell.Y)) => new Color("7a5232"), // a wardrobe
                _ when cell.Stairs is { } stairs => new Color("8f5f3a").Lerp(new Color("e8c48c"), stairs.Part / 2f), // lighter upwards
                _ => Skin.Tint("map_floor")
            });
        foreach (var cell in hint ?? new List<Cell>())
            if (cell.Type is CellType.Path or CellType.Door)
                image.SetPixel(cell.X, cell.Y, Skin.Tint("map_hint"));
        foreach (var cell in game.Map)
            if (level != null && cell.Type != CellType.Wall && cell.Level != level && !(cell.Stairs != null && cell.Level == level - 1))
                image.SetPixel(cell.X, cell.Y, image.GetPixel(cell.X, cell.Y).Lerp(Skin.Tint("map_wall"), cell.Type is CellType.Key or CellType.End ? 0.3f : 0.62f));
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>
    /// Where the partner is, if two play; at the rim if they are farther away.
    /// </summary>
    public Vector2? Mate { get; set; }

    /// <summary>
    /// What one of the two shows the other.
    /// </summary>
    public (Vector2 At, Color Color)? Sign { get; set; }

    private readonly Polygon2D sign = new() { Polygon = new Vector2[] { new(0, -11), new(11, 0), new(0, 11), new(-11, 0) }, Visible = false };

    private const float Cells = 7.5f; // from the middle to the rim, as in the shader
    private readonly Polygon2D mate = new() { Polygon = Enumerable.Range(0, 16).Select(i => Vector2.FromAngle(i * Mathf.Tau / 16) * 7).ToArray(), Color = new Color("ff9d3c"), Visible = false };

    public void Follow(float x, float z, float yaw)
    {
        Vector2 On(Vector2 other) => Vector2.One * Diameter / 2 + ((other - new Vector2(x, z)) / Cells).LimitLength(0.9f) * Diameter / 2;
        (mate.Visible, sign.Visible) = (Mate != null, Sign != null);
        if (Mate is { } other)
            mate.Position = On(other);
        if (Sign is { } shown)
            (sign.Position, sign.Color) = (On(shown.At), shown.Color);
        look.SetShaderParameter("centre", new Vector2(x, z));
        arrow.Rotation = yaw;
    }
}
