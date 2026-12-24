using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The furniture and plants of the rooms. They come from Figures/einrichtung.glb, built by Sculpting/furniture.py; their surfaces are the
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
        ["wood"] = Wood, ["stone"] = Stone, ["cloth"] = Velvet, ["wine"] = Grained("3d0f13", "511419", "691d22", new Vector3(3, 3, 1), 0.05f, 0.95f, 1.2f), ["brass"] = Plain("b08a3c", 0.35f, 0.9f), ["iron"] = Plain("242323", 0.6f, 0.7f),
        ["leather"] = Grained("3a100e", "54191a", "6b2622", new Vector3(3, 3, 1), 0.05f, 0.4f, 1.6f), ["marble"] = Grained("8d887d", "aca798", "bdb8a8", new Vector3(2, 2, 1), 0.02f, 0.45f, 0.3f),
        ["clay"] = Grained("5e3320", "7d4529", "935a38", new Vector3(2, 2, 1), 0.03f, 0.85f, 1), ["soil"] = Grained("120c08", "20160e", "2c2016", new Vector3(8, 8, 1), 0.08f, 1, 5),
        ["paper"] = Plain("b5a47e", 0.9f), ["cover"] = Plain("5c2f26", 0.6f), ["wax"] = Plain("b7a37a", 0.5f), ["globe"] = new ShaderMaterial { Shader = GD.Load<Shader>("res://globe.gdshader") },
        ["leaf"] = new StandardMaterial3D
        {
            AlbedoColor = new Color("3d6a2c"), Roughness = 0.5f, VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, BacklightEnabled = true, Backlight = new Color(0.1f, 0.16f, 0.04f)
        },
        ["glow"] = new StandardMaterial3D { AlbedoColor = new Color("2a0c04"), VertexColorUseAsAlbedo = true, EmissionEnabled = true, Emission = new Color(1, 0.22f, 0.03f), EmissionEnergyMultiplier = 1.6f }
    };

    private static Dictionary<string, (Mesh Mesh, List<Vector3> Flames)>? pieces;

    /// <summary>
    /// Every piece by its name, with the places where it burns.
    /// </summary>
    private static Dictionary<string, (Mesh Mesh, List<Vector3> Flames)> Pieces()
    {
        if (pieces != null)
            return pieces;
        pieces = new();
        var surfaces = Surfaces();
        var (file, state) = (new GltfDocument(), new GltfState());
        if (file.AppendFromBuffer(Sounds.Asset("Figures/einrichtung.glb"), "", state) != Error.Ok)
            throw new InvalidDataException("The furniture is damaged");
        var all = file.GenerateScene(state);
        foreach (var part in all.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
        {
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); i++)
                part.Mesh.SurfaceSetMaterial(i, surfaces[part.Mesh.SurfaceGetMaterial(i).ResourceName]);
            pieces[part.Name] = (part.Mesh, part.GetChildren().OfType<Node3D>().Select(f => f.Position).ToList());
        }
        all.Free();
        return pieces;
    }

    private static readonly Dictionary<double, Mesh> carpets = new();

    private static Mesh CarpetOf(double size)
    {
        if (carpets.TryGetValue(size, out var known))
            return known;
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://carpet.gdshader") };
        look.SetShaderParameter("size", (float)size);
        return carpets[size] = new PlaneMesh { Size = Vector2.One * (float)size, Material = look };
    }

    private void Stand(Thing thing, bool tall, Node3D parent)
    {
        var at = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2((float)Math.Cos(thing.Turn), (float)Math.Sin(thing.Turn))), new Vector3((float)thing.At.X, 0, (float)thing.At.Z));
        if (thing.Kind == "ring")
        {
            Ring(at.Origin, (float)thing.Size, tall ? 2.3f : 1.72f, tall ? 2 * Height : Height, parent);
            return;
        }
        bool flat = thing.Kind == "carpet";
        var (mesh, flames) = flat ? (CarpetOf(Math.Round(thing.Size, 1)), new()) : Pieces()[thing.Kind];
        if (flat)
            at.Origin.Y = 0.006f + random.NextSingle() * 0.002f;
        if (thing.Kind == "column" && !tall)
            return;
        parent.AddChild(new MeshInstance3D
        {
            Mesh = mesh, Transform = at, VisibilityRangeEnd = ThingsSeen, CastShadow = flat ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On
        });
        if (flames.Count == 0)
            return;
        var middle = at * (flames.Aggregate((a, b) => a + b) / flames.Count);
        if (thing.Kind == "fireplace")
            Decor.Hearth(flames.Select(f => at * f), middle + at.Basis.Z * 0.45f + Vector3.Up * 0.15f, 3.4f);
        else if (Decor.RoomForCandles(middle))
            Decor.Lit(flames.Select(f => at * f), middle + Vector3.Up * 0.2f, thing.Kind == "candelabrum" ? 2.4f : 1.7f);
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
    }
}
