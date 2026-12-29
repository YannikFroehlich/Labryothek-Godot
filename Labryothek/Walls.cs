using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The walls that are no bookcases: windows the moon shines through, old masonry, panelling with pictures and tapestries, shelves with maps and
/// scrolls, and broken ones. All are in the local space of a wall: x from left to right, y up, z out of the wall.
/// </summary>
public partial class MazeMesh
{
    private const int StonePercent = 15, ClothPercent = 9, WindowPercent = 45, ChartPercent = 6, BrokenPercent = 6;

    /// <summary>
    /// One wall of each kind, for the check.
    /// </summary>
    public Dictionary<string, Transform3D> Sights { get; } = new();

    /// <summary>
    /// Another wall instead of a bookcase, now and then. Whole stretches are of stone or panelled: what they are depends on where they are.
    /// </summary>
    /// <returns>False if a bookcase belongs here.</returns>
    private bool Special(Cell cell, (int x, int y) wall, Transform3D at, float left, float end, float shade, int level)
    {
        bool low = level == cell.Level;
        var middle = at * new Vector3(0.5f, 1, 0);
        // Only the outermost walls have the night behind them
        if ((wall.x == 0 || wall.y == 0 || wall.x == farthest || wall.y == farthest) && Decor.RoomForMoon(middle) && random.Next(100) < WindowPercent)
        {
            return Shown(Window(at, left, end, (level - cell.Level) * Height));
        }

        var outwards = at.Basis.Z;
        int stretch = new Random(unchecked(wall.x / 3 * 73856093 ^ wall.y / 3 * 19349663 ^ level * 83492791 ^ (int)(outwards.X * 5 + outwards.Z * 11) * 2971)).Next(100);
        if (stretch < StonePercent)
        {
            Masonry(at, left, end);
            int with = random.Next(100);
            if (with < 35 && low)
                return Shown(TorchHolder(at) ? "torch" : "holder");
            if (with < 85)
                Quad(at, new Vector2(end - left, Height), new Vector3((left + end) / 2, Height / 2, 0.012f), "crack");
            if (with is >= 45 and < 80)
            {
                Ivy(at, left, end);
                return Shown("ivy");
            }
            if (with >= 85)
                Painting(at, left, end, !low);
            return Shown(with < 85 ? "crack" : "stone");
        }

        if (stretch is >= 88 and < 94)
        {
            Timber(at, left, end, shade);
            return Shown("timber");
        }
        if (stretch >= 94)
        {
            Paper(at, left, end, shade, wall.x % 3);
            if (random.Next(100) < 50)
                Painting(at, left, end, !low);
            return Shown("paper");
        }

        void Mouldings()
        {
            carpenter.Box(Wood, at, new(left, 0, -0.06f), new(end, Plinth, 0.015f), 0, shade * 0.9f);
            carpenter.Box(Wood, at, new(left, Top, -0.06f), new(end, Top + 0.06f, 0.02f), 0, shade, 0.008f);
            carpenter.Box(Wood, at, new(left, Top + 0.05f, -0.06f), new(end, Height, 0.045f), 0, shade, 0.012f);
        }
        if (stretch < StonePercent + ClothPercent)
        {
            Mouldings();
            Panelling(at, left, end, shade);
            bool cloth = random.Next(100) < 55;
            if (cloth)
                Tapestry(at, (left + end) / 2);
            else if (random.Next(100) < 70)
                Painting(at, left, end, !low);
            return Shown(cloth ? "tapestry" : "panels");
        }

        int kind = random.Next(100);
        if (kind >= ChartPercent + BrokenPercent)
            return false;
        Mouldings();
        if (kind < ChartPercent)
            Charts(at, left, end, shade);
        else
            Broken(at, left, end, shade);
        return Shown(kind < ChartPercent ? "charts" : "broken");

        bool Shown(string name)
        {
            if (low)
                if (!Sights.TryGetValue(name, out var other) || at.Origin.Y > other.Origin.Y + 0.1f) // the highest one
                    Sights[name] = at;
            return true;
        }
    }

    private readonly int farthest; // the last row and column of the map

