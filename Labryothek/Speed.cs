using Godot;

namespace Labryothek;

/// <summary>
/// Fits the graphics to the PC: a preset at the first start, and fewer pixels while the graphics card cannot keep up.
/// </summary>
public partial class Main
{
    private const float Smooth = 60, Least = 0.4f; // pictures per second to reach; the smallest render scale
    private const double Plenty = 1.8; // ms per picture on low, or less: medium takes five to eight times as long
    private const int MostLines = 1200; // of the maze on a phone or tablet; texts have all there are
    private const int Away = 30; // pictures per second of a menu behind another window: nobody sees more of them, but hears the fan
    private static readonly Shader LensShader = GD.Load<Shader>("res://lens.gdshader"),
        LightLens = new() { Code = With(LensShader.Code, "LIGHT") }, Glass = new() { Code = With(LensShader.Code, "LIGHT", "GLASS") };
    private static readonly Dictionary<Shader, string> Dear = new[] { "torch", "book", "carpet", "chart", "crack", "drape", "foliage", "globe", "leaf", "page", "plaster", "portrait", "rags", "scroll", "starchart", "starfloor", "tapestry", "wallpaper" }
        .Select(name => GD.Load<Shader>($"res://{name}.gdshader")).ToDictionary(s => s, s => s.Code); // look simpler with LIGHT
    private static bool dear = true;

    // Everything that includes fire.gdshaderinc: one that is missing here is loaded twice at the same time, and the game never starts
    private static readonly Shader[] Noisy = new[] { "book", "dome", "drape", "embers", "foliage", "lens", "loading", "moonbeam", "plaster", "rags", "starchart", "starfloor", "torch", "wallpaper" }.Select(name => GD.Load<Shader>($"res://{name}.gdshader")).ToArray();

    private static string With(string code, params string[] names) => code.Insert(code.IndexOf(';') + 1, string.Concat(names.Select(n => $"\n#define {n}")));

    /// <summary>
    /// Random numbers for the noise in the shaders: to look them up is far cheaper than to work them out for every pixel, above all in the fire.
    /// </summary>
    private static void Dice()
    {
        const int Side = 64;
        var random = new Random(1);
        var layers = new Godot.Collections.Array<Image>();
        for (int i = 0; i < Side; i++)
        {
            var bytes = new byte[Side * Side];
            random.NextBytes(bytes);
            layers.Add(Image.CreateFromData(Side, Side, false, Image.Format.R8, bytes));
        }
        var dice = new ImageTexture3D();
        dice.Create(Image.Format.R8, Side, Side, Side, false, layers);
        foreach (var shader in Noisy.Append(LightLens).Append(Glass))
            shader.SetDefaultTextureParameter("fire_dice", dice);
        GD.Load<Shader>("res://air.gdshader").SetDefaultTextureParameter("dice", dice);
    }

    /// <summary>
    /// The colours of the film for every colour there is: the graphics card looks them up while it finishes the picture, instead of working them out.
    /// The same as the copy in lens.gdshader, and as bright as with the halo there.
    /// </summary>
    private static ImageTexture3D Film(float much)
    {
        const int Side = 64;
        static float Step(float from, float to, float at) => Mathf.SmoothStep(from, to, at);
        static float Light(Vector3 color) => color.Dot(new Vector3(0.2126f, 0.7152f, 0.0722f));
        Vector3 Developed(Vector3 color)
        {
            color *= 1.12f;
            float light = Light(color);
            color = (Vector3.One * light).Lerp(color, Mathf.Lerp(0.60f, 0.86f, Step(0.01f, 0.25f, light)));
            color *= new Vector3(0.76f, 1, 1.18f).Lerp(new Vector3(1, 1, 0.95f).Lerp(new Vector3(1.03f, 1, 0.94f), Step(0.5f, 0.95f, light)), Step(0.015f, 0.30f, light));
            color = color.Lerp(color * color * (Vector3.One * 3 - 2 * color), 0.62f) * 1.08f;
            for (int i = 0; i < 3; i++)
                if (color[i] >= 0.62f)
                    color[i] = 0.62f + 0.36f * (1 - Mathf.Exp(-(color[i] - 0.62f) / 0.36f));
            return color + new Vector3(0, 0.004f, 0.01f) * (1 - light); // 0.0025 less than there: the grain of the lens only adds light in the dark
        }
        static float At(int entry) => entry == 0 ? 0 : (entry + 0.5f) / Side; // the engine looks with the colour itself, so the middle of an entry counts; but black stays black
        var layers = new Godot.Collections.Array<Image>();
        for (int blue = 0; blue < Side; blue++)
        {
            var bytes = new byte[Side * Side * 4];
            for (int i = 0; i < Side * Side; i++)
            {
                var color = new Vector3(At(i % Side), At(i / Side), At(blue));
                color = color.Lerp(Developed(color), much);
                for (int k = 0; k < 3; k++)
                    bytes[i * 4 + k] = (byte)Mathf.RoundToInt(Mathf.Clamp(color[k], 0, 1) * 255);
                bytes[i * 4 + 3] = 255;
            }
            layers.Add(Image.CreateFromData(Side, Side, false, Image.Format.Rgba8, bytes));
        }
        var film = new ImageTexture3D();
        film.Create(Image.Format.Rgba8, Side, Side, Side, false, layers);
        return film;
    }

