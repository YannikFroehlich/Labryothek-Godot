using System.Text.Json;
using Godot;

namespace Labryothek;

/// <summary>
/// The languages of the game. The code is written in English; languages.json has every text in the other languages, side by side.
/// Labels and buttons are translated by Godot itself, so their Text stays English. Only texts with something filled in go through <see cref="Say"/>.
/// </summary>
public static class Languages
{
    private const string Section = "options", Name = "language";

    public static readonly Dictionary<string, string[]> Texts = JsonSerializer.Deserialize<Dictionary<string, string[]>>(Sounds.Asset("languages.json"))!;

    /// <summary>
    /// Each language with the name its speakers give it.
    /// </summary>
    public static readonly (string code, string name)[] All = Texts["#codes"].Zip(Texts["#names"]).Prepend(("en", "English")).ToArray();

    public static void Load()
    {
        for (int i = 1; i < All.Length; i++)
        {
            var translation = new Translation { Locale = All[i].code };
            foreach (var (text, others) in Texts)
                if (text[0] != '#')
                    translation.AddMessage(text, others[i - 1]);
            TranslationServer.AddTranslation(translation);
        }
    }

    /// <summary>
    /// The chosen one; as long as none is chosen that of the system, or English.
    /// </summary>
    public static int Current(Options options)
    {
        int chosen = Array.FindIndex(All, l => l.code == options.Text(Section, Name));
        return chosen >= 0 ? chosen : Math.Max(0, Array.FindIndex(All, l => l.code[..2] == OS.GetLocaleLanguage()));
    }

    public static void Choose(Options options, int number)
    {
        options.SetText(Section, Name, All[number].code);
        Apply(options);
    }

    public static void Apply(Options options) => TranslationServer.SetLocale(All[Current(options)].code);

    /// <summary>
    /// A text with something filled in, in the chosen language: "{0} keys".
    /// </summary>
    public static string Say(string text, params object[] parts) => string.Format(TranslationServer.Translate(text), parts);
}
