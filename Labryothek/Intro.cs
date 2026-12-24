using Godot;

namespace Labryothek;

/// <summary>
/// The logos when the game starts: Godot, YF Apps, Labryothek. The first maze is made behind the first one, on which nothing moves: it stays until
/// everything is there and runs smoothly, so the others are never held up. Any key goes on to the next.
/// </summary>
public partial class Intro : ColorRect
{
    private const float Fade = 0.45f;
    private static readonly float[] Seconds = { 2.4f, 3.8f, 4.2f };
    private static readonly Color Dark = new("0d0906"), Wheat = new("f3e2b8");

    private readonly Control[] pages = new Control[3];
    private readonly List<(Line2D line, Vector2[] points, int page, float from, float to)> strokes = new();
    private readonly AudioStreamPlayer sound = new() { Bus = Sounds.Effects };
    private readonly Func<bool> loading;
    private readonly ColorRect cover = new() { Color = Dark, MouseFilter = MouseFilterEnum.Ignore }; // fades the logos: each stroke on its own would shine through the next
    private const float Pace = 1.4f; // of the writing of YF Apps, as in its sound (make_room_sounds.py)
    private const float Found = 2.6f; // when the thread is through the labyrinth
    private Control dot = null!, goal = null!;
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
        Say(0, "Made with", 30, -150, Wheat with { A = 0.6f });
        pages[0].AddChild(new TextureRect { Texture = Smooth(logo), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, TextureFilter = TextureFilterEnum.LinearWithMipmaps, Position = new Vector2(-280, -90), Size = new Vector2(560, 560 * 69 / 187f) });

        // The strokes of Sculpting/yf-apps-logo.svg, written one after the other
        var white = new Color("f0efea");
        Vector2 Put(float px, float py) => (new Vector2(px, py) - new Vector2(97, 37)) * 5;
        void Write(float from, float to, params Vector2[] points) => Stroke(1, points.Select(p => Put(p.X, p.Y)).ToArray(), 30, white, from * Pace, to * Pace);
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
        dot = Dot(1, Put(178, 47), 20, new Color("22c55e"));
        Say(1, "presents", 30, 160, Wheat with { A = 0.6f });