    private float filmed = -1; // how much of the film look is in the table
    private Texture3D? film;

    /// <summary>
    /// Which lens lies over the picture. On weak graphics cards the one that does not need to see it, as long as that makes no difference.
    /// </summary>
    /// <param name="dread">0..1</param>
    private void ChooseLens(float dread)
    {
        bool light = options["detail"] == 0, sees = !light || dread > 0.02f || chill * options["fear"] > 0.015f || options["gamma"] != 1 || smear.LengthSquared() > 1e-7f;
        var shader = !light ? LensShader : sees ? LightLens : Glass;
        if (lens.Shader != shader)
            lens.Shader = shader;
        lensScreen.Visible = options["film"] > 0 || (light ? sees : options["blur"] > 0 || dread > 0.02f || options["gamma"] != 1);
    }

    private readonly Dictionary<ulong, (bool Relief, bool Hollows, Texture2D? Rough, BaseMaterial3D.SpecularModeEnum Shine)> plain = new(); // surfaces without their details, and what they had
    private readonly List<Node> arrived = new(); // since the last picture

    /// <summary>
    /// Surfaces with or without relief, hollows and gloss. On phones the light is then worked out for each corner, not for each pixel;
    /// the renderer for PCs leaves things that are drawn many at once (books) dark that way, so there they only lose their shine. So does what has two sides: the light for each corner leaves the back black.
    /// </summary>
    private void ChooseSurfaces(bool detail)
    {
        arrived.Clear();
        if (!detail)
        {
            arrived.AddRange(GetTree().Root.FindChildren("*", "GeometryInstance3D", true, false));
            GetTree().NodeAdded += Arrive;
            return;
        }
        GetTree().NodeAdded -= Arrive;
        foreach (var (id, (relief, hollows, rough, shine)) in plain)
            if (InstanceFromId(id) is BaseMaterial3D its)
                (its.NormalEnabled, its.AOEnabled, its.RoughnessTexture, its.SpecularMode, its.ShadingMode) = (relief, hollows, rough, shine, BaseMaterial3D.ShadingModeEnum.PerPixel);
        plain.Clear();
    }

    private void Arrive(Node node)
    {
        if (node is GeometryInstance3D)
            arrived.Add(node);
    }

    /// <summary>
    /// A moment after they have come: by then they wear what they will wear.
    /// </summary>
    private void Simplify()
    {
        static IEnumerable<Material?> Worn(Mesh? mesh) => mesh == null ? Array.Empty<Material?>() : Enumerable.Range(0, mesh.GetSurfaceCount()).Select(mesh.SurfaceGetMaterial);
        foreach (var node in arrived.Where(IsInstanceValid).Cast<GeometryInstance3D>())
        {
            var worn = node switch
            {
                MeshInstance3D one => Worn(one.Mesh).Concat(Enumerable.Range(0, one.GetSurfaceOverrideMaterialCount()).Select(one.GetSurfaceOverrideMaterial)),
                MultiMeshInstance3D many => Worn(many.Multimesh?.Mesh),
                _ => Array.Empty<Material?>()
            };
            foreach (var its in worn.Append(node.MaterialOverride).OfType<BaseMaterial3D>()) // but not metal: all one sees of it is what it mirrors
                if (its.ShadingMode == BaseMaterial3D.ShadingModeEnum.PerPixel && its.Metallic < 0.3f && plain.TryAdd(its.GetInstanceId(), (its.NormalEnabled, its.AOEnabled, its.RoughnessTexture, its.SpecularMode)))
                {
                    (its.NormalEnabled, its.AOEnabled, its.RoughnessTexture) = (false, false, null);
                    if (Handy && its.CullMode != BaseMaterial3D.CullModeEnum.Disabled)
                        its.ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex;
                    else
                        its.SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled;
                }
        }
        arrived.Clear();
    }

    private float share = 1;       // of the render scale, while the graphics card is too slow for all of it
    private float slowFor, idleFor; // seconds
    private readonly List<double> drawn = new(); // ms per picture, while a preset is tried
    private int trying = -1;       // which one; -1 = none

