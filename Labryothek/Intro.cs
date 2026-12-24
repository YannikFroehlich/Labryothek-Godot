using Godot;

namespace Labryothek;

/// <summary>
/// The logos when the game starts: Godot, YF Apps, Labryothek. The first maze is made behind the first one, on which nothing moves: it stays until
/// everything is there and runs smoothly, so the others are never held up. Any key goes on to the next.
/// </summary>
public partial class Intro : ColorRect
{
    private const float Fade = 0.45f;
    private static readonly float[] Seconds = { 2.4f, 3.2f, 3.4f };
    private static readonly Color Dark = new("0d0906"), Wheat = new("f3e2b8"), Gold = new("e8b04a");

    private readonly Control[] pages = new Control[3];
    private readonly List<(Line2D line, Vector2[] points, int page, float from, float to)> strokes = new();
    private readonly AudioStreamPlayer sound = new() { Bus = Sounds.Effects };
    private readonly Func<bool> loading;
    private readonly ColorRect cover = new() { Color = Dark, MouseFilter = MouseFilterEnum.Ignore }; // fades the logos: each stroke on its own would shine through the next
    private Control dot = null!, title = null!, glow = null!;
    private int page;
    private float age;
    private bool leaving;
    private ulong lastPicture; // when, in ms
    private double ready; // seconds since the maze is there
    private int smooth; // pictures in a row that came in time, since the maze is there

    public int Page => page;
    public bool Written => strokes.All(s => s.page != page || s.line.Points.Length == s.points.Length); // both for the check

    /// <summary>
    /// The first logo is just coming up: nothing may hold it up yet.
    /// </summary>
    public bool Arriving => page == 0 && age < Fade + 0.1f;

