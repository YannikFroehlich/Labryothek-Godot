using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// A maze takes a second or two to make. It is made in small pieces between the pictures, behind a screen on which a labyrinth is drawn in a book, by candlelight.
/// </summary>
public partial class Main
{
    private const int Looks = 12;         // pictures of the new maze nobody sees: the graphics card gets to know everything round the player
    private const ulong SlowLooks = 1500, LongestTour = 20000; // ms: so long only if the graphics driver sees these things for the first time ever; for the rest of the maze then
    private const float FadeSeconds = 0.5f;
    private const float UsualPieces = 60; // about that many; only for how far it is drawn

    private readonly LoadingScreen loading = new();
    private IEnumerator<int>? making;
    private Action? afterwards;
    private int looks, piecesDone;
    private ulong looking; // since when, in ms
    private List<Spot>? tour; // through the whole maze, four pictures at each place
    private readonly List<string> slowPieces = new(); // for the check
    private (float, string?, float, Haunting, float, MapCode?) made; // which options the current maze was made with

    private (float, string?, float, Haunting, float, MapCode?) Wanted => (options["own"], menu.OwnFile, options["difficulty"], options.Ghosts, options["realm"], menu.Fixed);

    /// <summary>
    /// Nothing can be played yet.
    /// </summary>
    private bool Loading => making != null || looks > 0;

    /// <summary>
    /// How much of each picture is for the maze: there is always time left for the candle. On the first logo nothing moves.
    /// </summary>
    private double PieceMs => IsInstanceValid(intro) ? 150 : Engine.MaxFps is > 0 and < 60 ? 1000.0 / Engine.MaxFps - 10 : 7;

    private static int elsewhere;

    /// <summary>
    /// Work for another core that needs the engine: the game does not end before it is done.
    /// </summary>
    public static Task<T> Elsewhere<T>(Func<T> work)
    {
        Interlocked.Increment(ref elsewhere);
        return System.Threading.Tasks.Task.Run(() =>
        {
            try { return work(); }
            finally { Interlocked.Decrement(ref elsewhere); }
        });
    }

    /// <summary>
    /// Is the work of another core done? If not, this one does what the others need from the graphics card: only the main thread may.
    /// </summary>
    public static bool Done(Task work, int wait = 2)
    {
        if (!work.Wait(wait))
            RenderingServer.ForceSync();
        return work.IsCompleted;
    }

    public static T Await<T>(Task<T> work)
    {
        while (!Done(work)) { }
        return work.Result;
    }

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
        making.MoveNext(); // other cores already think about it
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
        ulong looked = Time.GetTicksMsec() - looking;
        loading.Animate((float)delta, tour != null ? Math.Max(1 - looks / (4f * tour.Count), looked / (float)LongestTour) : making == null ? 1 : 0.95f * (1 - Mathf.Exp(-2 * piecesDone / UsualPieces)));
        if (tour != null && IsInstanceValid(intro)) // first the logos: it would hold them up
        {
            looking = Time.GetTicksMsec();
            return true;
        }
        if (looks > Looks && tour == null)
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
                bool more;
                try
                {
                    more = making.MoveNext();
                }
                catch when (Mods.Blame())
                {
                    throw;
                }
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
        if (looks == Looks && tour == null)
            looking = Time.GetTicksMsec();
        looks--;
        if (options["detail"] == 0)
            lens.Shader = looks % 2 == 0 ? Glass : LightLens; // both are needed in the game
        var (atX, atZ) = tour == null ? (x, z) : ((float)tour[looks / 4].X, (float)tour[looks / 4].Z);
        camera.Position = lantern.Position = new Vector3(atX, FloorAt(atX, atZ) + EyeHeight, atZ);
        camera.Rotation = new Vector3(0, -yaw + looks * Mathf.Tau / (tour == null ? Looks : 4), 0);
        if (tour != null && figure != null)
            (figure.Position, figure.Visible) = (camera.Position - camera.Basis.Z * 1.5f + Vector3.Down * EyeHeight, looks % 2 == 0); // things look different in its light, too
        if (looks > 0 && (tour == null || looked < LongestTour))
            return true;
        if (tour == null && looked > SlowLooks && OS.HasFeature("mobile"))
        {
            // It would take as long for whatever comes into view later, in the middle of the game: better now. A few places all over the maze show most of it.
            // Not on a PC: there Godot does it beside the game (ubershaders)
            tour = (plan?.Rooms.Select(r => r.Middle).Concat(plan.Corridors.Select(c => c.Line[c.Line.Count / 2])) ?? game.Map.Where(game.IsPassable).Select(c => new Spot(c.X + 0.5, c.Y + 0.5)))
                .Select((at, i) => (at, i)).OrderBy(p => p.i % 5).Select(p => p.at).ToList();
            (looks, looking, Engine.MaxFps) = (4 * tour.Count, Time.GetTicksMsec(), 0);
            loading.Text = "Only the first time takes this long";
            return true;
        }
        if (tour != null)
            Engine.MaxFps = Options.FpsLimits[(int)options["fpslimit"]];
        (looks, tour) = (0, null);
        (lastLook, torchLook, heroYaw) = (new Vector2(yaw, pitch), new Vector2(yaw, pitch), yaw);
        afterwards!();
        loading.Close(FadeSeconds);
        return false;
    }
}

public partial class LoadingScreen : ColorRect
{
    private readonly ShaderMaterial look = new() { Shader = GD.Load<Shader>("res://loading.gdshader") };
    private readonly Label text = new() { HorizontalAlignment = HorizontalAlignment.Center, AnchorRight = 1, AnchorTop = 0.925f, AnchorBottom = 0.925f, OffsetBottom = 40 };
    private float age, shown;
    private Tween? fade;

    public string Text { set => text.Text = value; }

    public LoadingScreen()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        (Material, Visible) = (look, false);
        foreach (var (name, file) in new[] { ("candle1", "kerze1"), ("candle2", "kerze2"), ("moon", "mond"), ("ink", "tinte") })
        {
            var picture = Sounds.Picture($"laden_{file}");
            picture.GenerateMipmaps();
            look.SetShaderParameter(name, ImageTexture.CreateFromImage(picture));
        }
        text.AddThemeFontSizeOverride("font_size", 28);
        text.AddThemeColorOverride("font_color", Skin.Tint("loading"));
        text.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
        text.AddThemeConstantOverride("shadow_outline_size", 10);
        AddChild(text);
    }

    public void Open()
    {
        fade?.Kill(); // or it would hide this one
        Text = "The library rearranges itself";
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
