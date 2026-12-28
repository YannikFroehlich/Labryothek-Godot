using Godot;

namespace Labryothek;

/// <summary>
/// The ghost got the player: its claws tear the picture apart, in the dark behind it stands what happened, then the start appears.
/// </summary>
public partial class CaughtScreen : Control
{
    /// <summary>
    /// After so many seconds everything behind it is hidden.
    /// </summary>
    public const float Dark = 0.45f;
    private const float Leaves = 2.1f, Gone = 2.9f;

    private readonly ShaderMaterial claws = Skin.Paint(new() { Shader = GD.Load<Shader>("res://caught.gdshader") }, "claws");
    private readonly ColorRect rect;
    private readonly VBoxContainer words = new() { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label title, below;
    private float age;

    public CaughtScreen()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        (MouseFilter, Visible) = (MouseFilterEnum.Ignore, false);
        rect = new ColorRect { Material = claws, MouseFilter = MouseFilterEnum.Ignore };
        rect.SetAnchorsPreset(LayoutPreset.FullRect);
        words.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(rect);
        AddChild(words);
        Label Line(string text, int size, Color color)
        {
            var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeColorOverride("font_color", color);
            label.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0, 0, 0.9f));
            label.AddThemeConstantOverride("outline_size", size / 5);
            words.AddChild(label);
            return label;
        }
        title = Line("Caught!", 150, Skin.Tint("caught"));
        below = Line("The ghost drags you back to where you began", 32, Skin.Tint("caught_quiet"));
    }

    public void Start() => (age, Visible) = (0, true);

    public void Stop() => Visible = false;

    public void Animate(float dt)
    {
        if (!Visible)
            return;
        age += dt;
        claws.SetShaderParameter("age", age);
        claws.SetShaderParameter("leaves", Leaves);
        claws.SetShaderParameter("aspect", Size.X / Size.Y);
        float away = Mathf.SmoothStep(Leaves - 0.2f, Leaves + 0.2f, age), struck = Mathf.SmoothStep(0.4f, 0.55f, age);
        title.SelfModulate = Colors.White with { A = struck * (1 - away) };
        below.SelfModulate = Colors.White with { A = Mathf.SmoothStep(0.8f, 1.2f, age) * (1 - away) };
        // The word strikes, trembles, then creeps closer
        words.PivotOffset = Size / 2;
        words.Scale = Vector2.One * (1 + 0.5f * (1 - struck) + 0.03f * age);
        float shake = 14 * Mathf.Exp(-6 * Math.Max(0, age - 0.5f));
        words.Position = new Vector2((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0)) * shake;
        Visible = age < Gone;
    }
}
