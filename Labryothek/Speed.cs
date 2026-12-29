using Godot;

namespace Labryothek;

/// <summary>
/// Fits the graphics to the PC: a preset at the first start, and fewer pixels while the graphics card cannot keep up.
/// </summary>
public partial class Main
{
    private const float Smooth = 60, Least = 0.4f; // pictures per second to reach; the smallest render scale
    private const int Away = 30; // pictures per second of a menu behind another window: nobody sees more of them, but hears the fan
    private static readonly Shader LensShader = GD.Load<Shader>("res://lens.gdshader"),
        LightLens = new() { Code = LensShader.Code.Replace("shader_type canvas_item;", "shader_type canvas_item;\n#define LIGHT") };

    // Everything that includes fire.gdshaderinc: one that is missing here is loaded twice at the same time, and the game never starts
    private static readonly Shader[] Noisy = new[] { "book", "dome", "drape", "embers", "foliage", "lens", "loading", "moonbeam", "plaster", "rags", "starchart", "starfloor", "torch", "wallpaper" }.Select(name => GD.Load<Shader>($"res://{name}.gdshader")).ToArray();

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
        foreach (var shader in Noisy.Append(LightLens))
            shader.SetDefaultTextureParameter("fire_dice", dice);
    }

    private float share = 1;       // of the render scale, while the graphics card is too slow for all of it
    private float slowFor, idleFor; // seconds
    private readonly List<double> drawn = new(); // ms per picture, while a preset is tried
    private int trying = -1;       // which one; -1 = none

    private void ApplySpeed()
    {
        bool detail = options["detail"] > 0;
        var view = GetViewport();
        var shader = detail ? LensShader : LightLens;
        if (lens.Shader != shader)
            lens.Shader = shader;
        Figure.Refine(GetTree(), detail);
        view.AnisotropicFilteringLevel = detail ? Viewport.AnisotropicFiltering.Anisotropy4X : Viewport.AnisotropicFiltering.Anisotropy2X;
        view.PositionalShadowAtlasSize = detail ? 4096 : 2048;
        if (options["adapt"] == 0)
            share = 1;
        view.Scaling3DScale = options["fsr"] == 0 ? 1 : Math.Min(1, Math.Max(Math.Min(Least, options["scale"]), options["scale"] * share) * (OS.HasFeature("mobile") ? TextScale : 1)); // there larger texts make the whole picture smaller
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
        int next = typical > 11 && trying > 0 ? trying - 1 : typical is > 0 and < 4 && trying == 0 ? 1 : -1;
        if (next >= 0)
            options.Preset = next;
        trying = next == 1 && typical < 4 ? -1 : next; // up only once, or it would go to and fro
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
