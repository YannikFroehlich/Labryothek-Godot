using Godot;

namespace Labryothek;

/// <summary>
/// The controls on the glass: a joystick on the left and a button for each action. Every other finger turns the view, one on a button as well.
/// </summary>
public partial class Touch : Control
{
    public const float Turning = 0.004f; // radians per unit: across half the screen one has turned round
    private const float Ring = 260;      // the joystick, before the player's own size

    // From which corner, how far from there, how large. What the right thumb needs most lies closest to it; the left one leans while it does not walk
    private static readonly (string action, Vector2 corner, Vector2 from, float size)[] Places =
    {
        ("hide", new(1, 1), new(-135, -150), 148), ("sprint", new(1, 1), new(-305, -115), 120), ("sneak", new(1, 1), new(-110, -325), 120), ("hint", new(1, 1), new(-280, -275), 96), ("sign", new(1, 1), new(-425, -235), 96),
        ("lean_left", new(0, 1), new(90, -490), 104), ("lean_right", new(0, 1), new(220, -490), 104), ("pause", new(1, 0), new(-310, 76), 88)
    };
    private static readonly Vector2 Thumb = new(225, -215); // where the joystick waits for it

    // Thick round strokes on 100 x 100
    private const string Leaning = "<circle cx='31' cy='17' r='4'/><path d='M38 33 L58 60 L54 90 M58 60 L76 88 M40 36 L45 58 M20 42 L8 53 L20 64'/>";
    private const string Hand = "<path d='M42 14 L42 58 M56 42 L56 58 M69 46 L69 60 M82 52 L82 64 M20 54 L38 76'/><path fill='#fff' d='M42 58 L82 62 Q82 88 62 88 L54 88 Q44 88 38 76 Z'/>";
    private static readonly Dictionary<string, string> Drawings = new()
    {
        ["hide"] = Hand,
        ["sprint"] = "<circle cx='64' cy='14' r='4'/><path d='M57 31 L44 57 L62 68 L55 90 M44 57 L33 75 L11 75 M56 34 L71 48 L86 39 M56 34 L36 35 L25 50'/>",
        ["sneak"] = "<path d='M34 10 L48 22 L62 10'/><circle cx='70' cy='41' r='4'/><path d='M59 53 L32 60 L60 71 L55 91 M32 60 L32 78 L12 91 M58 54 L70 69 L87 65'/>",
        ["hint"] = "<path d='M18 88 L18 56 L64 56 L64 16 M44 34 L64 14 L84 34'/>",
        ["sign"] = "<path d='M50 90 C32 66 22 54 22 38 A28 28 0 0 1 78 38 C78 54 68 66 50 90 Z'/><circle cx='50' cy='38' r='5'/>",
        ["ghost"] = "<path d='M50 12 L92 86 L8 86 Z M50 40 L50 60 M50 72 L50 73'/>", // only a sign for the partner
        ["pause"] = "<path stroke-width='14' d='M34 24 L34 76 M66 24 L66 76'/>",
        ["lean_left"] = Leaning,
        ["lean_right"] = $"<g transform='matrix(-1 0 0 1 100 0)'>{Leaning}</g>",
        // Only for the tutorial
        ["walk"] = "<circle cx='50' cy='50' r='43' stroke-width='5'/><circle cx='50' cy='36' r='9' stroke-width='18'/>",
        ["look"] = $"<path d='M18 26 L5 40 L18 54 M82 26 L95 40 L82 54'/><g transform='translate(19 16) scale(0.68)' stroke-width='12'>{Hand}</g>"
    };
    private static readonly Dictionary<string, ImageTexture> Pictures = new();

    private static readonly Color Bone = Skin.Tint("key"), Plate = Skin.Tint("touch"), Idle = new(1, 1, 1, 0.45f);
    private static readonly Color Lit = Skin.Tint("key_lit") is var lit ? new(1.25f * lit.R / Math.Max(0.1f, Bone.R), 1.25f * lit.G / Math.Max(0.1f, Bone.G), 1.25f * lit.B / Math.Max(0.1f, Bone.B)) : default; // the sign gets this colour

    private readonly Dictionary<string, Control> buttons = Places.ToDictionary(p => p.action, p => Icon(p.action, p.size));
    private readonly VirtualJoystick stick = new() { JoystickMode = VirtualJoystick.JoystickModeEnum.Following, ClampzoneRatio = 0.75f };
    private readonly Dictionary<int, string> fingers = new(); // on which button each of them is; "" = on none
    private float much = 1;

    /// <summary>
    /// A finger moved by that much, and the view shall follow.
    /// </summary>
    public event Action<Vector2>? Turned;

    /// <summary>
    /// How far the buttons stay away from both sides, on top of the rest.
    /// </summary>
    public float Edge { get; set; }

    /// <summary>
    /// What can be done here: a finger on it does it.
    /// </summary>
    public Control? Prompt { get; set; }

