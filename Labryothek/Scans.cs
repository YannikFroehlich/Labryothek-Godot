using Godot;

namespace Labryothek;

/// <summary>
/// Photographed surfaces and scanned furniture (Looks/, all CC0 from polyhaven.com).
/// </summary>
public partial class MazeMesh
{
    /// <param name="map">color, normal, height, or surface: shade of the hollows in red, roughness in green.</param>
    private static Texture2D Photo(string asset, string map) => Photos.All[$"{asset}_{map}.webp"].Result;

    /// <param name="tint">Above 1 makes it lighter.</param>
    /// <param name="scale">Repeats per cell.</param>
    private static StandardMaterial3D Photographed(string asset, Color tint, float scale, float relief = 1, float roughness = 1, string? color = null)
    {
        var surface = Photo(asset, "surface");
        return new StandardMaterial3D
        {
            AlbedoColor = tint, AlbedoTexture = Photo(color ?? asset, "color"), NormalEnabled = true, NormalTexture = Photo(asset, "normal"), NormalScale = relief,
            RoughnessTexture = surface, RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Green, Roughness = roughness,
            AOEnabled = true, AOTexture = surface, AOTextureChannel = BaseMaterial3D.TextureChannel.Red, AOLightAffect = 0.5f,
            Uv1Scale = new Vector3(scale, scale, 1), VertexColorUseAsAlbedo = true, TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
    }

    /// <summary>
    /// The stones hide the joints behind them when one walks past (parallax occlusion mapping).
    /// </summary>
    public static void Deepen(bool on)
    {
        if (on)
            (Stone.HeightmapTexture, Stone.HeightmapScale, Stone.HeightmapDeepParallax, Stone.HeightmapMinLayers, Stone.HeightmapMaxLayers) = (Stone.HeightmapTexture ?? Photo("stone_tiles_02", "height"), 2, true, 4, 16);
        Stone.HeightmapEnabled = on;
    }

    /// <summary>
    /// A scanned piece as one mesh, as high as the one whose place it takes.
    /// </summary>
    /// <param name="all">What was in its file; not needed any more afterwards.</param>
    /// <param name="wide">As wide instead of as high.</param>
    /// <param name="onto">What it is added to; it then stands where <paramref name="like"/> is.</param>
    private static ArrayMesh Scanned(Node3D all, Aabb like, bool wide = false, ArrayMesh? onto = null)
    {
        var parts = all.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().ToList();
        Transform3D Place(Node3D part) => part.GetParent() is Node3D above && above != all ? Place(above) * part.Transform : part.Transform;
        var size = parts.Select(p => Place(p) * p.Mesh.GetAabb()).Aggregate((a, b) => a.Merge(b));
        float scale = wide ? like.Size.X / size.Size.X : like.Size.Y / size.Size.Y;
        var foot = onto == null ? Vector3.Zero : new Vector3(like.GetCenter().X, like.Position.Y - size.Position.Y * scale, like.GetCenter().Z);
        var mesh = onto ?? new ArrayMesh();
        foreach (var part in parts)
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); i++)
            {
                var tool = new SurfaceTool();
                tool.AppendFrom(part.Mesh, i, new Transform3D(Basis.Identity.Scaled(Vector3.One * scale), foot) * Place(part));
                var look = part.Mesh.SurfaceGetMaterial(i);
                if (look is BaseMaterial3D its)
                    its.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                tool.SetMaterial(look.ResourceName.EndsWith("_glass") ? Pane : look);
                tool.Commit(mesh);
            }
        all.Free();
        return mesh;
    }

    /// <summary>
    /// The head on the pedestal; the pedestal stays.
    /// </summary>
    private static ArrayMesh Bust(Mesh old, Material marble, Node3D scan)
    {
        var mesh = new ArrayMesh();
        Aabb head = default;
        for (int i = 0; i < old.GetSurfaceCount(); i++)
        {
            var tool = new SurfaceTool();
            tool.AppendFrom(old, i, Transform3D.Identity);
            if (old.SurfaceGetMaterial(i) == marble)
                head = tool.GetAabb();
            else
            {
                tool.SetMaterial(old.SurfaceGetMaterial(i));
                tool.Commit(mesh);
            }
        }
        return Scanned(scan, head, onto: mesh);
    }
}

/// <summary>
/// The photos of the surfaces, all at once and each read on another core. Godot has imported them: packed as the graphics card reads them, a quarter of the memory.
/// </summary>
public static class Photos
{
    public static readonly Dictionary<string, Task<Texture2D>> All = ResourceLoader.ListDirectory("res://Looks").Where(file => file.EndsWith(".webp")).ToDictionary(file => file, file => Main.Elsewhere(() => Load(file)));

    private static Texture2D Load(string file)
    {
        string path = "Looks/" + file;
        using var other = Mods.Read(path) is { } its ? Sounds.Unpacked(its) : null;
        if (other == null && GD.Load<Texture2D>("res://" + path) is { } packed)
            return packed;
        // Of a mod, or right after a clone, when nothing is imported yet: it looks the same, but takes four times the memory
        using var image = other ?? Sounds.Unpacked(Sounds.Asset(path))!;
        while (OS.HasFeature("mobile") && image.GetWidth() > 1024)
            image.ShrinkX2();
        image.GenerateMipmaps(renormalize: file.Contains("_normal"));
        return ImageTexture.CreateFromImage(image);
    }
}
