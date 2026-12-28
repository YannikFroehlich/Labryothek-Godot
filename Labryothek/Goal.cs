using Godot;

namespace Labryothek;

/// <summary>
/// The goal: the golden book lies open above a stone pedestal, leafs through itself and lets glowing letters rise; around
/// it candles, a magic circle and a hum that can be heard from the next corridors. <see cref="Found"/> lets it burst into light.
/// </summary>
public partial class Goal : Node3D
{
    private const float PageWidth = 0.15f, PageHeight = 0.21f, BookHeight = 0.86f, Tilt = 0.85f; // towards the reader

    private static readonly StandardMaterial3D Gold = new() { AlbedoColor = new Color("c88a2a"), Metallic = 0.75f, Roughness = 0.35f };
    private static readonly StandardMaterial3D Leather = new() { AlbedoColor = new Color("7a4a12"), Metallic = 0.35f, Roughness = 0.45f };
    private static readonly StandardMaterial3D Wax = new()
    {
        AlbedoColor = new Color("d8c49a"), Roughness = 0.6f, EmissionEnabled = true, Emission = new Color("c06a20"), EmissionEnergyMultiplier = 0.25f
    };

    private readonly Node3D book = new();
    private readonly ShaderMaterial pages = Shaded("page"), sheet = Shaded("page"), circle = Shaded("rune_circle"), shaft = Shaded("shaft");
    private readonly OmniLight3D light = new() { Position = new Vector3(0, 1.45f, 0), LightColor = new Color(1, 0.7f, 0.3f), OmniRange = 4, ShadowEnabled = true };
    private readonly GpuParticles3D letters, burst;
    private readonly AudioStreamPlayer3D hum = new() { Bus = Sounds.Effects, MaxDistance = 7, UnitSize = 1.6f, VolumeDb = -6 }, chime = new() { Bus = Sounds.Effects, UnitSize = 5 };
    private float time, foundFor = -1; // seconds since it was found; -1 = not yet

    public Goal()
    {
        Pedestal();
        AddBook();

        AddChild(Glow(new PlaneMesh { Size = Vector2.One * 0.98f, Material = circle }, new Vector3(0, 0.012f, 0)));
        AddChild(Glow(new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.27f, Height = 1.2f, CapTop = false, CapBottom = false, Material = shaft }, new Vector3(0, 1.4f, 0)));
        foreach (var (x, z, height) in new[] { (-0.38f, -0.36f, 0.3f), (0.37f, -0.38f, 0.2f), (0.38f, 0.36f, 0.26f), (-0.36f, 0.38f, 0.15f), (-0.29f, -0.41f, 0.13f), (0.41f, 0.27f, 0.1f) })
            Candle(new Vector3(x, 0, z), height);

