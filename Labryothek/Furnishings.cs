using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The furniture and plants of the rooms. They come from Figures/einrichtung.glb, built by Sculpting/furniture.py, those of the observatory from
/// Figures/sternwarte.glb and Sculpting/stargazer.py; their surfaces are the
/// ones of the walls, so wood is the same wood everywhere.
/// </summary>
public partial class MazeMesh
{
    private const float ThingsSeen = 20;

    private static StandardMaterial3D Plain(string color, float roughness, float metallic = 0) =>
        new() { AlbedoColor = new Color(color), Roughness = roughness, Metallic = metallic, VertexColorUseAsAlbedo = true };

    // Made when they are needed: the surfaces of the walls are not there yet when this class is set up
    private static Dictionary<string, Material> Surfaces() => new()
    {
        ["wood"] = Wood, ["stone"] = Stone, ["cloth"] = Velvet, ["wine"] = Photographed("velour_velvet", new Color("8a1c26"), 3), ["brass"] = Plain("b08a3c", 0.35f, 0.9f), ["iron"] = Plain("242323", 0.6f, 0.7f),
        ["leather"] = Photographed("leather_red_03", Colors.White, 2, 1.3f, 0.7f), ["marble"] = Grained("8d887d", "aca798", "bdb8a8", new Vector3(2, 2, 1), 0.02f, 0.45f, 0.3f),
        ["clay"] = Grained("5e3320", "7d4529", "935a38", new Vector3(2, 2, 1), 0.03f, 0.85f, 1), ["soil"] = Grained("120c08", "20160e", "2c2016", new Vector3(8, 8, 1), 0.08f, 1, 5),
        ["paper"] = Plain("94845f", 0.9f), ["cover"] = Plain("5c2f26", 0.6f), ["wax"] = Plain("b7a37a", 0.5f), ["globe"] = new ShaderMaterial { Shader = GD.Load<Shader>("res://globe.gdshader") },
        ["leaf"] = Leaves(0), ["dry"] = Leaves(1),
        ["glow"] = new StandardMaterial3D { AlbedoColor = new Color("2a0c04"), VertexColorUseAsAlbedo = true, EmissionEnabled = true, Emission = new Color(1, 0.22f, 0.03f), EmissionEnergyMultiplier = 1.6f },
        ["brick"] = Grained("2a0f0a", "4d2116", "6d3524", new Vector3(3, 3, 1), 0.04f, 0.9f, 3), ["steel"] = Plain("8f8c86", 0.32f, 0.9f), ["bone"] = Grained("6f5f42", "a08d68", "bcab86", new Vector3(5, 5, 1), 0.05f, 0.6f, 1),
        ["drape"] = new ShaderMaterial { Shader = GD.Load<Shader>("res://drape.gdshader") },
        ["petal"] = new StandardMaterial3D { AlbedoColor = new Color("cfc7b8"), Roughness = 0.6f, VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, BacklightEnabled = true, Backlight = new Color(0.3f, 0.27f, 0.22f) },
        ["gem"] = Gem, ["folio"] = Folio(),
        ["starchart"] = new ShaderMaterial { Shader = GD.Load<Shader>("res://starchart.gdshader") },
        ["glass"] = Pane, ["log"] = Embers(0), ["glow"] = Embers(1)
    };