    /// <param name="loading">Is the first maze still being made?</param>
    public Intro(Func<bool> loading, Theme theme)
    {
        this.loading = loading;
        (Color, Theme, MouseFilter) = (Dark, theme, MouseFilterEnum.Stop);
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(sound);
        for (int i = 0; i < pages.Length; i++)
        {
            // Its origin is the middle of the screen
            pages[i] = new Control { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
            pages[i].SetAnchorsPreset(LayoutPreset.Center);
            AddChild(pages[i]);
        }

        var logo = new Image();
        logo.LoadSvgFromString(Sounds.Asset("Pictures/godot.svg").GetStringFromUtf8(), 5);
        logo.GenerateMipmaps();
        Say(0, "Made with", 30, -150, Wheat with { A = 0.6f });
        pages[0].AddChild(new TextureRect { Texture = ImageTexture.CreateFromImage(logo), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, TextureFilter = TextureFilterEnum.LinearWithMipmaps, Position = new Vector2(-280, -90), Size = new Vector2(560, 560 * 69 / 187f) });

        // The strokes of Sculpting/yf-apps-logo.svg, written one after the other
        var white = new Color("f0efea");
        Vector2 Put(float px, float py) => (new Vector2(px, py) - new Vector2(97, 37)) * 5;
        void Write(float from, float to, params Vector2[] points) => Stroke(1, points.Select(p => Put(p.X, p.Y)).ToArray(), 30, white, from, to);
        // Half a circle from the top to the bottom, to the left (-1) or to the right (1)
        IEnumerable<Vector2> Bow(float px, float top, float radius, int side) => Enumerable.Range(0, 25).Select(i => new Vector2(px + side * radius * Mathf.Sin(i * Mathf.Pi / 24), top + radius - radius * Mathf.Cos(i * Mathf.Pi / 24)));
        Write(0.1f, 0.25f, new(15, 18), new(28.4f, 33));
        Write(0.2f, 0.4f, new(34, 18), new(22, 50));
        Write(0.4f, 0.65f, Curve(new(50, 16), new(44, 16), new(41, 19), new(41, 25)).Append(new(41, 48)).ToArray());
        Write(0.6f, 0.75f, new(29.5f, 30), new(49, 30));
        // Every letter is one stroke
        Write(0.7f, 1, Bow(72, 30, 9, -1).Prepend(new(81, 30)).Append(new(81, 48)).Append(new(81, 30)).ToArray());
        Write(0.9f, 1.2f, Bow(103, 30, 9, 1).Prepend(new(94, 30)).Prepend(new(94, 58)).Append(new(94, 48)).ToArray());
        Write(1.1f, 1.4f, Bow(134, 30, 9, 1).Prepend(new(125, 30)).Prepend(new(125, 58)).Append(new(125, 48)).ToArray());
        Write(1.3f, 1.6f, Bow(159.5f, 30, 4.5f, -1).Prepend(new(167, 30)).Concat(Bow(163, 39, 4.5f, 1)).Append(new(155.5f, 48)).ToArray());
        dot = new Control { Position = Put(178, 47) };
        dot.AddChild(new Polygon2D { Color = new Color("22c55e"), Antialiased = true, Polygon = Enumerable.Range(0, 40).Select(i => Vector2.FromAngle(i * Mathf.Tau / 40) * 20).ToArray() });
        pages[1].AddChild(dot);
        Say(1, "presents", 30, 160, Wheat with { A = 0.6f });

        // The icon of the game: a labyrinth draws itself round the golden book, by candlelight
        glow = new TextureRect
        {
            Texture = new GradientTexture2D { Width = 512, Height = 512, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f), Gradient = new Gradient { Colors = new[] { new Color(1, 0.5f, 0.16f, 0.34f), new Color(1, 0.42f, 0.1f, 0.1f), new Color(1, 0.4f, 0.1f, 0) }, Offsets = new[] { 0, 0.45f, 1 } } },
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Position = new Vector2(-800, -680), Size = new Vector2(1600, 1200)
        };
        pages[2].AddChild(glow);
        Vector2 Icon(float px, float py) => (new Vector2(px, py) - new Vector2(32, 32)) * 5.5f + new Vector2(0, -110);
        void Wall(float from, float to, params Vector2[] points) => Stroke(2, points.Select(p => Icon(p.X, p.Y)).ToArray(), 20, new Color("8a5e38"), from, to);
        Wall(0.1f, 1.1f, new(12, 24), new(12, 12), new(52, 12), new(52, 52), new(12, 52), new(12, 34));
        Wall(0.5f, 0.7f, new(22, 12), new(22, 22));
        Wall(0.8f, 1, new(42, 52), new(42, 42));
        foreach (int side in new[] { -1, 1 })
        {
            var edge = Curve(new(32, 26), new(32 + 3 * side, 23.4f), new(32 + 7 * side, 23), new(32 + 11 * side, 23)).Concat(Curve(new(32 + 11 * side, 40), new(32 + 7 * side, 40), new(32 + 3 * side, 40.4f), new(32, 43)));
            pages[2].AddChild(new Polygon2D { Color = side < 0 ? Gold : Gold.Lightened(0.12f), Antialiased = true, Polygon = edge.Select(p => Icon(p.X + 0.5f * side, p.Y)).ToArray() });
        }
        title = Say(2, "Labryothek", 130, 130, Wheat);
        cover.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(cover);
    }

    private static IEnumerable<Vector2> Curve(Vector2 a, Vector2 b, Vector2 c, Vector2 d) => Enumerable.Range(0, 17).Select(i => a.BezierInterpolate(b, c, d, i / 16f));

    private void Stroke(int on, Vector2[] points, float width, Color color, float from, float to)
    {
        points = points.Where((p, i) => i == 0 || p.DistanceTo(points[i - 1]) > 0.01f).ToArray();
        var line = new Line2D { Width = width, DefaultColor = color, JointMode = Line2D.LineJointMode.Round, BeginCapMode = Line2D.LineCapMode.Round, EndCapMode = Line2D.LineCapMode.Round, RoundPrecision = 16, Antialiased = true };
        pages[on].AddChild(line);
        strokes.Add((line, points, on, from, to));
    }

