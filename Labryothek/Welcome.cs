using Godot;

namespace Labryothek;

/// <summary>
/// The first start: four short pages, a candle is lit for each, then the way into the tutorial. The corridor beside them shows at once what a setting does.
/// </summary>
public partial class Menu
{
    public event Action? Learn;

    /// <summary>
    /// The game being played is the tutorial.
    /// </summary>
    public bool Learning { get; set; }

    public const int WelcomePages = 5;
    private int welcome; // the page

    public bool Welcomed
    {
        get => options.Text("options", "welcomed") != null;
        set => options.SetText("options", "welcomed", value ? "yes" : null);
    }

    public void ShowWelcome(int page)
    {
        welcome = page;
        Open(Page.Welcome);
        view.Modulate = Colors.Transparent;
        var show = view.CreateTween();
        float left = view.OffsetLeft;
        show.TweenProperty(view, "modulate", Colors.White, 0.4);
        show.Parallel().TweenProperty(view, "offset_left", left, 0.4).From(left + 40).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    private void Welcome()
    {
        bool last = welcome == WelcomePages - 1;
        Text(welcome switch { 0 => "Labryothek", 1 => "Brightness", 2 => "Graphics", 3 => "Audio", _ => "First time here?" }, welcome == 0 ? 96 : 72, Wheat);
        if (welcome == 0)
            Text("Find the golden book in the dark maze", 28, Frame);
        Gap(24);
        switch (welcome)
        {
            case 0:
                Language();
                break;
            case 1:
                GammaTest();
                break;
            case 2:
                Choice("Preset", Presets, options.Preset, value => options.Preset = value);
                if (Finger == 0)
                    Choice("Window", "fullscreen", new[] { "Window", "Borderless", "Fullscreen" });
                Gap(4);
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 16);
                column.AddChild(row);
                into = row;
                Label speed = Text("", 28, Wheat), verdict = Text("", 28, Wheat);
                into = column;
                void Measure()
                {
                    double fps = Engine.GetFramesPerSecond();
                    bool good = fps >= (Engine.MaxFps is > 0 and < 60 ? Engine.MaxFps : 60) * 0.83;
                    (speed.Text, verdict.Text) = ($"{fps:0} FPS", good ? "Runs smoothly" : options.Preset == 0 ? "" : "Choose a lower preset");
                    foreach (var label in new[] { speed, verdict })
                        label.AddThemeColorOverride("font_color", new Color(good ? "a9cf6b" : "ff9a6a"));
                }
                var clock = new Godot.Timer { WaitTime = 0.5, Autostart = true };
                clock.Timeout += Measure;
                row.AddChild(clock); // ends with the page
                Measure();
                break;
            case 3:
                Volumes();
                Gap(4);
                Text("Best with headphones", 28, Frame);
                break;
        }
        Gap(24);
        if (Phone)
        {
            var ways = new HBoxContainer();
            ways.AddThemeConstantOverride("separation", 14);
            column.AddChild(ways);
            into = ways;
        }
        var next = Button(last ? "Play the tutorial" : "Continue", () =>
        {
            if (!last)
            {
                ShowWelcome(welcome + 1);
                return;
            }
            Welcomed = true;
            Learn?.Invoke();
        });
        foreach (string state in new[] { "normal", "hover" })
            next.AddThemeStyleboxOverride(state, Theme.GetStylebox(state == "normal" ? "pressed" : "hover_pressed", "Button"));
        if (last)
            Button("Main menu", () =>
            {
                Welcomed = true;
                Open(Page.Main);
            });
        if (welcome > 0)
            Button("Back", Back);
        into = column;
        if (!Phone)
        {
            Gap(20);
            column.AddChild(new Candles(WelcomePages - 1, welcome + 1));
        }
        next.GrabFocus();
    }

    /// <summary>
    /// How far one is: a candle for each page, the ones so far burn.
    /// </summary>
    private partial class Candles : Control
    {
        private readonly int all, lit;
        private float age;

        public Candles(int all, int lit)
        {
            (this.all, this.lit) = (all, lit);
            (CustomMinimumSize, MouseFilter) = (new Vector2(420, 100), MouseFilterEnum.Ignore);
        }

        public override void _Process(double delta)
        {
            age += (float)delta;
            QueueRedraw();
        }

        public override void _Draw()
        {
            for (int i = 0; i < all; i++)
            {
                float middle = 30 + i * 62, high = 46 - 7 * (i * 5 % 3), top = Size.Y - 6 - high, burns = i >= lit ? 0 : i < lit - 1 ? 1 : Mathf.SmoothStep(0.25f, 0.8f, age);
                float flicker = 1 + 0.07f * Mathf.Sin(age * 9 + i * 2) + 0.05f * Mathf.Sin(age * 23 + i * 5);
                for (int ring = 6; ring > 0 && burns > 0; ring--) // the light around it
                    DrawCircle(new Vector2(middle, top - 14), ring * 6.5f * flicker, new Color(1, 0.6f, 0.2f, 0.045f * burns));
                var wax = new Color("8d7a58").Lerp(new Color("ecdcb4"), burns);
                DrawRect(new Rect2(middle - 8, top, 16, high), wax);
                DrawRect(new Rect2(middle + 3, top, 5, high), wax * new Color(0.78f, 0.74f, 0.7f));
                DrawRect(new Rect2(middle - 15, Size.Y - 6, 30, 5), new Color("a8752c")); // its dish
                DrawLine(new Vector2(middle, top), new Vector2(middle, top - 6), new Color("1d1008"), 2);
                foreach (var (size, color) in new[] { (1f, new Color("f08a24")), (0.58f, new Color("ffe08a")) })
                    if (burns > 0.02f)
                        DrawColoredPolygon(Flame(new Vector2(middle, top - 2), size * burns * flicker, 2.5f * Mathf.Sin(age * 5 + i * 3)), color);
            }
        }

        private static Vector2[] Flame(Vector2 foot, float size, float sway) => Enumerable.Range(0, 24).Select(i =>
        {
            float turn = i / 24f * Mathf.Tau, up = (1 - Mathf.Cos(turn)) / 2; // 0 at the foot, 1 at the tip
            return foot + new Vector2(8 * Mathf.Sin(turn) * (1 - 0.75f * up * up) + sway * up * up, -30 * up) * size;
        }).ToArray();
    }
}
