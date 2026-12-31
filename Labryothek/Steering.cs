using Godot;

namespace Labryothek;

/// <summary>
/// The menu without a mouse or finger: a controller or the arrow keys go from line to line, and a bright frame shows where one is.
/// </summary>
public partial class Menu
{
    private const float FirstRepeat = 0.42f, Repeat = 0.11f, SliderRepeat = 0.05f; // seconds until a held stick goes on
    private const ulong Settled = 220; // ms: a page that has just come takes no button yet, it was meant for the one before

    private readonly Pointer pointer = new();
    private readonly KeyCaps hints = new(22, across: true);
    private readonly Dictionary<Page, string> left = new(); // the button each page was left with
    private readonly HashSet<JoyButton> pads = new(); // of the cross, held down
    private Vector2 stick;
    private Vector2I going;     // where stick or cross point to
    private bool letGo = true;  // since the page came
    private bool keyed;         // the arrow keys were used last
    private float again;
    private ulong opened;       // ms
    private int entering;       // pictures until the first option of a tab gets the focus

    private void CreateSteering()
    {
        AddChild(pointer);
        AddChild(hints);
        hints.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight, margin: 24);
        (hints.GrowHorizontal, hints.GrowVertical) = (GrowDirection.Begin, GrowDirection.Begin);
    }

    /// <summary>
    /// Another page: what is held down was meant for the one before.
    /// </summary>
    private void Arrive()
    {
        going = default;
        (opened, letGo) = (Godot.Time.GetTicksMsec(), Pointing() == default);
        keyed &= Visible;
    }

    private Control? Held => GetViewport().GuiGetFocusOwner() is { } owner && column.IsAncestorOf(owner) ? owner : null;

    /// <param name="pad">Whether the controller was in use before this event.</param>
    private void Steer(InputEvent input, bool pad)
    {
        switch (input)
        {
            case InputEventJoypadMotion motion when motion.Axis is JoyAxis.LeftX or JoyAxis.LeftY:
                stick = motion.Axis == JoyAxis.LeftX ? stick with { X = motion.AxisValue } : stick with { Y = motion.AxisValue };
                break;
            case InputEventJoypadButton { ButtonIndex: JoyButton.DpadUp or JoyButton.DpadDown or JoyButton.DpadLeft or JoyButton.DpadRight } cross:
                if (cross.Pressed)
                    pads.Add(cross.ButtonIndex);
                else
                    pads.Remove(cross.ButtonIndex);
                break;
            case InputEventJoypadButton { ButtonIndex: JoyButton.A, Pressed: true }:
                if (pad && Held != null && Godot.Time.GetTicksMsec() > opened + Settled)
                    return;
                if (Held == null)
                    Move(Vector2I.Down); // it only shows where one is
                GetViewport().SetInputAsHandled();
                return;
            case InputEventKey { Pressed: true } key when Arrow(key) is { } way && !(way.Y == 0 && Held is LineEdit):
                keyed = true;
                Move(way);
                GetViewport().SetInputAsHandled();
                return;
            case InputEventMouseMotion { Relative: not { X: 0, Y: 0 } } or InputEventMouseButton or InputEventScreenTouch:
                keyed = false;
                return;
            default:
                return;
        }
        GetViewport().SetInputAsHandled(); // the engine would go to whatever is nearest
        var to = Pointing();
        if (to == default)
            letGo = true;
        if (to == going || !letGo)
            return;
        (going, again) = (to, FirstRepeat);
        if (to != default && (pad || Held == null)) // the first time it only shows where one is
            Move(to);
    }

    private static Vector2I? Arrow(InputEventKey key) => key.Keycode switch { Key.Up => Vector2I.Up, Key.Down => Vector2I.Down, Key.Left => Vector2I.Left, Key.Right => Vector2I.Right, _ => null };

    /// <summary>
    /// One of four ways, never askew: up and down count unless it clearly goes to the side. A stick that is on its way back does not start anew.
    /// </summary>
    private Vector2I Pointing()
    {
        int Of(JoyButton less, JoyButton more) => (pads.Contains(more) ? 1 : 0) - (pads.Contains(less) ? 1 : 0);
        var cross = new Vector2I(Of(JoyButton.DpadLeft, JoyButton.DpadRight), Of(JoyButton.DpadUp, JoyButton.DpadDown));
        if (cross != default)
            return cross.Y != 0 ? new(0, cross.Y) : cross;
        if (stick.Length() < (going == default ? 0.6f : 0.4f))
            return default;
        return Math.Abs(stick.X) > Math.Abs(stick.Y) * 1.3f ? new(Math.Sign(stick.X), 0) : new(0, Math.Sign(stick.Y));
    }

    private void SteerOn(float dt)
    {
        bool shown = Visible && (Controls.UsingPad || keyed);
        var held = Held;
        if (entering > 0 && --entering == 0 && Controls.UsingPad) // now everything has its place
            Move(Vector2I.Down);
        if (Visible && going != default && (again -= dt) <= 0)
        {
            again = held is Godot.Slider && going.Y == 0 ? SliderRepeat : held?.HasMeta("cycle") == true && going.Y == 0 ? 2.2f * Repeat : Repeat;
            Move(going);
        }
        if (shown && Input.GetJoyAxis(Input.GetConnectedJoypads() is { Count: > 0 } all ? all[0] : 0, JoyAxis.RightY) is var turn && Math.Abs(turn) > 0.25f)
        {
            Node? page = held;
            while (page != null && page != view && page is not ScrollContainer)
                page = page.GetParent();
            var pushed = page as ScrollContainer ?? view;
            pushed.ScrollVertical += Mathf.RoundToInt(turn * 1100 * dt);
        }
        pointer.Show(shown ? held : null, dt);
        ShowHints(held);
    }

    private void ShowHints(Control? held)
    {
        if (!Visible || !Controls.UsingPad || waiting != null)
        {
            hints.Show(Array.Empty<(string[], string)>());
            return;
        }
        var lines = new List<(string[], string)>();
        if (held is Godot.Slider || held?.HasMeta("cycle") == true)
            lines.Add((new[] { "<", ">" }, "Change"));
        else
            lines.Add((new[] { Controls.Label(JoyButton.A) }, "Select"));
        if (Current is Page.Settings or Page.Mods)
            lines.Add((new[] { Controls.Label(JoyButton.LeftShoulder), Controls.Label(JoyButton.RightShoulder) }, "Next tab"));
        if (Current is not (Page.Main or Page.Victory) && !(Current == Page.Welcome && welcome == 0))
            lines.Add((new[] { Controls.Label(JoyButton.B) }, Current is Page.Pause ? "Continue" : "Back"));
        hints.Show(lines.ToArray());
    }

    /// <summary>
    /// Up and down: to the next line, there to what is chosen in it. To the sides: along the line, or it changes the value.
    /// </summary>
    private void Move(Vector2I way)
    {
        var all = column.FindChildren("*", "Control", true, false).Cast<Control>().Where(c => c.FocusMode == FocusModeEnum.All && c.IsVisibleInTree() && c is Godot.Slider or LineEdit or BaseButton { Disabled: false }).ToList();
        if (Held is not { } held)
        {
            all.FirstOrDefault()?.GrabFocus();
            return;
        }
        var at = held.GetGlobalRect();
        if (way.X != 0)
        {
            if (held is Godot.Slider slider)
                slider.Value += way.X * slider.Step;
            else if (held.HasMeta("cycle"))
            {
                var arrow = held.GetParent().GetChildren().OfType<Button>().First(b => (int)b.GetMeta("cycle") == way.X);
                arrow.GrabFocus();
                arrow.EmitSignal(BaseButton.SignalName.Pressed);
            }
            else
                Go(all.Where(c => c.GetGlobalRect() is var to && Math.Abs(to.GetCenter().Y - at.GetCenter().Y) < (to.Size.Y + at.Size.Y) / 4 && (to.GetCenter().X - at.GetCenter().X) * way.X > 1)
                    .MinBy(c => Math.Abs(c.GetGlobalRect().GetCenter().X - at.GetCenter().X)));
            return;
        }
        float Off(Control c) => way.Y > 0 ? c.GetGlobalRect().Position.Y - at.End.Y : at.Position.Y - c.GetGlobalRect().End.Y;
        var beyond = all.Where(c => c != held && Off(c) > -8).ToList();
        if (beyond.Count == 0)
        {
            view.ScrollVertical += way.Y * 120; // there may be more to read
            return;
        }
        float next = beyond.Min(Off);
        var line = beyond.Where(c => Off(c) < next + 24).ToList();
        float Aside(Control c) => c.GetGlobalRect() is var to ? Math.Max(0, Math.Max(to.Position.X - at.GetCenter().X, at.GetCenter().X - to.End.X)) : 0;
        Go(line.FirstOrDefault(c => c is BaseButton { ToggleMode: true, ButtonPressed: true } && c.GetParent() != held.GetParent()) ?? line.MinBy(Aside));
    }

    private void Go(Control? to)
    {
        if (to == null)
            return;
        to.GrabFocus();
        sound.PitchScale = (float)GD.RandRange(0.93, 1.07);
        sound.Play("menu_hover");
    }

    /// <summary>
    /// A frame round what has the focus. It glides there, glows and breathes a little; what is only chosen does not. The line it belongs to is a little lighter.
    /// </summary>
    private partial class Pointer : Control
    {
        private readonly StyleBoxFlat frame = Skin.Box(Colors.Transparent, Colors.White, 4, 10), band = Skin.Box(Colors.White with { A = 0.07f }, Colors.Transparent, 0, 10);
        private Control? on;
        private Rect2 at, line;
        private float age;

        public Pointer()
        {
            SetAnchorsPreset(LayoutPreset.FullRect);
            MouseFilter = MouseFilterEnum.Ignore;
            frame.DrawCenter = false;
            frame.SetBorderWidthAll(4); // also where a mod wants thin edges
        }

        public void Show(Control? target, float dt)
        {
            if (target == null)
            {
                (on, Visible) = (null, false);
                return;
            }
            var row = target.GetParent() is HBoxContainer its && its.GetChild(0) is Godot.Label { Visible: true } ? its : null;
            bool whole = row != null && (target is Godot.Slider || target.HasMeta("cycle")); // one thing, whatever part of it has the focus
            var to = (whole ? row! : target).GetGlobalRect().Grow(whole ? 6 : 5);
            line = row != null && !whole ? row.GetGlobalRect().Grow(6) : default;
            bool near = on != null && IsInstanceValid(on) && at.GetCenter().DistanceTo(to.GetCenter()) < 700;
            float much = near ? 1 - Mathf.Exp(-26 * dt) : 1;
            at = new Rect2(at.Position.Lerp(to.Position, much), at.Size.Lerp(to.Size, much));
            (on, Visible, age) = (target, true, age + dt);
            QueueRedraw();
        }

        public override void _Draw()
        {
            float breath = 0.5f + 0.5f * Mathf.Sin(age * 5);
            var color = Wheat.Lerp(Colors.White, 0.55f);
            (frame.BorderColor, frame.ShadowColor, frame.ShadowSize) = (color, Gold with { A = 0.35f + 0.25f * breath }, 10 + (int)(5 * breath));
            if (line.HasArea())
                DrawStyleBox(band, line);
            DrawStyleBox(frame, at);
        }
    }
}