    private Label Say(int on, string text, int size, float height, Color color)
    {
        var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Position = new Vector2(-700, height - 100), Size = new Vector2(1400, 200), PivotOffset = new Vector2(700, 100) };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        pages[on].AddChild(label);
        return label;
    }

    /// <summary>
    /// The first part of a line, as long as this share of the whole.
    /// </summary>
    public static Vector2[] Part(Vector2[] points, float share)
    {
        float left = share * points.Zip(points.Skip(1), (a, b) => a.DistanceTo(b)).Sum();
        var part = new List<Vector2> { points[0] };
        for (int i = 1; i < points.Length && left > 0; i++)
        {
            float far = points[i - 1].DistanceTo(points[i]);
            part.Add(far <= left ? points[i] : points[i - 1].Lerp(points[i], left / far));
            left -= far;
        }
        return share <= 0 ? Array.Empty<Vector2>() : part.ToArray();
    }

    public override void _Process(double delta)
    {
        float was = age;
        lastPicture = Time.GetTicksMsec();
        age += Math.Min((float)delta, 0.05f); // whatever holds it up: it goes on where it was
        smooth = loading() || delta > 0.05 ? 0 : smooth + 1;
        float end = Seconds[page];
        bool last = page == pages.Length - 1;
        ready = loading() ? 0 : ready + delta;
        if (page == 0 && smooth < 20 && ready < 4 || loading()) // a slow PC may never run smoothly
            age = Math.Min(age, end - Fade);
        if (last && !leaving && age >= end - Fade)
            leaving = true;
        if (age >= end)
        {
            pages[page].Visible = false;
            if (last) // straight into the menu behind it
            {
                Modulate = Colors.White with { A = 1 - (age - end) / Fade };
                if (age >= end + Fade)
                    QueueFree();
                return;
            }
            (page, age, was) = (page + 1, 0, -1);
        }
        pages[page].Visible = true;
        cover.Color = Dark with { A = 1 - Mathf.SmoothStep(0, Fade, age) * (1 - Mathf.SmoothStep(Seconds[page] - Fade, Seconds[page], age)) };
        if (page > 0)
            pages[page].Scale = Vector2.One * (1 + 0.012f * age); // slowly closer
        foreach (var (line, points, on, from, to) in strokes)
            if (on == page && was < to)
                line.Points = Part(points, Mathf.SmoothStep(from, to, age));
        if (page == 1)
        {
            float pop = Mathf.Clamp((age - 1.6f) / 0.3f, 0, 1);
            dot.Scale = Vector2.One * (pop <= 0 ? 0.001f : 1 + 2.7f * Mathf.Pow(pop - 1, 3) + 1.7f * Mathf.Pow(pop - 1, 2)); // a little too large first
            if (was < 1.6f && age >= 1.6f)
                Play("menu_click");
        }
        if (page == 2)
        {
            if (was < 0.15f && age >= 0.15f)
                Play("torch_light");
            glow.Modulate = Colors.White with { A = 0.86f + 0.09f * Mathf.Sin(age * 9) + 0.05f * Mathf.Sin(age * 23) };
            title.Modulate = Colors.White with { A = Mathf.SmoothStep(0.5f, 1.3f, age) };
        }
    }

    private void Play(string name)
    {
        sound.Stream = Sounds.Get(name);
        sound.Play();
    }

    public override void _Input(InputEvent input)
    {
        if (leaving)
            return;
        // Not what was pressed while everything stood still
        if (age > Fade && smooth >= 20 && Time.GetTicksMsec() - lastPicture < 100 && input is InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventJoypadButton { Pressed: true })
            age = Math.Max(age, Seconds[page] - Fade);
        GetViewport().SetInputAsHandled(); // nothing for the menu behind it
    }
}