    private void ApplySpeed()
    {
        bool detail = options["detail"] > 0;
        var view = GetViewport();
        if (dear != detail)
            foreach (var (shader, code) in Dear)
                shader.Code = detail ? code : With(code, "LIGHT").Insert(code.IndexOf(';') + 1, code.Contains("unshaded") ? "" : $"\nrender_mode {(Handy && !code.Contains("cull_disabled") ? "vertex_lighting" : "specular_disabled")};");
        if (dear != detail)
            ChooseSurfaces(detail);
        dear = detail;
        Carpenter.Sharp = !detail; // the maze that is there keeps its edges
        view.TextureMipmapBias = options["textures"] switch { 0 => 3.5f, 1 => 1, _ => 0 }; // each step has half as many points each way
        if (!detail && filmed != options["film"])
            film = Film(filmed = options["film"]);
        environment.AdjustmentColorCorrection = detail || filmed == 0 ? null : film;
        environment.AdjustmentEnabled |= environment.AdjustmentColorCorrection != null;
        ChooseLens(lens.GetShaderParameter("amount").AsSingle());
        Figure.Refine(GetTree(), detail);
        view.AnisotropicFilteringLevel = detail ? Viewport.AnisotropicFiltering.Anisotropy4X : Viewport.AnisotropicFiltering.Anisotropy2X;
        view.PositionalShadowAtlasSize = detail ? 4096 : 2048;
        if (options["adapt"] == 0)
            share = 1;
        bool native = !Handy || options["native"] > 0;
        float most = Handy && native ? Math.Min(1, (float)MostLines / Math.Max(1, Math.Min(GetWindow().Size.X, GetWindow().Size.Y))) : 1; // no more than anybody sees on a small screen
        view.Scaling3DScale = options["fsr"] == 0 ? most : Math.Min(most, Math.Max(Math.Min(Least, options["scale"]), options["scale"] * share) * (native ? most : TextScale)); // not native, larger texts make the whole picture smaller
        RenderingServer.ViewportSetMeasureRenderTime(view.GetViewportRid(), options["adapt"] > 0 || trying >= 0 || checkFolder != null);
    }

    /// <summary>
    /// The first start: nobody has chosen yet. A guess by the kind of graphics card, then the menu shows whether it is right.
    /// </summary>
    private void ChoosePreset()
    {
        if (options.Text("options", "graphics") != null)
            return;
        trying = RenderingServer.GetVideoAdapterType() == RenderingDevice.DeviceType.DiscreteGpu ? 2 : 0;
        options.Preset = trying;
    }

    private void KeepSpeed(float dt)
    {
        if (Loading)
            return;
        bool away = !DisplayServer.WindowIsFocused() && Argument("hidden") == null;
        int limit = away && InMenu ? Away : Options.FpsLimits[(int)options["fpslimit"]];
        if (Engine.MaxFps != limit)
            Engine.MaxFps = limit;
        if (away)
            return;
        double card = RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid());
        if (trying >= 0)
            TryPreset(card);
        else if (options["adapt"] > 0 && options["fsr"] > 0)
            Adapt(dt, card, Engine.GetFramesPerSecond());
    }

    /// <summary>
    /// Down while it is too slow, or from low to medium if there is plenty of room. Ends when the player chooses.
    /// </summary>
    private void TryPreset(double card)
    {
        if (options["graphics"] != trying || menu.Welcomed)
        {
            trying = -1;
            ApplySpeed();
            return;
        }
        drawn.Add(card);
        if (drawn.Count < 60)
            return;
        double typical = drawn.Skip(30).Order().ElementAt(15); // the first ones still make shaders
        drawn.Clear();
        int next = typical > 11 && trying > 0 ? trying - 1 : typical is > 0 and < Plenty && trying == 0 ? 1 : -1;
        if (next >= 0)
            options.Preset = next;
        trying = next == 1 && typical < Plenty ? -1 : next; // up only once, or it would go to and fro
        ApplySpeed();
        if (menu.Visible && menu.Current == Menu.Page.Welcome)
            menu.Refresh();
    }

    /// <summary>
    /// Fewer pixels at once when pictures come too late because of the graphics card, more again only after a while with plenty of room.
    /// </summary>
    private void Adapt(float dt, double card, double fps)
    {
        int limit = Engine.MaxFps;
        float wanted = Math.Min(Smooth, limit > 0 ? limit : Smooth);
        double load = card * wanted / 1000; // 1 = just in time
        bool late = fps < wanted * 0.93f && load > 0.75;
        (slowFor, idleFor) = (late ? slowFor + dt : 0, load is > 0 and < 0.6 ? idleFor + dt : 0);
        float next = slowFor > 1 ? share * Math.Clamp((float)Math.Sqrt(0.85 / load), 0.75f, 0.95f) : idleFor > 5 ? share * 1.08f : share;
        next = Math.Clamp(next, Least / Math.Max(Least, options["scale"]), 1);
        if (slowFor > 1 || idleFor > 5)
            (slowFor, idleFor) = (0, 0);
        if (next == share)
            return;
        share = next;
        ApplySpeed();
    }
}
