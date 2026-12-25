using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// A maze takes a second or two to make. It is made in small pieces between the pictures, behind a screen on which a labyrinth is drawn in a book, by candlelight.
/// </summary>
public partial class Main
{
    private const double PieceMs = 7;     // of each picture for the maze, so there is always time for the candle
    private const int Looks = 12;         // pictures of the new maze nobody sees: the graphics card gets to know everything round the player
    private const float FadeSeconds = 0.5f;
    private const float UsualPieces = 60; // about that many; only for how far it is drawn

    private readonly LoadingScreen loading = new();
    private IEnumerator<int>? making;
    private Action? afterwards;
    private int looks, piecesDone;
    private readonly List<string> slowPieces = new(); // for the check
    private (float, string?, float, Haunting, float, MapCode?) made; // which options the current maze was made with

    private (float, string?, float, Haunting, float, MapCode?) Wanted => (options["own"], menu.OwnFile, options["difficulty"], options.Ghosts, options["realm"], menu.Fixed);

    /// <summary>
    /// Nothing can be played yet.
    /// </summary>
    private bool Loading => making != null || looks > 0;

    /// <summary>
    /// Makes a maze behind the loading screen.
    /// </summary>
    private void Load(Action then, string? map = null, List<Cell>? test = null, bool learn = false, Draft? draft = null)
    {
        if (checkFolder != null && Argument("only") != "loading") // the checks go on in the next line
        {
            NewMaze(map, test, learn, draft);
            then();
            return;
        }
        if (Loading)
            return;
        making = MakeMaze(map, test, learn, draft).GetEnumerator();
        piecesDone = 0;
        Uncover(then);
    }

    /// <summary>
    /// Goes on with the current maze once all of it was drawn.
    /// </summary>
    private void Uncover(Action then)
    {
        (afterwards, looks) = (then, Looks + 2); // two pictures of the loading screen alone, so it is there before anything takes long
        menu.Visible = editor.Visible = planEditor.Visible = hud.Visible = false;
        loading.Open();
    }

    /// <returns>True while there is nothing else to do in this frame.</returns>
    private bool KeepLoading(double delta)
    {
        if (IsInstanceValid(intro) && intro!.Arriving)
            return true;
        loading.Animate((float)delta, making == null ? 1 : 0.95f * (1 - Mathf.Exp(-2 * piecesDone / UsualPieces)));
        if (looks > Looks)
        {
            looks--;
            return true;
        }
        if (making != null)
        {
            var spent = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                double before = spent.Elapsed.TotalMilliseconds;
                bool more = making.MoveNext();
                if (spent.Elapsed.TotalMilliseconds - before > 40)
                    slowPieces.Add($"{piecesDone}: {spent.Elapsed.TotalMilliseconds - before:0} ms");
                if (!more)
                {
                    making = null;
                    break;
                }
                piecesDone++;
            }
            while (spent.Elapsed.TotalMilliseconds < PieceMs);
            return true;
        }
        if (looks-- == Looks)
            (camera.Position, lantern.Position) = (new Vector3(x, FloorAt(x, z) + EyeHeight, z), new Vector3(x, FloorAt(x, z) + EyeHeight, z));
        camera.Rotation = new Vector3(0, -yaw + looks * Mathf.Tau / Looks, 0);
        if (looks > 0)
            return true;
        (lastLook, torchLook, heroYaw) = (new Vector2(yaw, pitch), new Vector2(yaw, pitch), yaw);
        afterwards!();
        loading.Close(FadeSeconds);
        return false;
    }
}

public partial class LoadingScreen : ColorRect
{
    private readonly ShaderMaterial look = new() { Shader = GD.Load<Shader>("res://loading.gdshader") };
    private readonly Label text = new() { Text = "The library rearranges itself", HorizontalAlignment = HorizontalAlignment.Center, AnchorRight = 1, AnchorTop = 0.925f, AnchorBottom = 0.925f, OffsetBottom = 40 };
    private float age, shown;
    private Tween? fade;

    public LoadingScreen()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        (Material, Visible) = (look, false);
        foreach (var (name, file) in new[] { ("candle1", "kerze1"), ("candle2", "kerze2"), ("moon", "mond"), ("ink", "tinte") })
        {
            var picture = new Image();
            picture.LoadWebpFromBuffer(Sounds.Asset($"Pictures/laden_{file}.webp"));
            picture.GenerateMipmaps();
            look.SetShaderParameter(name, ImageTexture.CreateFromImage(picture));
        }
        text.AddThemeFontSizeOverride("font_size", 28);
        text.AddThemeColorOverride("font_color", new Color("e2c48a"));
        text.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
        text.AddThemeConstantOverride("shadow_outline_size", 10);
        AddChild(text);
    }

    public void Open()
    {
        fade?.Kill(); // or it would hide this one
        text.SelfModulate = Colors.White;
        (Visible, shown, MouseFilter, Modulate) = (true, 0, MouseFilterEnum.Stop, Colors.White);
        look.SetShaderParameter("gone", 0);
        Animate(0, 0);
    }

    public void Close(float seconds)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        fade = CreateTween();
        fade.TweenMethod(Callable.From((float gone) => { look.SetShaderParameter("gone", gone); text.SelfModulate = Colors.White with { A = 1 - gone }; }), 0f, 1f, seconds);
        fade.TweenCallback(Callable.From(() => { Visible = false; text.SelfModulate = Colors.White; }));
    }

    public void Animate(float dt, float done)
    {
        age += dt;
        shown = Mathf.Lerp(shown, done, 1 - Mathf.Exp(-6 * dt));
        look.SetShaderParameter("size", Size);
        look.SetShaderParameter("age", age);
        look.SetShaderParameter("done", shown);
    }
}