    /// <summary>
    /// Something flat with a shader of its own, facing out of the wall.
    /// </summary>
    private MeshInstance3D Quad(Transform3D at, Vector2 size, Vector3 middle, string shader, int parts = 0)
    {
        if (!looks.TryGetValue(shader, out var look))
        {
            looks[shader] = look = new ShaderMaterial { Shader = GD.Load<Shader>($"res://{shader}.gdshader") };
            if (shader is "plaster" or "wallpaper")
                foreach (var (name, texture) in new[] { ("photo", Stone.AlbedoTexture), ("relief", Stone.NormalTexture) })
                    look.SetShaderParameter(name, texture);
        }
        var quad = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = size, Orientation = PlaneMesh.OrientationEnum.Z, SubdivideWidth = parts, SubdivideDepth = parts, Material = look },
            Transform = at.TranslatedLocal(middle), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        quad.SetInstanceShaderParameter("own", random.NextSingle());
        level.AddChild(quad);
        return quad;
    }

    private readonly Dictionary<string, ShaderMaterial> looks = new();

    /// <summary>
    /// A tall window in a wall of stone, and the moon behind it: with leaded panes, or only with iron bars.
    /// </summary>
    /// <param name="above">How far the floor of this wall lies above the one below it.</param>
    /// <returns>"window" or "bars".</returns>
    private string Window(Transform3D at, float left, float right, float above)
    {
        const float from = 0.31f, to = 0.69f, row = Height / 6, bottom = 2 * row, top = 5 * row, deep = -0.25f;
        Masonry(at, left, right, (from, to, 2, 5));
        carpenter.Box(Stone, at, new(from - 0.04f, bottom - 0.05f, deep), new(to + 0.04f, bottom + 0.015f, 0.045f), 0, 1, 0.012f); // the sill
        carpenter.Box(Stone, at, new(from - 0.02f, top - 0.01f, deep), new(to + 0.02f, top + 0.06f, 0.025f), 0, 0.9f, 0.012f);
        foreach (float x in new[] { from - 0.03f, to - 0.012f })
            carpenter.Box(Stone, at, new(x, bottom, deep), new(x + 0.042f, top, 0.02f), 1, 0.85f, 0.01f);
        bool bars = random.Next(100) < BarsPercent;
        if (bars)
            Bars(at, from, to, bottom, top, deep);
        else
            Glass(at, from, to, bottom, top, deep);
        Decor.Moon(at.TranslatedLocal(new Vector3(0.5f, (bottom + top) / 2, 0)), (bottom + top) / 2 + above, bars);
        return bars ? "bars" : "window";
    }

    private const int BarsPercent = 45;

    /// <summary>
    /// Nothing but thick iron between the maze and the night. One of the bars may have been bent aside.
    /// </summary>
    private void Bars(Transform3D at, float from, float to, float bottom, float top, float deep)
    {
        const int count = 5;
        const float z = -0.1f, thick = 0.011f;
        int bent = random.Next(3) == 0 ? random.Next(1, count - 1) : -1;
        for (int i = 0; i < count; i++)
        {
            float x = from + (to - from) * (i + 0.5f) / count, aside = i == bent ? (random.Next(2) * 2 - 1) * 0.032f : 0;
            const int pieces = 6;
            for (int k = 0; k < (aside == 0 ? 1 : pieces); k++)
            {
                float Bow(int step) => aside * Mathf.Sin(Mathf.Pi * step / pieces);
                float y0 = aside == 0 ? bottom : bottom + (top - bottom) * k / pieces, y1 = aside == 0 ? top : bottom + (top - bottom) * (k + 1) / pieces;
                Vector3 low = new(x + Bow(k), y0, z), way = new Vector3(x + (aside == 0 ? 0 : Bow(k + 1)), y1, z) - low;
                var bar = at * new Transform3D(new Basis(Vector3.Back, -Mathf.Atan2(way.X, way.Y)) * new Basis(Vector3.Up, Mathf.Pi / 4), low);
                carpenter.Box(Iron, bar, new(-thick, 0, -thick), new(thick, way.Length() + 0.003f, thick), 1, 1, 0.004f);
            }
        }
        foreach (float y in new[] { bottom + (top - bottom) * 0.22f, bottom + (top - bottom) * 0.78f })
        {
            carpenter.Box(Iron, at, new(from - 0.02f, y - 0.016f, z + thick), new(to + 0.02f, y + 0.016f, z + thick + 0.012f), 0, 0.9f, 0.003f);
            for (int i = 0; i < count; i++)
                carpenter.Box(Iron, at, new(from + (to - from) * (i + 0.5f) / count - 0.008f, y - 0.008f, z + thick + 0.008f), new(from + (to - from) * (i + 0.5f) / count + 0.008f, y + 0.008f, z + thick + 0.02f), 0, 1, 0.004f); // rivets
        }
        Quad(at, new Vector2(to - from, top - bottom), new Vector3((from + to) / 2, (bottom + top) / 2, deep + 0.01f), "night");
    }

    private void Glass(Transform3D at, float from, float to, float bottom, float top, float deep)
    {
        Quad(at, new Vector2(to - from, top - bottom), new Vector3((from + to) / 2, (bottom + top) / 2, deep + 0.01f), "window");
        carpenter.Box(Iron, at, new(0.493f, bottom, deep + 0.012f), new(0.507f, top - 0.1f, deep + 0.03f), 1);
        for (int i = 1; i < 4; i++)
            carpenter.Box(Iron, at, new(from, bottom + (top - bottom) * i / 4 - 0.006f, deep + 0.012f), new(to, bottom + (top - bottom) * i / 4 + 0.006f, deep + 0.026f), 0);
    }

    /// <summary>
    /// An iron holder with a torch; it burns if there is no other light close by.
    /// </summary>
    /// <returns>True if it burns.</returns>
    private bool TorchHolder(Transform3D at)
    {
        const float x = 0.5f, y = 0.86f;
        carpenter.Box(Iron, at, new(x - 0.035f, y - 0.13f, 0), new(x + 0.035f, y + 0.1f, 0.022f), 1, 1, 0.006f);
        carpenter.Box(Iron, at, new(x - 0.01f, y - 0.09f, 0.01f), new(x + 0.01f, y - 0.07f, 0.09f), 2);
        carpenter.Box(Iron, at, new(x - 0.01f, y + 0.03f, 0.01f), new(x + 0.01f, y + 0.05f, 0.1f), 2);
        var stick = at * new Transform3D(new Basis(Vector3.Right, 0.22f), new Vector3(x, y - 0.12f, 0.075f)); // leans away from the wall
        carpenter.Box(Wood, stick, new(-0.017f, -0.05f, -0.017f), new(0.017f, 0.3f, 0.017f), 1, 0.8f, 0.006f);
        foreach (float ring in new[] { 0.03f, 0.17f })
            carpenter.Box(Iron, stick, new(-0.026f, ring, -0.026f), new(0.026f, ring + 0.018f, 0.026f), 0, 1, 0.007f);
        carpenter.Box(Iron, stick, new(-0.034f, 0.27f, -0.034f), new(0.034f, 0.36f, 0.034f), 1, 0.7f, 0.014f);
        var light = at * new Vector3(x, y + 0.4f, 0.3f);
        if (!Decor.RoomForCandles(light))
            return false;
        Decor.Fire(stick * new Vector3(0, 0.33f, 0), light, 2.2f);
        return true;
    }

    /// <summary>
    /// Ivy that climbs up from the floor, in a few shoots that wander about.
    /// </summary>
    private void Ivy(Transform3D at, float left, float right)
    {
        for (int shoot = random.Next(3, 6); shoot > 0; shoot--)
        {
            float x = Between(left + 0.06f, right - 0.06f), y = 0, way = 0, tall = Between(0.7f, 1.9f);
            while (y < tall)
            {
                way = Mathf.Clamp(way + Between(-0.5f, 0.5f), -0.9f, 0.9f);
                const float piece = 0.05f;
                var stem = at * new Transform3D(new Basis(Vector3.Back, -way), new Vector3(x, y, 0.013f));
                carpenter.Box(Wood, stem, new(-0.004f, -0.004f, -0.003f), new(0.004f, piece + 0.004f, 0.005f), 1, 0.45f, 0.002f);
                (x, y) = (Mathf.Clamp(x + Mathf.Sin(way) * piece, left + 0.03f, right - 0.03f), y + Mathf.Cos(way) * piece);
                for (int leaf = random.Next(1, 4); leaf > 0; leaf--)
                {
                    float size = Between(0.05f, 0.1f) * (1.15f - 0.5f * y / tall);
                    var turn = new Basis(Vector3.Back, way * -0.5f + Between(-1.9f, 1.9f)) * new Basis(Vector3.Right, Between(0.1f, 0.6f)) * new Basis(Vector3.Up, Between(-0.4f, 0.4f));
                    Decor.Leaf(at * new Transform3D(turn.Scaled(Vector3.One * size), new Vector3(x, y, 0.018f)), random.NextSingle());
                }
            }
        }
    }

    /// <summary>
    /// A woven picture on a brass rod.
    /// </summary>
    private void Tapestry(Transform3D at, float x)
    {
        const float wide = 0.6f, top = 1.76f, tall = 1.25f;
        carpenter.Box(Brass, at, new(x - wide / 2 - 0.05f, top - 0.008f, 0.03f), new(x + wide / 2 + 0.05f, top + 0.008f, 0.046f), 0, 0.8f, 0.005f);
        foreach (int side in new[] { -1, 1 })
        {
            float end = x + side * (wide / 2 + 0.05f);
            carpenter.Box(Brass, at, new(end - 0.014f, top - 0.014f, 0.024f), new(end + 0.014f, top + 0.014f, 0.052f), 0, 0.8f, 0.009f);
            carpenter.Box(Brass, at, new(end - side * 0.03f - 0.006f, top - 0.01f, -0.01f), new(end - side * 0.03f + 0.006f, top + 0.01f, 0.036f), 2, 0.6f);
        }
        Quad(at, new Vector2(wide, tall), new Vector3(x, top - tall / 2, 0.036f), "tapestry", 14);
    }

    /// <summary>
    /// Beams with old plaster between them.
    /// </summary>
    private void Timber(Transform3D at, float left, float right, float shade)
    {
        float wide = right - left;
        const float rail = 0.98f, thick = 0.045f;
        carpenter.Box(Stone, at, new(left, 0, -0.1f), new(right, Height, -0.03f), 0, 0.3f, 0);
        Quad(at, new Vector2(wide, Height), new Vector3((left + right) / 2, Height / 2, -0.012f), "plaster");
        void Beam(Vector2 from, Vector2 to, float half, float front)
        {
            var way = to - from;
            var beam = at * new Transform3D(new Basis(Vector3.Back, Mathf.Atan2(way.Y, way.X)), new Vector3(from.X, from.Y, 0));
            carpenter.Box(Timbers, beam, new(0, -half, -0.05f), new(way.Length(), half, front), 0, shade * Between(0.6f, 0.8f), 0.01f);
        }
        if (wide > 0.55f) // struts, set in between the others
        {
            float a = left + thick, b = right - thick;
            switch (random.Next(4))
            {
                case 0:
                    Beam(new(a, 0.12f), new(b, rail), 0.035f, 0.014f);
                    break;
                case 1:
                    Beam(new(b, 0.12f), new(a, rail), 0.035f, 0.014f);
                    break;
                case 2: // a cross below
                    Beam(new(a, 0.12f), new(b, rail), 0.032f, 0.012f);
                    Beam(new(b, 0.12f), new(a, rail), 0.032f, 0.016f);
                    break;
                default: // knees under the upper beam
                    Beam(new(a, 1.5f), new(a + 0.34f, 1.9f), 0.032f, 0.014f);
                    Beam(new(b, 1.5f), new(b - 0.34f, 1.9f), 0.032f, 0.014f);
                    break;
            }
        }
        Beam(new(left, 0.06f), new(right, 0.06f), 0.06f, 0.03f);
        Beam(new(left, rail), new(right, rail), 0.042f, 0.022f);
        Beam(new(left, Height - 0.065f), new(right, Height - 0.065f), 0.065f, 0.034f);
        foreach (float x in new[] { left + thick / 2, right - thick / 2 })
            Beam(new(x, 0.1f), new(x, Height - 0.1f), thick / 2, 0.026f);
    }

    /// <summary>
    /// Faded wallpaper above panels. The colour belongs to the room.
    /// </summary>
    private void Paper(Transform3D at, float left, float right, float shade, int color)
    {
        const float high = 0.62f;
        float wide = right - left;
        carpenter.Box(Panel, at, new(left, 0, -0.08f), new(right, Height, -0.03f), 0, shade * 0.4f, 0);
        Quad(at, new Vector2(wide, Height - high), new Vector3((left + right) / 2, (Height + high) / 2, -0.004f), "wallpaper").SetInstanceShaderParameter("shade", (float)color);
        carpenter.Box(Panel, at, new(left, 0, -0.06f), new(right, high, -0.018f), 1, shade * 0.6f, 0.001f);
        carpenter.Box(Panel, at, new(left, 0, -0.06f), new(right, Plinth, 0.018f), 0, shade * 0.75f, 0.01f);
        int parts = Math.Max(1, Mathf.RoundToInt(wide / 0.34f));
        for (int i = 0; i < parts; i++)
        {
            float a = left + wide * i / parts, b = left + wide * (i + 1) / parts;
            carpenter.Box(Panel, at, new(a, Plinth, -0.05f), new(a + 0.035f, high, 0.002f), 1, shade * 0.8f, 0.005f);
            carpenter.Box(Panel, at, new(b - 0.035f, Plinth, -0.05f), new(b, high, 0.002f), 1, shade * 0.8f, 0.005f);
            carpenter.Box(Panel, at, new(a + 0.06f, Plinth + 0.06f, -0.05f), new(b - 0.06f, high - 0.075f, -0.004f), 1, shade * 0.85f, 0.012f);
        }
        carpenter.Box(Panel, at, new(left, high - 0.045f, -0.05f), new(right, high, 0.014f), 0, shade * 0.85f, 0.006f);
        carpenter.Box(Panel, at, new(left, high - 0.008f, -0.05f), new(right, high + 0.02f, 0.03f), 0, shade * 0.9f, 0.009f);
        carpenter.Box(Panel, at, new(left, Top - 0.02f, -0.05f), new(right, Top + 0.03f, 0.018f), 0, shade * 0.8f, 0.01f);
        carpenter.Box(Panel, at, new(left, Top + 0.02f, -0.05f), new(right, Height, 0.045f), 0, shade * 0.85f, 0.014f);
    }

    private static readonly string[] Finds = { "skull", "jar", "hourglass", "ammonite", "crystal", "jar", "skull" };

    /// <summary>
    /// A cabinet behind glass, with what somebody collected.
    /// </summary>
    private void Curios(Transform3D at, float left, float right, float shade)
    {
        const float foot = 0.6f, door = 0.028f;
        Case(at, left, right, shade);
        float from = left + Side, to = right - Side, middle = (left + right) / 2;
        carpenter.Box(Wood, at, new(from, 0, -Depth), new(to, foot, -0.03f), 1, shade * 0.7f, 0.001f);
        foreach (var (a, b) in new[] { (from, middle - 0.003f), (middle + 0.003f, to) }) // two doors below
        {
            carpenter.Box(Wood, at, new(a, Plinth, -0.04f), new(b, foot - 0.02f, -0.012f), 1, shade * 0.95f, 0.006f);
            carpenter.Box(Wood, at, new(a + 0.05f, Plinth + 0.05f, -0.04f), new(b - 0.05f, foot - 0.07f, -0.002f), 1, shade * 1.1f, 0.012f);
            float knob = a == from ? b - 0.022f : a + 0.022f;
            carpenter.Box(Brass, at, new(knob - 0.007f, 0.36f, -0.02f), new(knob + 0.007f, 0.374f, 0.006f), 0, 0.8f, 0.006f);
        }
        carpenter.Box(Wood, at, new(from, foot - 0.02f, -Depth), new(to, foot + 0.012f, 0.012f), 0, shade, 0.007f);
        var boards = new[] { foot + 0.012f, 1.04f, 1.42f };
        int find = random.Next(Finds.Length);
        foreach (float y in boards)
        {
            if (y > foot + 0.1f)
                carpenter.Box(Wood, at, new(from, y - 0.014f, -Depth), new(to, y, -0.04f), 0, shade * 0.9f, 0.003f);
            int many = Math.Max(2, Mathf.RoundToInt((to - from) / 0.2f));
            for (int i = 0; i < many; i++)
            {
                if (random.Next(7) == 0)
                    continue;
                var thing = Model(Finds[find++ % Finds.Length]);
                thing.Transform = at * new Transform3D(new Basis(Vector3.Up, Between(-0.5f, 0.5f)).Scaled(Vector3.One * Between(1.25f, 1.6f)), new Vector3(from + (to - from) * (i + 0.5f) / many + Between(-0.02f, 0.02f), y + 0.002f, -0.145f + Between(-0.02f, 0.02f)));
                (thing.CastShadow, thing.VisibilityRangeEnd) = (GeometryInstance3D.ShadowCastingSetting.Off, 9);
                level.AddChild(thing);
            }
        }
        // The doors of glass
        foreach (var (a, b) in new[] { (from, middle - 0.002f), (middle + 0.002f, to) })
        {
            foreach (float x in new[] { a, b - door })
                carpenter.Box(Wood, at, new(x, foot + 0.012f, -0.026f), new(x + door, Top - 0.004f, -0.004f), 1, shade, 0.004f);
            foreach (float y in new[] { foot + 0.012f, 1.235f, Top - 0.004f - door })
                carpenter.Box(Wood, at, new(a + door, y, -0.026f), new(b - door, y + (y > 1.2f && y < 1.3f ? 0.012f : door), -0.005f), 0, shade, 0.004f);
            float knob = a == from ? b - 0.014f : a + 0.014f;
            carpenter.Box(Brass, at, new(knob - 0.006f, 1.15f, -0.01f), new(knob + 0.006f, 1.162f, 0.01f), 0, 0.8f, 0.005f);
        }
        level.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(to - from, Top - foot), Material = Pane }, Transform = at.TranslatedLocal(new Vector3(middle, (Top + foot) / 2, -0.016f)), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 12
        });
    }

    /// <summary>
    /// The slab of a grave in a niche. Somebody still brings candles.
    /// </summary>
    private void Grave(Transform3D at, float left, float right)
    {
        const float half = 0.31f, deep = 0.2f, top = 5 * Height / 6;
        Masonry(at, left, right, (0.5f - half, 0.5f + half, 0, 5));
        carpenter.Box(Stone, at, new(0.5f - half - 0.02f, 0, -deep - 0.05f), new(0.5f + half + 0.02f, top + 0.02f, -deep), 1, 0.35f, 0.002f);
        foreach (int side in new[] { -1, 1 })
            for (int i = 0; i < 5; i++)
                carpenter.Box(Stone, at, new(0.5f + side * half - 0.03f, i * top / 5 + 0.003f, -deep), new(0.5f + side * half + 0.03f, (i + 1) * top / 5 - 0.003f, Between(0.004f, 0.016f)), 1, Between(0.65f, 0.9f), 0.012f);
        carpenter.Box(Stone, at, new(0.5f - half - 0.05f, top - 0.03f, -deep), new(0.5f + half + 0.05f, top + 0.05f, 0.03f), 0, 0.9f, 0.014f);
        var slab = Model("graveslab");
        slab.Transform = at.TranslatedLocal(new Vector3(0.5f, 0, -deep));
        slab.VisibilityRangeEnd = ThingsSeen;
        level.AddChild(slab);
        var light = at * new Vector3(0.5f, 0.4f, 0.2f);
        if (random.Next(100) < 55 && Decor.RoomForCandles(light))
            Decor.Candles(new[] { (0.27f, 0.07f), (0.32f, 0.13f), (0.7f, 0.1f), (0.76f, 0.05f), (0.655f, 0.04f) }.Select(c => (at * new Vector3(c.Item1, 0, -0.04f + Between(-0.02f, 0.02f)), c.Item2)).ToList(), light, 1.6f);
    }

    /// <summary>
    /// The case of a shelf without its boards.
    /// </summary>
    private void Case(Transform3D at, float left, float right, float shade)
    {
        carpenter.Box(Wood, at, new(left, 0, -Depth - 0.02f), new(right, Top, -Depth), 1, shade * 0.55f, 0.001f);
        carpenter.Box(Wood, at, new(left, 0, -Depth), new(left + Side, Top, 0), 1, shade);
        carpenter.Box(Wood, at, new(right - Side, 0, -Depth), new(right, Top, 0), 1, shade);
    }

    /// <summary>
    /// Pigeonholes full of scrolls, and a map pinned up above them.
    /// </summary>
    private void Charts(Transform3D at, float left, float right, float shade)
    {
        Case(at, left, right, shade);
        const float holes = 0.88f, board = 0.018f;
        float from = left + Side, to = right - Side;
        const int rows = 4;
        int many = Mathf.RoundToInt((to - from) / 0.19f);
        for (int row = 0; row <= rows; row++)
            carpenter.Box(Wood, at, new(from, Plinth + row * (holes - Plinth) / rows - board, -Depth), new(to, Plinth + row * (holes - Plinth) / rows, -0.008f), 0, shade * Between(0.9f, 1.1f));
        for (int i = 1; i < many; i++)
            carpenter.Box(Wood, at, new(from + (to - from) * i / many - board / 2, Plinth, -Depth), new(from + (to - from) * i / many + board / 2, holes - board, -0.012f), 1, shade * Between(0.85f, 1));
        void Scroll(float x, float y, float z, float thick, float length, Basis turn) =>
            Decor.Scroll(at * new Transform3D(turn * Basis.FromScale(new Vector3(thick, length, thick)), new Vector3(x, y + thick / 2, z)), random.NextSingle());
        for (int row = 0; row < rows; row++)
            for (int i = 0; i < many; i++)
            {
                float x = from + (to - from) * i / many + board, wide = (to - from) / many - 1.5f * board, y = Plinth + row * (holes - Plinth) / rows;
                for (int layer = 0; layer < 3; layer++) // like logs
                    for (int n = 0; n < 3 - layer; n++)
                        if (random.Next(100) < 78 - 18 * layer)
                        {
                            float thick = wide / 3 * Between(0.8f, 0.98f), length = Between(0.17f, 0.23f);
                            Scroll(x + wide * (n + 0.5f + layer * 0.5f) / 3, y + layer * wide / 3 * 0.86f, -0.03f - length / 2 + Between(-0.02f, 0.035f), thick, length, new Basis(Vector3.Right, Mathf.Pi / 2 + Between(-0.03f, 0.03f)));
                        }
            }
        // On top some that are being read, and the map
        for (int i = 0; i < 3; i++)
            Scroll(Between(from + 0.2f, to - 0.2f), holes, -0.05f - i * 0.055f, Between(0.03f, 0.045f), Between(0.26f, 0.36f), new Basis(Vector3.Up, Between(-0.15f, 0.15f)) * new Basis(Vector3.Back, Mathf.Pi / 2));
        Quad(at, new Vector2(to - from - 0.08f, 0.66f), new Vector3((from + to) / 2, 1.42f, -Depth + 0.012f), Realm == Realm.Observatory ? "starchart" : "chart");
        foreach (float x in new[] { from + 0.06f, to - 0.06f })
            foreach (float y in new[] { 1.11f, 1.73f })
                carpenter.Box(Brass, at, new(x - 0.008f, y - 0.008f, -Depth), new(x + 0.008f, y + 0.008f, -Depth + 0.022f), 0, 0.8f, 0.005f);
    }

    /// <summary>
    /// A shelf that gave way: broken boards, a heap of books at the bottom, cobwebs everywhere.
    /// </summary>
    private void Broken(Transform3D at, float left, float right, float shade)
    {
        shade *= 0.8f;
        Case(at, left, right, shade);
        float from = left + Side, to = right - Side;
        const float high = (Top - Plinth) / Shelves;
        carpenter.Box(Wood, at, new(from, Plinth - Board, -Depth), new(to, Plinth, -0.008f), 0, shade);
        carpenter.Box(Wood, at, new(from, Top - Board, -Depth), new(to, Top, -0.008f), 0, shade);
        for (int i = 1; i < Shelves; i++)
        {
            float y = Plinth + i * high;
            switch ((i + random.Next(2)) % 3)
            {
                case 0: // whole, with the few that are left
                    carpenter.Box(Wood, at, new(from, y - Board, -Depth), new(to, y, -0.008f), 0, shade);
                    FillShelf(at, from, from + (to - from) * Between(0.25f, 0.5f), y);
                    break;
                case 1: // one end came down
                {
                    bool atLeft = random.Next(2) == 0;
                    float slope = Between(0.3f, 0.42f) * (atLeft ? 1 : -1);
                    var board = at * new Transform3D(new Basis(Vector3.Back, slope), new Vector3(atLeft ? to : from, y, 0));
                    float length = (to - from) * 0.98f;
                    carpenter.Box(Wood, board, new(atLeft ? -length : 0, -Board, -Depth + 0.01f), new(atLeft ? 0 : length, 0, -0.01f), 0, shade * 0.9f);
                    break;
                }
                default: // broken in two
                    foreach (int side in new[] { -1, 1 })
                    {
                        var board = at * new Transform3D(new Basis(Vector3.Back, side * Between(0.25f, 0.6f)), new Vector3(side < 0 ? from : to, y, 0));
                        float length = (to - from) * Between(0.38f, 0.5f);
                        carpenter.Box(Wood, board, new(side < 0 ? 0 : -length, -Board, -Depth + 0.01f), new(side < 0 ? length : 0, 0, -0.01f), 0, shade * 0.9f);
                    }
                    break;
            }
            foreach (int side in new[] { -1, 1 })
                if (random.Next(100) < 75)
                {
                    float size = Between(0.2f, 0.42f);
                    Decor.Web(at * new Vector3(side < 0 ? from : to, y + high - Board, Between(-0.12f, -0.004f)), at.Basis * new Vector3(-side * size, 0, 0), Vector3.Down * size * Between(0.7f, 1.1f), at.Basis * new Vector3(0, 0, -0.05f), random.NextSingle());
                }
        }
        for (int i = 0; i < 16; i++) // where they fell, some out into the corridor
            Lying(at * new Vector3(Between(from + 0.16f, to - 0.16f), Plinth + i * 0.011f, Between(-0.15f, -0.09f)), Mathf.Atan2(at.Basis.X.Z, at.Basis.X.X) + Between(-0.5f, 0.5f), new Vector3(Between(0.025f, 0.045f), Between(0.2f, 0.27f), Between(0.13f, 0.17f)), 0.35f);
        for (int i = random.Next(1, 4); i > 0; i--)
            Lying(at * new Vector3(Between(from, to), 0.002f, Between(0.08f, 0.16f)), Between(0, Mathf.Tau));
    }

    /// <summary>
    /// Along the wall of the stairs, parallel to the steps.
    /// </summary>
    private void Handrail(Cell cell, Transform3D at)
    {
        const float over = 0.5f, off = 0.03f;
        Vector3 On(float x)
        {
            var place = at * new Vector3(x, 0, 0.01f);
            return new Vector3(x, (float)cell.FloorAt(place.X, place.Z) - Base(cell) + over, off);
        }
        Vector3 from = On(0), to = On(1);
        if (Mathf.IsEqualApprox(from.Y, to.Y)) // the wall at the end of the stairs
            return;
        float slope = Mathf.Atan2(to.Y - from.Y, 1), length = from.DistanceTo(to);
        var rail = at * new Transform3D(new Basis(Vector3.Back, slope), from);
        carpenter.Box(Polished, rail, new(-0.006f, -0.018f, -0.016f), new(length + 0.006f, 0.018f, 0.02f), 0, 1.15f, 0.011f);
        foreach (float x in new[] { 0.2f, 0.8f })
            carpenter.Box(Brass, rail, new(length * x - 0.012f, -0.03f, -0.035f), new(length * x + 0.012f, -0.01f, 0.012f), 0, 0.7f, 0.004f);
    }
}
