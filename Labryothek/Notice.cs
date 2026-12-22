using Godot;

namespace Labryothek;

/// <summary>
/// Says what happened: a dark band that unrolls in the upper third of the screen, with a picture, a big line and a small one. A found key flies from it to its place.
/// </summary>
public partial class Notice : Control
{
    private const float Stays = 2.6f, Rolls = 0.35f, Leaves = 0.45f, High = 132, PictureSize = 112;

    private readonly Control band = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly TextureRect glow, picture;
    private readonly Label title, below;
    private float age;
    private Control? target; // where the picture flies to
    private bool refused;

    public Notice()
    {
        SetAnchorsPreset(LayoutPreset.TopWide);
        (MouseFilter, Visible, OffsetTop, OffsetBottom) = (MouseFilterEnum.Ignore, false, 130, 130 + High);
        band.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(band);
        TextureRect Strip(Color color, float from, float to) // fades out to both sides
        {
            var strip = new TextureRect
            {
                Texture = new GradientTexture2D { Gradient = new Gradient { Offsets = new[] { 0.12f, 0.38f, 0.62f, 0.88f }, Colors = new[] { color with { A = 0 }, color, color, color with { A = 0 } } } },
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore
            };
            strip.SetAnchorsPreset(LayoutPreset.TopWide);
            (strip.OffsetTop, strip.OffsetBottom) = (from, to);
            band.AddChild(strip);
            return strip;
        }
        Strip(new Color(0.05f, 0.028f, 0.016f, 0.86f), 0, High);
        foreach (float line in new[] { 5, High - 7 })
            Strip(new Color("c99a3a"), line, line + 2);

        glow = Image(new GradientTexture2D
        {
            Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f), Width = 128, Height = 128,
            Gradient = new Gradient { Colors = new[] { new Color(1, 1, 1, 0.75f), new Color(1, 1, 1, 0) } }
        }, PictureSize * 2);
        picture = Image(null, PictureSize);
        title = Line(46, new Color("f5deb3"));
        below = Line(25, new Color("c9ab74"));
    }

    private TextureRect Image(Texture2D? texture, float size)
    {
        var image = new TextureRect { Texture = texture, Size = new Vector2(size, size), PivotOffset = new Vector2(size, size) / 2, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(image);
        return image;
    }

    private Label Line(int size, Color color)
    {
        var label = new Label();
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        AddChild(label);
        return label;
    }

    /// <summary>
    /// What it says at the moment, for the check.
    /// </summary>
    public string Text => Visible ? title.Text : "";

    /// <param name="light">The light behind the picture.</param>
    /// <param name="to">Where the picture flies to in the end; it is lit up there.</param>
    /// <param name="no">Something did not work: the picture is dark and shakes.</param>
    public void Show(string text, string more = "", Texture2D? image = null, Color? light = null, Control? to = null, bool no = false)
    {
        Land(); // the one before
        (title.Text, below.Text, picture.Texture, target, refused, age, Visible) = (text, more, image, to, no, 0, true);
        glow.Modulate = light ?? Colors.Transparent;
        below.Visible = more != "";
        Animate(0);
    }

    public void Stop()
    {
        Land();
        Visible = false;
    }

    private void Land()
    {
        if (target != null && IsInstanceValid(target))
            target.Modulate = Colors.White;
        target = null;
    }

    public void Animate(float dt)
    {
        if (!Visible)
            return;
        age += dt;
        float open = 1 - Mathf.Pow(1 - Math.Min(1, age / Rolls), 3), gone = Mathf.SmoothStep(Stays, Stays + Leaves, age);
        (band.PivotOffset, band.Scale) = (Size / 2, new Vector2(open, 1 - 0.3f * gone));
        band.Modulate = Colors.White with { A = 1 - gone };

        // Picture and lines side by side in the middle
        Vector2 one = title.GetMinimumSize(), two = below.Visible ? below.GetMinimumSize() : Vector2.Zero;
        float beside = picture.Texture == null ? 0 : PictureSize + 22, from = (Size.X - beside - Math.Max(one.X, two.X)) / 2, slide = 30 * (1 - open), top = (High - one.Y - two.Y) / 2;
        title.Position = new Vector2(from + beside + slide, top);
        below.Position = new Vector2(from + beside + slide * 1.6f, top + one.Y - 2);
        title.Modulate = below.Modulate = Colors.White with { A = Mathf.SmoothStep(0.1f, 0.35f, age) * (1 - gone) };

        picture.Visible = glow.Visible = picture.Texture != null;
        float pop = Math.Min(1, age / 0.45f), size = 1 + 2.7f * Mathf.Pow(pop - 1, 3) + 1.7f * Mathf.Pow(pop - 1, 2); // a little too big, then right
        float key = refused || target != null ? 1.6f : 1; // the pictures of the keys have wide edges
        var middle = new Vector2(from + PictureSize / 2 + (refused ? 9 * Mathf.Sin(age * 45) * Mathf.Exp(-age * 6) : 0), High / 2);
        float seen = Math.Min(1, age * 6) * (1 - gone), flies = 0;
        if (target != null && IsInstanceValid(target))
        {
            flies = Mathf.SmoothStep(Stays - 0.6f, Stays, age);
            var place = GetGlobalTransform().AffineInverse() * (target.GlobalPosition + target.Size / 2);
            middle = middle.Lerp(place, flies) + new Vector2(0, -70 * Mathf.Sin(Mathf.Pi * flies));
            (size, seen) = (size * Mathf.Lerp(key, target.Size.X / PictureSize, flies), 1);
            if (flies >= 1)
            {
                Land();
                picture.Texture = null;
            }
        }
        if (target == null)
            size *= key;
        (picture.Position, picture.Scale) = (middle - picture.PivotOffset, Vector2.One * size);
        picture.Modulate = (refused ? new Color(0.45f, 0.42f, 0.4f) : Colors.White) with { A = seen };
        (glow.Position, glow.Scale) = (middle - glow.PivotOffset, Vector2.One * size * (1 + 0.06f * Mathf.Sin(age * 5)));
        glow.SelfModulate = Colors.White with { A = 0.6f * seen * (1 - 0.8f * flies) };
        Visible = age < Stays + Leaves;
    }
}
