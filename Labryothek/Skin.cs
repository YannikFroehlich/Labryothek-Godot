using System.Text.Json;
using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// What the interface looks like. Interface/interface.json has its colours and shapes; a mod may bring others, and with them a font (letters.ttf),
/// pictures of the buttons (button.png, button_hover.png, button_pressed.png) and of the mouse pointer (pointer.png). All of it comes from one and the same mod.
/// </summary>
public static class Skin
{
    private static readonly Mod? from = Mods.Face;
    private static readonly Dictionary<string, JsonElement> values = Read();

    private static Dictionary<string, JsonElement> Read()
    {
        var all = InterfaceFile.Read(Sounds.Asset(InterfaceFile.Name));
        try
        {
            if (from != null && Mods.Read(from, InterfaceFile.Name) is { } other)
                foreach (var (name, value) in InterfaceFile.Read(other).Where(v => all.ContainsKey(v.Key)))
                    all[name] = value;
        }
        catch (InvalidDataException e) // changed since it was looked at
        {
            GD.PushWarning($"{from!.Info.Id}: {e.Message}");
        }
        return all;
    }

    public static Color Tint(string name) => new(values[name].GetString()!);

    /// <summary>
    /// Its red, green and blue, as "f5deb3".
    /// </summary>
    public static string Hex(string name) => values[name].GetString()![1..7];

    public static float Number(string name) => values[name].GetSingle();

    /// <summary>
    /// Sets the parameters of a shader that are called like these colours.
    /// </summary>
    public static ShaderMaterial Paint(ShaderMaterial look, params string[] colors)
    {
        foreach (string name in colors)
            look.SetShaderParameter(name, Tint(name) is var color ? new Vector3(color.R, color.G, color.B) : default);
        look.SetShaderParameter("pixels", Number("pixels"));
        return look;
    }

    /// <param name="wide">Of its edge, and how <paramref name="round"/> it is, as long as no mod wants something else.</param>
    public static StyleBoxFlat Box(Color fill, Color border, int wide = 2, int round = 6)
    {
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = border };
        box.SetBorderWidthAll(Mathf.RoundToInt(wide * Number("edge") / 2));
        box.SetCornerRadiusAll(Mathf.RoundToInt(round * Number("corners") / 6));
        return box;
    }

    private static byte[]? File(string name) => from == null ? null : Mods.Read(from, "Interface/" + name);

    private static Texture2D? Picture(string name) => File(name) is { } file && Sounds.Unpacked(file) is { } image ? ImageTexture.CreateFromImage(image) : null;

    /// <summary>
    /// A button of the mod's picture: "button", "button_hover" or "button_pressed"; null if it has none.
    /// </summary>
    public static StyleBoxTexture? Button(string name, float light = 1, float solid = 1)
    {
        if ((Picture(name) ?? (name == "button_pressed" ? Picture("button_hover") : null) ?? Picture("button")) is not { } picture)
            return null;
        var box = new StyleBoxTexture { Texture = picture, ModulateColor = new Color(light, light, light, solid), AxisStretchHorizontal = StyleBoxTexture.AxisStretchMode.TileFit, AxisStretchVertical = StyleBoxTexture.AxisStretchMode.TileFit };
        box.SetTextureMarginAll(Math.Min(Number("slice"), Math.Min(picture.GetWidth(), picture.GetHeight()) / 2 - 1));
        return box;
    }

    public static Font Letters()
    {
        // ponytail: Russian and Chinese letters come from fonts every Windows has; put font files into Font/ for other systems
        static SystemFont Known(params string[] names) => new() { FontNames = names, FontWeight = 700 };
        var own = new FontFile { Data = File("letters.ttf") ?? Sounds.Asset("Font/Jaro-Regular.ttf"), Fallbacks = new() { Known("Impact", "Arial"), Known("Microsoft YaHei UI", "Microsoft YaHei", "SimHei") } };
        string[] asked = values["letters"].GetString()!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (asked.Length > 0) // for a name Android does not know it would take any font, and never look at the next name
            asked = asked.Intersect(OS.GetSystemFonts().Concat(new[] { "sans-serif", "serif", "monospace", "cursive" }), StringComparer.OrdinalIgnoreCase).ToArray();
        return asked.Length == 0 ? own : new SystemFont { FontNames = asked, FontWeight = 700, FontStretch = 75, Fallbacks = new() { own } };
    }

    /// <summary>
    /// Gives the mouse the pointer of the mod.
    /// </summary>
    public static void Point()
    {
        if (Picture("pointer") is { } pointer)
            Input.SetCustomMouseCursor(pointer, Input.CursorShape.Arrow, new Vector2(Math.Min(Number("pointer_x"), pointer.GetWidth() - 1), Math.Min(Number("pointer_y"), pointer.GetHeight() - 1)));
    }
}
