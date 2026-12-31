using Godot;

namespace Labryothek;

/// <summary>
/// What the player can do and with which key, mouse button or controller button. Lives in Godot's input map; what was
/// changed is saved with the options, as readable text ("key W", "mouse Right", "button A", "axis TriggerRight").
/// </summary>
public static class Controls
{
    public static readonly (string action, string title, string key, string pad)[] Actions =
    {
        ("forward", "Walk forward", "key W", ""), ("back", "Walk back", "key S", ""), ("left", "Step left", "key A", ""), ("right", "Step right", "key D", ""),
        ("sprint", "Sprint", "key Shift", "axis TriggerRight"), ("sneak", "Sneak", "key Ctrl", "axis TriggerLeft"),
        ("lean_left", "Lean left", "key Q", "button LeftShoulder"), ("lean_right", "Lean right", "key E", "button RightShoulder"),
        ("hide", "Use doors, wardrobes", "key F", "button X"), ("hint", "Show the way", "key H", "button Y"), ("sign", "Sign for your partner", "key T", "button DpadUp"), ("pause", "Pause", "key P", "button Start"),
        ("new_maze", "New maze", "key N", ""), ("graphics", "Switch graphics", "key G", ""), ("fullscreen", "Fullscreen", "key F11", "")
    };

    /// <summary>
    /// These are on a stick of the controller and cannot be put on a button there.
    /// </summary>
    public static readonly string[] Walking = { "forward", "back", "left", "right" };
    private static readonly string[] Looking = { "look_up", "look_down", "look_left", "look_right" };

    /// <summary>
    /// The player used the controller last: the help shows its buttons.
    /// </summary>
    public static bool UsingPad { get; private set; }

    /// <summary>
    /// The player touched the glass last: the buttons lie there. On a phone or tablet from the start.
    /// </summary>
    public static bool Touching { get; private set; } = OS.HasFeature("mobile");

    /// <summary>
    /// Whether the event being handled is a new press. A trigger sends many events on its way down, only one is the press.
    /// </summary>
    public static bool Fresh { get; private set; }

    private static readonly HashSet<JoyAxis> down = new();

    /// <summary>
    /// Sets up everything as saved. Again after every change.
    /// </summary>
    public static void Apply(Options options)
    {
        foreach (string action in Actions.Select(a => a.action).Concat(Looking))
        {
            if (InputMap.HasAction(action))
                InputMap.ActionEraseEvents(action);
            else
                InputMap.AddAction(action);
            bool stick = Walking.Contains(action) || Looking.Contains(action);
            InputMap.ActionSetDeadzone(action, stick ? options["deadzone"] : 0.5f);
        }
        foreach (var (action, _, _, _) in Actions)
            foreach (bool pad in new[] { false, true })
                if (Parse(Bound(options, action, pad)) is { } input)
                    InputMap.ActionAddEvent(action, input);

        bool swap = options["swapsticks"] > 0;
        void Stick(string action, bool right, bool vertical, float value) => InputMap.ActionAddEvent(action, new InputEventJoypadMotion
        {
            Device = -1, AxisValue = value, Axis = right ? vertical ? JoyAxis.RightY : JoyAxis.RightX : vertical ? JoyAxis.LeftY : JoyAxis.LeftX
        });
        foreach (var (names, right) in new[] { (Walking, swap), (Looking, !swap) }) // up, down, left, right
        {
            Stick(names[0], right, true, -1);
            Stick(names[1], right, true, 1);
            Stick(names[2], right, false, -1);
            Stick(names[3], right, false, 1);
        }

        // Menus: A picks (B = back, see Main)
        var pick = new InputEventJoypadButton { Device = -1, ButtonIndex = JoyButton.A };
        if (!InputMap.ActionHasEvent("ui_accept", pick))
            InputMap.ActionAddEvent("ui_accept", pick);
    }

    /// <summary>
    /// Looks at every event before anyone else does.
    /// </summary>
    public static void Track(InputEvent input)
    {
        if (input is InputEventJoypadMotion motion)
        {
            bool pushed = Mathf.Abs(motion.AxisValue) >= 0.5f;
            Fresh = pushed ? down.Add(motion.Axis) : down.Remove(motion.Axis) && false;
            if (pushed)
                (UsingPad, Touching) = (true, false);
            return;
        }
        Fresh = input.IsPressed() && !input.IsEcho();
        if (input is InputEventJoypadButton)
            (UsingPad, Touching) = (true, false);
        else if (input is InputEventScreenTouch)
            (UsingPad, Touching) = (false, true);
        else if (input.Device != InputEvent.DeviceIdEmulation && input is InputEventKey { PhysicalKeycode: not Key.Back } or InputEventMouseButton or InputEventMouseMotion { Relative: not { X: 0, Y: 0 } }) // Godot makes a mouse of the first finger
            (UsingPad, Touching) = (false, false);
    }

    private static string Section(bool pad) => pad ? "pad" : "keys";

    private static string Bound(Options options, string action, bool pad)
    {
        var (_, _, key, button) = Actions.First(a => a.action == action);
        return options.Text(Section(pad), action) ?? (pad ? button : key);
    }