        // The logo of the game (Sculpting/labryothek-logo.svg): the letters are corridors that all hang together, and a golden thread finds the way through.
        // First every wall, then the floor over it: so the corridors are open where they meet
        const float Size = 27, Gap = 1.9f, C = 0.95f, Low = 4.6f, Tall = 7; // a unit in pixels, between two letters, the cut corners, the height of an a and of an L
        var letters = new (float Wide, Vector2[][] Lines)[]
        {
            (2.6f, new[] { new Vector2[] { new(0, -Tall), new(0, -C), new(C, 0), new(2.6f, 0) } }), // L
            (3, new[] { new Vector2[] { new(3, 0), new(3, -Low), new(C, -Low), new(0, C - Low), new(0, -C), new(C, 0), new(3, 0) } }), // a
            (3, new[] { new Vector2[] { new(0, -Tall), new(0, 0), new(3 - C, 0), new(3, -C), new(3, C - Low), new(3 - C, -Low), new(0, -Low) } }), // b
            (2.1f, new[] { new Vector2[] { new(0, 0), new(0, -Low), new(2.1f - C, -Low), new(2.1f, C - Low) } }), // r
            (3, new[] { new Vector2[] { new(0, -Low), new(0, -C), new(C, 0), new(3, 0) }, new Vector2[] { new(3, -Low), new(3, 2.3f - C), new(3 - C, 2.3f), new(0.3f, 2.3f) } }), // y
            (3.4f, new[] { new Vector2[] { new(C, 0), new(0, -C), new(0, C - Low), new(C, -Low), new(3.4f - C, -Low), new(3.4f, C - Low), new(3.4f, -C), new(3.4f - C, 0) } }), // o
            (2.3f, new[] { new Vector2[] { new(0.7f, 0.5f - Tall), new(0.7f, -C), new(0.7f + C, 0) }, new Vector2[] { new(0, -Low), new(2.3f, -Low) } }), // t
            (3, new[] { new Vector2[] { new(0, -Tall), new(0, 0) }, new Vector2[] { new(0, -Low), new(3 - C, -Low), new(3, C - Low), new(3, 0) } }), // h
            (3, new[] { new Vector2[] { new(0, -Low / 2), new(3, -Low / 2), new(3, C - Low), new(3 - C, -Low), new(C, -Low), new(0, C - Low), new(0, -C), new(C, 0) } }), // e
            (2.8f, new[] { new Vector2[] { new(0, -Tall), new(0, -C), new(-C, 0) }, new Vector2[] { new(2.8f, -Low), new(0.7f, -Low / 2), new(2.8f, 0) }, new Vector2[] { new(0, -Low / 2), new(0.7f, -Low / 2) } }), // k
        };
        float[] starts = letters.Select((_, i) => letters.Take(i).Sum(l => l.Wide + Gap)).ToArray();
        float o = starts[5], k = starts[9];
        Vector2 Place(Vector2 p) => (p - new Vector2((k + 2.8f) / 2, -2.35f)) * Size;
        foreach (var (wide, color) in new[] { (1.56f, Wheat), (1, Dark) })
        {
            void Corridor(float from, float to, IEnumerable<Vector2> points) => Stroke(2, points.Select(Place).ToArray(), wide * Size, color, from, to);
            Corridor(0.1f, 1, new Vector2[] { new(C, 0), new(k - C, 0) });
            for (int i = 0; i < letters.Length; i++)
                foreach (var way in letters[i].Lines)
                    Corridor(0.1f + 0.08f * i, 0.65f + 0.08f * i, way.Select(p => p + new Vector2(starts[i], 0)));
        }
        Stroke(2, new[] { new Vector2(o + 1.7f, -0.64f), new Vector2(o + 1.7f, 0.64f) }.Select(Place).ToArray(), 0.28f * Size, Wheat, 1, 1.2f); // no short cut below the o
        Stroke(2, letters[0].Lines[0].Take(3).Concat(letters[5].Lines[0].Select(p => p + new Vector2(o, 0))).Append(new(k - C, 0)).Append(new(k, -C)).Append(new(k, -Tall)).Select(Place).ToArray(), 0.27f * Size, new Color("e8b04a"), 1.3f, Found);
        goal = Dot(2, Place(new(k, -Tall)), 0.4f * Size, new Color("e8b04a"));
        cover.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(cover);
    }

    private static ImageTexture Smooth(Image picture)
    {
        picture.GenerateMipmaps();
        return ImageTexture.CreateFromImage(picture);
    }

    private static IEnumerable<Vector2> Curve(Vector2 a, Vector2 b, Vector2 c, Vector2 d) => Enumerable.Range(0, 17).Select(i => a.BezierInterpolate(b, c, d, i / 16f));

    private void Stroke(int on, Vector2[] points, float width, Color color, float from, float to)
    {
        points = points.Where((p, i) => i == 0 || p.DistanceTo(points[i - 1]) > 0.01f).ToArray();
        var line = new Line2D { Width = width, DefaultColor = color, JointMode = Line2D.LineJointMode.Round, BeginCapMode = Line2D.LineCapMode.Round, EndCapMode = Line2D.LineCapMode.Round, RoundPrecision = 16, Antialiased = true };
        pages[on].AddChild(line);
        strokes.Add((line, points, on, from, to));
    }

    private Control Dot(int on, Vector2 at, float radius, Color color)
    {
        var dot = new Control { Position = at };
        dot.AddChild(new Polygon2D { Color = color, Antialiased = true, Polygon = Enumerable.Range(0, 40).Select(i => Vector2.FromAngle(i * Mathf.Tau / 40) * radius).ToArray() });
        pages[on].AddChild(dot);
        return dot;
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
            if (page == 1)
                sound.Stop();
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
            if (was < 0)
                Play("logo_writing");
            Pop(dot, 1.6f * Pace);
        }
        if (page == 2)
        {
            if (was < Found && age >= Found)
                Play("torch_light");
            Pop(goal, Found);
        }
    }

    /// <summary>
    /// It appears at this time, a little too large first.
    /// </summary>
    private void Pop(Control dot, float when)
    {
        float pop = Mathf.Clamp((age - when) / 0.3f, 0, 1);
        dot.Scale = Vector2.One * (pop <= 0 ? 0.001f : 1 + 2.7f * Mathf.Pow(pop - 1, 3) + 1.7f * Mathf.Pow(pop - 1, 2));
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