    public Touch()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (var button in buttons.Values)
            AddChild(button);
        foreach (string state in new[] { "normal", "pressed" })
        {
            stick.AddThemeStyleboxOverride($"{state}_joystick", Round(Plate with { A = 0.35f }));
            stick.AddThemeStyleboxOverride($"{state}_tip", Round(Bone with { A = state == "pressed" ? 0.9f : 0.6f }));
        }
        AddChild(stick);
        Resized += Arrange;
    }

    private static StyleBoxFlat Round(Color fill)
    {
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = Skin.Tint("map_edge"), CornerDetail = 20 };
        box.SetBorderWidthAll(3);
        box.SetCornerRadiusAll(999);
        return box;
    }

    public static ImageTexture Drawn(string action)
    {
        if (Pictures.TryGetValue(action, out var drawn))
            return drawn;
        var image = new Image();
        image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'><g fill='none' stroke='#fff' stroke-width='9' stroke-linecap='round' stroke-linejoin='round'>{Drawings[action]}</g></svg>", 1.5f);
        image.GenerateMipmaps(); // drawn smaller than it is
        return Pictures[action] = ImageTexture.CreateFromImage(image);
    }

    /// <summary>
    /// A button as it lies on the glass, also for the texts that speak of it.
    /// </summary>
    public static Control Icon(string action, float size)
    {
        var plate = new Panel { CustomMinimumSize = new Vector2(size, size), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        plate.AddThemeStyleboxOverride("panel", Round(Plate with { A = 0.6f }));
        plate.AddChild(new TextureRect
        {
            Texture = Drawn(action), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, TextureFilter = TextureFilterEnum.LinearWithMipmaps, SelfModulate = Bone, MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.2f, AnchorTop = 0.2f, AnchorRight = 0.8f, AnchorBottom = 0.8f
        });
        return plate;
    }

    /// <param name="size">1 = as drawn above.</param>
    /// <param name="seen">0 to 1.</param>
    public void Arrange(float size, float seen)
    {
        (much, Modulate) = (size, Colors.White with { A = seen });
        (stick.ActionLeft, stick.ActionRight, stick.ActionUp, stick.ActionDown) = ("left", "right", "forward", "back"); // now they exist
        Arrange();
    }

    private void Arrange()
    {
        foreach (var (action, corner, from, size) in Places)
        {
            var button = buttons[action];
            button.CustomMinimumSize = button.Size = Vector2.One * size * much;
            button.Position = corner * Size + from * (corner.Y > 0 ? much : 1) + new Vector2(Edge * (1 - 2 * corner.X), 0) - button.Size / 2; // at the top the map does not grow, either
        }
        var zone = new Vector2(Size.X * 0.36f, 420 * much);
        (stick.JoystickSize, stick.TipSize) = (Ring * much, Ring * 0.42f * much);
        (stick.Position, stick.Size) = (new Vector2(0, Size.Y - zone.Y), zone);
        stick.InitialOffsetRatio = (Thumb * much + new Vector2(Edge, zone.Y)) / zone;
    }

    /// <summary>
    /// Every frame: what is switched on, or can be done now. A button under a finger glows anyway.
    /// </summary>
    public void Glow(params (string action, bool on)[] now)
    {
        foreach (var (action, button) in buttons)
            button.Modulate = fingers.ContainsValue(action) || now.Any(n => n.on && n.action == action) ? Lit : action == "hide" ? Idle : Colors.White;
    }

    /// <summary>
    /// Whether that button is there at all.
    /// </summary>
    public void Offer(string action, bool there) => buttons[action].Visible = there;

    /// <summary>
    /// Where the button lies, "walk" = the joystick; for the check.
    /// </summary>
    public Vector2 Middle(string action) => action == "walk" ? new Vector2(Edge, Size.Y) + Thumb * much : buttons[action].GetGlobalRect().GetCenter();

    private string At(Vector2 place) => Prompt is { Visible: true } && Prompt.GetGlobalRect().HasPoint(place) ? "hide"
        : buttons.Where(b => b.Value.Visible && b.Value.GetRect().GetCenter().DistanceTo(place) < b.Value.Size.X * 0.6f).Select(b => b.Key).FirstOrDefault("");

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventScreenTouch { Pressed: true } down)
            Press(fingers[down.Index] = At(down.Position), true);
        else if (input is InputEventScreenTouch up && fingers.Remove(up.Index, out string? action))
            Press(action, false);
        else if (input is InputEventScreenDrag drag && fingers.ContainsKey(drag.Index))
            Turned?.Invoke(drag.Relative);
    }

    private static void Press(string action, bool pressed)
    {
        if (action != "")
            Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = pressed });
    }

    public override void _Notification(int what)
    {
        if (what != NotificationVisibilityChanged || IsVisibleInTree())
            return;
        // A menu opened, and nobody hears any more when the fingers go
        foreach (string action in fingers.Values)
            Press(action, false);
        fingers.Clear();
        stick.Notification((int)NotificationResized); // lets go, too
    }
}