    /// <summary>
    /// Puts an action on what was pressed. If another action was there, the two swap places.
    /// </summary>
    /// <returns>Whether that can be used at all.</returns>
    public static bool Bind(Options options, string action, bool pad, InputEvent input)
    {
        string? pressed = input switch
        {
            InputEventKey key when !pad => $"key {(key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode)}",
            InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right or MouseButton.Middle or MouseButton.Xbutton1 or MouseButton.Xbutton2 } mouse when !pad => $"mouse {mouse.ButtonIndex}",
            InputEventJoypadButton button when pad => $"button {button.ButtonIndex}",
            InputEventJoypadMotion { Axis: JoyAxis.TriggerLeft or JoyAxis.TriggerRight } motion when pad => $"axis {motion.Axis}",
            _ => null
        };
        if (pressed == null || Parse(pressed) == null)
            return false;
        string before = Bound(options, action, pad);
        foreach (var (other, _, _, _) in Actions)
            if (other != action && Bound(options, other, pad) == pressed)
                options.SetText(Section(pad), other, before);
        options.SetText(Section(pad), action, pressed);
        Apply(options);
        return true;
    }

    public static void Reset(Options options, bool pad)
    {
        foreach (var (action, _, _, _) in Actions)
            options.SetText(Section(pad), action, null);
        Apply(options);
    }

    private static InputEvent? Parse(string text) // also from a file edited by hand
    {
        var parts = text.Split(' ');
        if (parts.Length != 2)
            return null;
        return parts[0] switch
        {
            "key" when Enum.TryParse(parts[1], out Key key) && key != Key.None => new InputEventKey { Device = -1, PhysicalKeycode = key },
            "mouse" when Enum.TryParse(parts[1], out MouseButton button) => new InputEventMouseButton { Device = -1, ButtonIndex = button },
            "button" when Enum.TryParse(parts[1], out JoyButton button) => new InputEventJoypadButton { Device = -1, ButtonIndex = button },
            "axis" when Enum.TryParse(parts[1], out JoyAxis axis) => new InputEventJoypadMotion { Device = -1, Axis = axis, AxisValue = 1 },
            _ => null
        };
    }

    /// <summary>
    /// What the player reads, e.g. "W" (as printed on their keyboard), "Right mouse", "RT"; "-" = nothing.
    /// </summary>
    public static string Name(Options options, string action, bool pad) => Parse(Bound(options, action, pad)) switch
    {
        InputEventKey key => OS.GetKeycodeString(OS.HasFeature("mobile") ? key.PhysicalKeycode : DisplayServer.KeyboardGetKeycodeFromPhysical(key.PhysicalKeycode)) is { Length: > 0 } name ? name : $"{key.PhysicalKeycode}",
        InputEventMouseButton mouse => mouse.ButtonIndex switch { MouseButton.Xbutton1 => "Mouse 4", MouseButton.Xbutton2 => "Mouse 5", var button => $"{button} mouse" },
        InputEventJoypadButton button => Label(button.ButtonIndex),
        InputEventJoypadMotion motion => (motion.Axis == JoyAxis.TriggerLeft, Sony) switch { (true, false) => "LT", (false, false) => "RT", (true, true) => "L2", _ => "R2" },
        _ => "-"
    };

    /// <summary>
    /// What is printed on a button of the controller that is connected.
    /// </summary>
    public static string Label(JoyButton button) => button switch
    {
        JoyButton.A when Sony => "X", JoyButton.B when Sony => "O", JoyButton.X when Sony => "Square", JoyButton.Y when Sony => "Triangle",
        JoyButton.LeftShoulder => Sony ? "L1" : "LB", JoyButton.RightShoulder => Sony ? "R1" : "RB", JoyButton.LeftStick => "Left stick", JoyButton.RightStick => "Right stick",
        JoyButton.DpadUp => "D-pad up", JoyButton.DpadDown => "D-pad down", JoyButton.DpadLeft => "D-pad left", JoyButton.DpadRight => "D-pad right",
        var other => $"{other}"
    };

    private static bool Sony => Input.GetConnectedJoypads() is { Count: > 0 } all && Input.GetJoyName(all[0]) is var name && new[] { "PS4", "PS5", "PlayStation", "DualShock", "DualSense", "Sony" }.Any(n => name.Contains(n, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The same for the device in use; on the glass the button that lies there (see <see cref="KeyCaps"/>).
    /// </summary>
    public static string Name(Options options, string action) => Touching ? $"Touch {action}" : Name(options, action, UsingPad);

    /// <summary>
    /// The help on the screen, for the device in use.
    /// </summary>
    public static (string[] keys, string text)[] Help(Options options, bool together = false)
    {
        string Of(string action) => Name(options, action);
        var walk = Touching ? new[] { "Touch walk" } : UsingPad ? new[] { options["swapsticks"] > 0 ? "Right stick" : "Left stick" } : new[] { "forward", "left", "back", "right" }.Select(Of).ToArray();
        return new[] { (walk, "Walk"), (new[] { Of("sprint") }, "Sprint"), (new[] { Of("sneak") }, "Sneak"), (new[] { Of("lean_left"), Of("lean_right") }, "Lean"),
            (new[] { Of("hide") }, "Use doors and wardrobes"), (new[] { Of("hint") }, "Show the way"), (new[] { Of("sign") }, "Sign for your partner"), (new[] { UsingPad ? Of("pause") : "Esc" }, "Menu") }.Where(line => together || line.Item2 != "Sign for your partner").ToArray();
    }
}