        letters = Letters(34, 4, 0.05f, 0.14f, 25);
        burst = Letters(130, 1.7f, 0.35f, 1.3f, 180);
        (burst.OneShot, burst.Explosiveness, burst.Emitting) = (true, 0.92f, false);
        foreach (var part in new Node[] { book, light, letters, burst, hum, chime })
            AddChild(part);
        hum.Stream = Sounds.Loop("goal_hum");
        hum.Autoplay = true;
    }

    /// <summary>
    /// Where to look for the book, in the coordinates of the level.
    /// </summary>
    public Vector3 Eye => Position + book.Position;

    /// <summary>
    /// The book is on its way out of the house: only the pedestal is left.
    /// </summary>
    public bool Taken
    {
        get => taken;
        set
        {
            taken = value;
            if (!value)
                (foundFor, letters.SpeedScale, book.Visible, letters.Emitting) = (-1, 1, true, true);
        }
    }

    private bool taken;

    /// <summary>
    /// The book was taken before the maze was left: nothing bursts any more.
    /// </summary>
    public void TakenBefore() => (taken, foundFor) = (true, 10);

    /// <summary>
    /// The player has it: the book rises and bursts into light.
    /// </summary>
    public void Found()
    {
        foundFor = 0;
        burst.Restart();
        letters.SpeedScale = 2.5;
        chime.Play("goal_found");
    }

    /// <param name="player">The book turns to whoever comes close.</param>
    public void Animate(float dt, Vector3 player)
    {
        time += dt;
        if (foundFor >= 0)
            foundFor += dt;
        float rise = Mathf.SmoothStep(0, 1.1f, foundFor), flare = rise * (1.6f - 0.8f * Mathf.SmoothStep(1.1f, 2.2f, foundFor));

        var way = player - Position;
        float facing = Mathf.Atan2(way.X, way.Z);
        float turn = new Vector2(way.X, way.Z).Length() < 4 ? Mathf.LerpAngle(book.Rotation.Y, facing, Math.Min(1, 3 * dt)) : book.Rotation.Y + 0.5f * dt;
        book.Position = new Vector3(0, BookHeight + 0.018f * Mathf.Sin(time * 1.6f) + 0.07f * rise, 0);
        book.Rotation = new Vector3(Tilt, turn, 0.035f * Mathf.Sin(time * 1.1f));

        float there = taken ? 1 - Mathf.SmoothStep(1.2f, 2.4f, foundFor) : 1;
        if (there <= 0)
            book.Visible = letters.Emitting = false;
        light.LightEnergy = there * (0.75f + 0.06f * Mathf.Sin(time * 7) + 0.05f * Mathf.Sin(time * 17.3f) + 1.3f * flare);
        foreach (var material in new[] { pages, sheet, circle, shaft })
            material.SetShaderParameter("power", there * (1 + 0.9f * flare));
    }

    // ---- What it is made of ----

    private static ShaderMaterial Shaded(string name) => new() { Shader = GD.Load<Shader>($"res://{name}.gdshader") };

    private static MeshInstance3D Glow(Mesh mesh, Vector3 position) =>
        new() { Mesh = mesh, Position = position, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };

    private void Pedestal()
    {
        var carpenter = new Carpenter(new Random(5));
        void Block(Material material, float half, float bottom, float top, float turn = 0, float shade = 1.1f, float bevel = 0.012f) =>
            carpenter.Box(material, new Transform3D(new Basis(Vector3.Up, turn), Vector3.Zero), new(-half, bottom, -half), new(half, top, half), 0, shade, bevel);

        Block(MazeMesh.Stone, 0.25f, 0, 0.07f);
        Block(MazeMesh.Stone, 0.2f, 0.07f, 0.13f, shade: 1.2f);
        foreach (float turn in new[] { 0, Mathf.Pi / 4 }) // two square pillars in one: eight edges
        {
            Block(MazeMesh.Stone, 0.095f, 0.13f, 0.56f, turn);
            Block(Gold, 0.103f, 0.17f, 0.19f, turn, bevel: 0.004f);
            Block(Gold, 0.103f, 0.5f, 0.52f, turn, bevel: 0.004f);
        }
        Block(MazeMesh.Stone, 0.14f, 0.55f, 0.6f, shade: 1.2f);
        Block(MazeMesh.Stone, 0.19f, 0.6f, 0.655f);
        Block(Gold, 0.194f, 0.62f, 0.632f, bevel: 0.003f);
        AddChild(new MeshInstance3D { Mesh = carpenter.Build() });
    }

    /// <summary>
    /// Lying open: x across, y out of the pages, z towards the reader.
    /// </summary>
    private void AddBook()
    {
        const float over = 0.012f, half = PageHeight / 2;
        var cover = new Carpenter(new Random(1));
        foreach (int side in new[] { -1, 1 })
        {
            cover.Box(Leather, Transform3D.Identity, new(Math.Min(0, side * (PageWidth + over)), -0.01f, -half - over), new(Math.Max(0, side * (PageWidth + over)), 0, half + over), 0, 1, 0.003f);
            foreach (int end in new[] { -1, 1 }) // golden corners
            {
                float x = side * (PageWidth + over), z = end * (half + over);
                cover.Box(Gold, Transform3D.Identity, new(Math.Min(x + side * 0.002f, x - side * 0.03f), -0.012f, Math.Min(z + end * 0.002f, z - end * 0.03f)),
                          new(Math.Max(x + side * 0.002f, x - side * 0.03f), 0.002f, Math.Max(z + end * 0.002f, z - end * 0.03f)), 0, 1, 0.002f);
            }
        }
        cover.Box(Gold, Transform3D.Identity, new(-0.012f, -0.016f, -half - over), new(0.012f, -0.004f, half + over), 0, 1, 0.003f);

        sheet.SetShaderParameter("turning", true);
        sheet.SetShaderParameter("width", PageWidth);
        book.AddChild(Glow(cover.Build(), Vector3.Zero));
        book.AddChild(Glow(PageBlock(-1), Vector3.Zero));
        book.AddChild(Glow(PageBlock(1), Vector3.Zero));
        for (int i = 0; i < 3; i++)
        {
            var leaf = Glow(Sheet(), Vector3.Zero);
            leaf.SetInstanceShaderParameter("phase", i * 0.29f);
            book.AddChild(leaf);
        }
        book.Scale = Vector3.One * 1.3f;
    }

    private const int Steps = 12;

    /// <summary>
    /// How high the open pages stand at u = 0 (spine) to 1 (edge).
    /// </summary>
    private static float Curve(float u) => 0.012f + 0.024f * Mathf.Sin(Mathf.Pi * Mathf.Pow(u, 0.6f));

    private ArrayMesh PageBlock(int side)
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        const float half = PageHeight / 2;
        for (int i = 0; i < Steps; i++)
        {
            float u0 = i / (float)Steps, u1 = (i + 1) / (float)Steps;
            Vector3 a = new(side * PageWidth * u0, Curve(u0), 0), b = new(side * PageWidth * u1, Curve(u1), 0);
            var near = new Vector3(0, 0, half);
            var up = new Vector3(-(b.Y - a.Y) * side, Math.Abs(b.X - a.X), 0).Normalized();
            Quad(tool, up, (a - near, u0, 0), (b - near, u1, 0), (b + near, u1, 1), (a + near, u0, 1));
            // The cut edges at the top and bottom: in the margin, so without writing
            foreach (int end in new[] { -1, 1 })
                Quad(tool, new Vector3(0, 0, end), (a + near * end, u0, 0), (b + near * end, u1, 0), (new Vector3(b.X, 0, half * end), u1, 0), (new Vector3(a.X, 0, half * end), u0, 0));
        }
        float x = side * PageWidth, y = Curve(1);
        Quad(tool, new Vector3(side, 0, 0), (new(x, y, -half), 1, 0), (new(x, y, half), 1, 0), (new(x, 0, half), 1, 0), (new(x, 0, -half), 1, 0));
        tool.SetMaterial(pages);
        return tool.Commit();
    }

    /// <summary>
    /// A single page; the shader turns it over.
    /// </summary>
    private ArrayMesh Sheet()
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        const float half = PageHeight / 2 - 0.002f;
        for (int i = 0; i < Steps; i++)
        {
            float u0 = i / (float)Steps, u1 = (i + 1) / (float)Steps;
            Vector3 a = new(PageWidth * u0, Curve(u0) + 0.002f, half), b = new(PageWidth * u1, Curve(u1) + 0.002f, half), far = new(0, 0, 2 * half);
            Quad(tool, Vector3.Up, (a - far, u0, 0), (b - far, u1, 0), (b, u1, 1), (a, u0, 1));
        }
        tool.SetMaterial(sheet);
        return tool.Commit();
    }

    private static void Quad(SurfaceTool tool, Vector3 normal, params (Vector3 at, float u, float v)[] corners)
    {
        foreach (int i in new[] { 0, 1, 2, 0, 2, 3 }) // seen from both sides, so the order does not matter
        {
            tool.SetNormal(normal);
            tool.SetUV(new Vector2(corners[i].u, corners[i].v));
            tool.AddVertex(corners[i].at);
        }
    }

    private void Candle(Vector3 place, float height)
    {
        AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.021f, BottomRadius = 0.025f, Height = height, RadialSegments = 14, Material = Wax }, Position = place + Vector3.Up * height / 2 });
        AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.035f, Height = 0.014f, RadialSegments = 18, Material = Gold }, Position = place + Vector3.Up * 0.007f });
        AddChild(Glow(new QuadMesh { Size = new Vector2(0.05f, 0.1f), Material = Shaded("flame") }, place + Vector3.Up * (height + 0.045f)));
    }

    private static GpuParticles3D Letters(int amount, float seconds, float slowest, float fastest, float spread)
    {
        var fade = new Gradient { Offsets = new[] { 0, 0.15f, 0.6f, 1 }, Colors = new[] { Colors.Transparent, Colors.White, Colors.White, Colors.Transparent } };
        return new GpuParticles3D
        {
            Amount = amount, Lifetime = seconds, Position = new Vector3(0, BookHeight + 0.04f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(0.13f, 0.02f, 0.1f),
                Direction = Vector3.Up, Spread = spread, InitialVelocityMin = slowest, InitialVelocityMax = fastest, Gravity = new Vector3(0, 0.03f, 0),
                DampingMin = slowest * 0.2f, DampingMax = slowest, ScaleMin = 0.5f, ScaleMax = 1.2f, ColorRamp = new GradientTexture1D { Gradient = fade }
            },
            DrawPass1 = new QuadMesh { Size = Vector2.One * 0.045f, Material = Shaded("rune_mote") }
        };
    }
}