    public static readonly StandardMaterial3D Gem = new() { AlbedoColor = new Color("8d6fb0"), Roughness = 0.12f, MetallicSpecular = 0.8f, EmissionEnabled = true, Emission = new Color("5a3a80"), EmissionEnergyMultiplier = 0.12f }; // the doors put their colours in its place
    private static readonly StandardMaterial3D Pane = new()
    {
        AlbedoColor = new Color(0.55f, 0.66f, 0.6f, 0.13f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.06f, MetallicSpecular = 0.9f
    };

    /// <summary>
    /// The pages of an open book, written by Sculpting/folio.py.
    /// </summary>
    private static StandardMaterial3D Folio()
    {
        var pages = Sounds.Picture("folio");
        pages.GenerateMipmaps();
        return new() { AlbedoTexture = ImageTexture.CreateFromImage(pages), AlbedoColor = new Color("c9bda6"), Roughness = 0.9f, VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic };
    }

    private static ShaderMaterial Leaves(float dry)
    {
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://foliage.gdshader") };
        look.SetShaderParameter("dry", dry);
        return look;
    }

    private static ShaderMaterial Embers(float ash)
    {
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://embers.gdshader") };
        look.SetShaderParameter("ash", ash);
        return look;
    }

    /// <summary>
    /// One of the pieces of Sculpting/furniture.py by itself.
    /// </summary>
    public static MeshInstance3D Model(string name) => new() { Mesh = Pieces()[name].Mesh };

    private static readonly Task<Dictionary<string, (Mesh Mesh, List<Vector3> Flames)>> pieces = Main.Elsewhere(LoadPieces);

    /// <summary>
    /// The surfaces and the furniture, the same for all mazes. Whoever asks for this first loads the surfaces.
    /// </summary>
    public static Task Loaded => pieces;

    /// <summary>
    /// Every piece by its name, with the places where it burns.
    /// </summary>
    private static Dictionary<string, (Mesh Mesh, List<Vector3> Flames)> Pieces() => Main.Await(pieces);

    private static Dictionary<string, (Mesh Mesh, List<Vector3> Flames)> LoadPieces()
    {
        // All files at once, each on another core
        var files = new[] { "Figures/einrichtung", "Looks/vintage_grandfather_clock_01", "Looks/marble_bust_01", "Looks/GothicCabinet_01", "Figures/sternwarte" }.Select(name => Main.Elsewhere(() => Sounds.Model(name + ".glb"))).ToArray();
        var pieces = new Dictionary<string, (Mesh Mesh, List<Vector3> Flames)>();
        var surfaces = Surfaces();
        foreach (var all in new[] { files[0].Result, files[4].Result })
        {
            foreach (var part in all.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
            {
                for (int i = 0; i < part.Mesh.GetSurfaceCount(); i++)
                    part.Mesh.SurfaceSetMaterial(i, surfaces[part.Mesh.SurfaceGetMaterial(i).ResourceName is var name && name == "leaf" && part.Name == "withered" ? "dry" : name]);
                pieces[part.Name] = (part.Mesh, part.GetChildren().OfType<Node3D>().Select(f => f.Position).ToList());
            }
            all.Free();
        }
        Task<ArrayMesh> Scan(int file, string like, bool wide = false)
        {
            var room = pieces[like].Mesh.GetAabb();
            return Main.Elsewhere(() => Scanned(files[file].Result, room, wide));
        }
        var (clock, cupboard) = (Scan(1, "clock"), Scan(3, "cabinet", wide: true));
        pieces["bust"] = (Bust(pieces["bust"].Mesh, surfaces["marble"], files[2].Result), new());
        pieces["clock"] = (clock.Result, new());
        // Its dial shone in the dark: the enamel is so white, and in the scan it is all polished metal, a mirror for every candle in the room. The grey of
        // that picture (red is full, green = rough, blue = metal) makes the metal matt and leaves the polished wood as it is
        foreach (int i in Enumerable.Range(0, pieces["clock"].Mesh.GetSurfaceCount()))
            if (pieces["clock"].Mesh.SurfaceGetMaterial(i) is StandardMaterial3D its && its != Pane)
                (its.AlbedoColor, its.Metallic, its.RoughnessTextureChannel) = (new Color("d0b496"), 0.7f, BaseMaterial3D.TextureChannel.Grayscale);
        pieces["cupboard"] = (cupboard.Result, new()); // instead of a cabinet in a study
        return pieces;
    }

    private static readonly Dictionary<double, Mesh> carpets = new();

    private static Mesh CarpetOf(double size)
    {
        if (carpets.TryGetValue(size, out var known))
            return known;
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://carpet.gdshader") };
        look.SetShaderParameter("size", (float)size);
        look.SetShaderParameter("pile", Velvet.NormalTexture);
        return carpets[size] = new PlaneMesh { Size = Vector2.One * (float)size, Material = look };
    }

    // What stands in the observatory where there would be a plant as large as it is
    private static readonly Dictionary<string, string> Instruments = new()
    {
        ["palm"] = "telescope", ["bigleaf"] = "telescope", ["dragontree"] = "telescope", ["ficus"] = "armillary", ["shrub"] = "armillary", ["ivystand"] = "armillary"
    };

    private void Stand(Thing thing, bool tall, Node3D parent)
    {
        var at = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2((float)Math.Cos(thing.Turn), (float)Math.Sin(thing.Turn))), On(thing.At));
        if (thing.Kind == "ring")
        {
            Ring(at.Origin, (float)thing.Size, tall ? 2.3f : 1.72f, tall ? 2 * Height : Height, parent);
            return;
        }
        bool flat = thing.Kind == "carpet";
        if (Realm == Realm.Observatory && Instruments.TryGetValue(thing.Kind, out string? instrument))
            thing = thing with { Kind = instrument };
        var (mesh, flames) = flat ? (CarpetOf(Math.Round(thing.Size, 1)), new()) : Pieces()[thing.Kind == "cabinet" && plan!.RoomAt(thing.At.X, thing.At.Z) is { } room && plan.Themes.GetValueOrDefault(room) == RoomTheme.Study ? "cupboard" : thing.Kind];
        if (flat)
            at.Origin.Y += 0.006f + random.NextSingle() * 0.002f;
        if (thing.Kind == "column" && !tall)
            return;
        if (thing.Kind == "fireplace")
            at.Origin -= at.Basis.Z * 0.11f; // its hearth reaches far out
        if (thing.Kind == "ladder")
        {
            const float back = 0.21f; // of its upper end
            float wall = back;
            while (wall < 0.8f && (at.Origin - at.Basis.Z * wall) is var behind && plan!.Bare(behind.X, behind.Z) < 0)
                wall += 0.005f;
            at.Origin -= at.Basis.Z * (wall - back);
        }
        void Put(Mesh what) => parent.AddChild(new MeshInstance3D
        {
            Mesh = what, Transform = at, VisibilityRangeEnd = ThingsSeen, CastShadow = flat ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On
        });
        Put(mesh);
        if (thing.Kind == "roundtable")
        {
            Put(Pieces()["tablecloth"].Mesh);
            cloths.Add(parent.GetChild<MeshInstance3D>(-1));
        }
        if (flames.Count == 0)
            return;
        var middle = at * (flames.Aggregate((a, b) => a + b) / flames.Count);
        if (thing.Kind == "fireplace")
            Decor.Hearth(flames.Select(f => at * f), middle + at.Basis.Z * 0.42f + Vector3.Up * 0.12f, 3.8f);
        else if (Decor.RoomForCandles(middle))
            Decor.Lit(flames.Select(f => at * f), middle + Vector3.Up * 0.2f, thing.Kind == "candelabrum" ? 2.4f : 1.7f);
    }

