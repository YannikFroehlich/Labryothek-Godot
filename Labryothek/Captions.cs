using Godot;

namespace Labryothek;

/// <summary>
/// Subtitles for what is heard, for players who do not hear it or play without sound: what it is, and an arrow that points to where it comes from. Up is ahead.
/// </summary>
public partial class Captions : VBoxContainer
{
    private const float Stays = 2.2f, Heard = 0.7f; // the farthest part of a sound's reach is too quiet to be heard
    private const int Letters = 24;

    // Not what the player does and knows anyway; but what a ghost hears
    private static readonly Dictionary<string, string> Texts = new()
    {
        ["ghost_scream"] = "The ghost screams", ["ghost_step"] = "Heavy steps", ["ghost_crack"] = "Bones crack", ["ghost_whisper"] = "Whispering", ["heartbeat"] = "Your heart pounds",
        ["shelf_move"] = "A bookcase moves", ["book_fall"] = "Books fall", ["creak"] = "A board creaks", ["drip"] = "Water drips", ["bump"] = "A dull thud",
        ["door_open"] = "A door opens", ["door_unlock"] = "A lock turns", ["torch_out"] = "The torch goes out", ["goal_hum"] = "A quiet humming",
        ["brass_tick"] = "Clockwork ticks", ["brass_halt"] = "The ticking stops", ["brass_down"] = "A spring runs down", ["brass_wind"] = "Something winds itself up", ["brass_spot"] = "Bells strike", ["star_fall"] = "A star falls"
    };

    private sealed class Line
    {
        public readonly PanelContainer Box = new() { Visible = false, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        public readonly Control Compass = new() { CustomMinimumSize = Vector2.One * Letters, MouseFilter = MouseFilterEnum.Ignore };
        public readonly Polygon2D Arrow = new() { Position = Vector2.One * Letters / 2, Polygon = new Vector2[] { new(0, -12), new(10, 10), new(0, 5), new(-10, 10) }, Color = Skin.Tint("map_edge") };
        public readonly Label Text = new();
        public Vector3? At;
        public float Left;
    }

    private readonly Line[] lines = { new(), new(), new(), new() };
    private Vector3 ears;

    public Captions()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 4);
        foreach (var line in lines)
        {
            var look = new StyleBoxFlat { BgColor = Skin.Tint("panel") with { A = 0.85f }, ContentMarginLeft = 12, ContentMarginRight = 14, ContentMarginTop = 2, ContentMarginBottom = 2 };
            look.SetCornerRadiusAll(6);
            line.Box.AddThemeStyleboxOverride("panel", look);
            line.Text.AddThemeFontSizeOverride("font_size", Letters);
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 10);
            line.Compass.AddChild(line.Arrow);
            row.AddChild(line.Compass);
            row.AddChild(line.Text);
            line.Box.AddChild(row);
            AddChild(line.Box);
        }
    }

    /// <summary>
    /// What it says at the moment, for the check.
    /// </summary>
    public string Shown => string.Join(", ", lines.Where(l => l.Left > 0).Select(l => l.Text.Text));

    /// <param name="at">Null = in the player's head, or right there.</param>
    /// <param name="reach">How far away it can be heard; 0 = everywhere.</param>
    public void Hear(string sound, Vector3? at, float reach)
    {
        if (!Visible || !Texts.TryGetValue(sound, out string? text) || reach > 0 && at?.DistanceTo(ears) > reach * Heard)
            return;
        var line = lines.FirstOrDefault(l => l.Left > 0 && l.Text.Text == text) ?? lines.MinBy(l => l.Left)!;
        (line.Text.Text, line.At, line.Left) = (text, at, Stays);
    }

    /// <param name="yaw">Which way the player looks.</param>
    public void Animate(float dt, Vector3 player, float yaw)
    {
        ears = player;
        foreach (var line in lines)
        {
            line.Left -= dt;
            line.Box.Visible = line.Left > 0;
            line.Box.Modulate = Colors.White with { A = Mathf.Clamp(line.Left * 3, 0, 1) };
            var way = (line.At ?? player) - player;
            line.Compass.Visible = new Vector2(way.X, way.Z).Length() > 0.6f;
            line.Arrow.Rotation = Mathf.Atan2(way.X, -way.Z) - yaw;
        }
    }
}