    private readonly List<MeshInstance3D> cloths = new();

    /// <summary>
    /// Lifts the cloth of the table that stands there, if it has one.
    /// </summary>
    /// <param name="yaw">On which side, as the player looks.</param>
    public void LiftCloth(Vector3 table, float yaw, float much)
    {
        if (cloths.Find(c => new Vector2(c.Position.X - table.X, c.Position.Z - table.Z).Length() < 0.2f) is not { } cloth)
            return;
        var way = cloth.Basis.Inverse() * new Vector3(Mathf.Sin(yaw), 0, -Mathf.Cos(yaw));
        cloth.SetInstanceShaderParameter("lifted", new Vector2(Mathf.Atan2(way.Z, way.X), much));
    }

    /// <summary>
    /// An iron ring with candles that hangs from the ceiling.
    /// </summary>
    private void Ring(Vector3 middle, float ring, float hangs, float roof, Node3D parent)
    {
        void Put(Mesh mesh, float up, float turn = 0) =>
            parent.AddChild(new MeshInstance3D { Mesh = mesh, Position = middle + Vector3.Up * up, Rotation = new Vector3(0, turn, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        bool large = ring > 0.5f;
        int candles = large ? 14 : 6;
        Put(new TorusMesh { InnerRadius = ring - 0.012f, OuterRadius = ring + 0.012f, Rings = 48, RingSegments = 8, Material = Iron }, hangs);
        foreach (float turn in new[] { 0, Mathf.Pi / 2 })
            Put(new BoxMesh { Size = new Vector3(2 * ring, 0.012f, 0.016f), Material = Iron }, hangs, turn);
        Put(new CylinderMesh { TopRadius = 0.006f, BottomRadius = 0.006f, Height = roof - hangs, RadialSegments = 6, Material = Iron }, (roof + hangs) / 2);
        Decor.Candles(Enumerable.Range(0, candles).Where(_ => random.Next(6) > 0).Select(i => Mathf.Tau * i / candles + 0.4f)
            .Select(a => (middle + new Vector3(ring * Mathf.Cos(a), hangs + 0.012f, ring * Mathf.Sin(a)), Between(0.05f, 0.11f))).ToList(), middle + Vector3.Up * (hangs + 0.2f), large ? 5 : 3.4f);
        if (large && Realm == Realm.Observatory)
            Orrery(middle + Vector3.Up * (hangs - 0.12f), ring, parent);
    }

    /// <summary>
    /// The arms that carry the planets round, and how fast. Main turns them.
    /// </summary>
    public List<(Node3D Arm, float Speed)> Planets { get; } = new();

    /// <summary>
    /// The sun and its planets below a ring of candles; they still go round.
    /// </summary>
    private void Orrery(Vector3 middle, float ring, Node3D parent)
    {
        MeshInstance3D Put(Node3D on, Mesh mesh, Vector3 at, Vector3 turn = default)
        {
            var part = new MeshInstance3D { Mesh = mesh, Position = at, Rotation = turn, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = ThingsSeen };
            on.AddChild(part);
            return part;
        }
        Put(parent, new SphereMesh { Radius = 0.1f, Height = 0.2f, Material = new StandardMaterial3D { AlbedoColor = new Color("d8a040"), Metallic = 0.8f, Roughness = 0.3f, EmissionEnabled = true, Emission = new Color(1, 0.55f, 0.15f), EmissionEnergyMultiplier = 0.5f } }, middle);
        Put(parent, new CylinderMesh { TopRadius = 0.012f, BottomRadius = 0.012f, Height = 0.34f, RadialSegments = 10, Material = Brass }, middle + Vector3.Up * 0.02f);
        var colors = new[] { "8c8274", "c9a878", "3f6f9a", "a2482c", "b98d5e", "c8b27c" };
        var sizes = new[] { 0.018f, 0.028f, 0.03f, 0.023f, 0.062f, 0.05f };
        for (int i = 0; i < colors.Length; i++)
        {
            float far = Mathf.Lerp(0.2f, ring * 1.25f, i / (colors.Length - 1f)), low = -0.03f - 0.022f * i;
            var arm = new Node3D { Position = middle, Rotation = new Vector3(0, Between(0, Mathf.Tau), 0) };
            parent.AddChild(arm);
            Put(arm, new CylinderMesh { TopRadius = 0.004f, BottomRadius = 0.004f, Height = far, RadialSegments = 6, Material = Brass }, new Vector3(far / 2, low, 0), new Vector3(0, 0, Mathf.Pi / 2));
            Put(arm, new CylinderMesh { TopRadius = 0.004f, BottomRadius = 0.004f, Height = -low, RadialSegments = 6, Material = Brass }, new Vector3(far, low / 2, 0));
            Put(arm, new SphereMesh { Radius = sizes[i], Height = 2 * sizes[i], RadialSegments = 32, Rings = 16, Material = new StandardMaterial3D { AlbedoColor = new Color(colors[i]), Roughness = 0.45f, Metallic = 0.25f } }, new Vector3(far, 0.01f, 0));
            if (i == colors.Length - 1)
                Put(arm, new TorusMesh { InnerRadius = 0.068f, OuterRadius = 0.095f, Material = Brass }, new Vector3(far, 0.01f, 0), new Vector3(0.45f, 0, 0)).Scale = new Vector3(1, 0.12f, 1);
            Planets.Add((arm, 0.5f * Mathf.Pow(0.2f / far, 1.5f)));
        }
    }
}
