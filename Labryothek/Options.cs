using Godot;

namespace Labryothek;

/// <summary>
/// What the player can set, and the best times. Every option is a number (off/on = 0/1), saved at every change.
/// </summary>
public class Options
{
    public const string SettingsFile = "user://settings.cfg";
    private const string Section = "options", Records = "records";

    public static readonly Vector2I[] Sizes = { new(1280, 720), new(1600, 900), new(1920, 1080), new(2560, 1440), new(3840, 2160) };
    public static readonly int[] FpsLimits = { 0, 30, 60, 90, 120, 144, 165, 240 };

    // What low, medium, high and ultra mean. 8x MSAA and "Soft, high" shadows are only for the player to choose: they made ultra a fifth
    // slower and cannot be told from ultra without them ("--only=cost")
    private static readonly string[] Parts = { "fsr", "scale", "aa", "shadows", "fog", "ssao", "ssil", "reflect", "relief", "glow", "detail", "adapt", "native", "textures" };
    private static readonly float[][] Presets = { new[] { 3, 0.5f, 0, -1, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0 }, new[] { 0, 1f, 2, 1, 1, 0, 0, 0, 0, 1, 1, 0, 0, 1 }, new[] { 0, 1f, 3, 2, 1, 1, 0, 1, 1, 1, 1, 0, 1, 2 }, new[] { 0, 1f, 3, 2, 2, 2, 2, 1, 1, 1, 1, 0, 1, 2 } };
    private static readonly string[] Upscaling = { "fsr", "scale", "adapt" };

    private static readonly float Mobile = OS.HasFeature("mobile") ? 1 : 0;

    public static readonly Dictionary<string, (float min, float max, float step, float standard)> Ranges = new()
    {
        ["own"] = (0, 4, 1, 0), // own = the kind of maze: normal, by the player, tower, daily, by code
        ["difficulty"] = (0, 2, 1, 1), ["ghost"] = (0, 4, 1, 1), ["realm"] = (0, 3, 1, 0), // ghost 2 = the blind one, 3 = both, 4 = the one of brass; realm = library, cellar, attic, observatory
        // Game
        ["view"] = (60, 95, 1, 75), ["headbob"] = (0, 1, 1, 1), ["shake"] = (0, 1, 0.05f, 1), ["fear"] = (0, 1, 0.05f, 1), ["torch"] = (0, 1, 1, 1), ["shift"] = (0, 1, 1, 1),
        ["minimap"] = (0, 1, 1, 1), ["clock"] = (0, 1, 1, 1), ["help"] = (0, 1, 1, 0), ["fps"] = (0, 1, 1, 0), ["captions"] = (0, 1, 1, 0), ["textsize"] = (0, 2, 1, 0),
        // Keyboard, mouse and controller
        ["mouse"] = (0.25f, 3, 0.05f, 1), ["invertmouse"] = (0, 1, 1, 0), ["sneaktoggle"] = (0, 1, 1, Mobile), ["sprinttoggle"] = (0, 1, 1, Mobile), // the right thumb has to look round
        ["touchsize"] = (0.6f, 1.5f, 0.05f, 1), ["touchalpha"] = (0.2f, 1, 0.05f, 0.7f),
        ["padlook"] = (0.25f, 3, 0.05f, 1), ["invertpad"] = (0, 1, 1, 0), ["swapsticks"] = (0, 1, 1, 0), ["deadzone"] = (0.05f, 0.5f, 0.01f, 0.2f), ["vibration"] = (0, 1, 0.05f, 1),
        // Video: fullscreen 0 = window, 1 = borderless, 2 = exclusive; screen -1 = the main one; vsync 2 = adaptive
        ["fullscreen"] = (0, 2, 1, 0), ["size"] = (0, Sizes.Length - 1, 1, 1), ["screen"] = (-1, 7, 1, -1), ["vsync"] = (0, 2, 1, 1), ["fpslimit"] = (0, FpsLimits.Length - 1, 1, Mobile), // 30 FPS there: at 60 it gets hot
        ["gamma"] = (0.6f, 2, 0.05f, 1), ["brightness"] = (0.6f, 1.6f, 0.05f, 1), ["contrast"] = (0.7f, 1.4f, 0.05f, 1), ["saturation"] = (0, 1.6f, 0.05f, 1), ["film"] = (0, 1, 0.05f, 1), ["blur"] = (0, 1, 0.05f, 1),
        // Graphics: the preset, then its parts. fsr 0 = off (the scale does not count), 1 = FSR 1, 2 = FSR 2, 3 = simple (the cheapest)
        ["graphics"] = (0, 3, 1, 2), ["fsr"] = (0, 3, 1, 0), ["scale"] = (0.5f, 1, 0.05f, 1), ["sharp"] = (0, 1, 0.05f, 0.9f), ["aa"] = (0, 5, 1, 3), ["shadows"] = (-1, 3, 1, 2), ["fog"] = (0, 2, 1, 1), ["ssao"] = (0, 2, 1, 1), ["ssil"] = (0, 2, 1, 0), ["reflect"] = (0, 1, 1, 1), ["relief"] = (0, 1, 1, 1), ["glow"] = (0, 1, 1, 1), ["detail"] = (0, 1, 1, 1), ["adapt"] = (0, 1, 1, 0), ["textures"] = (0, 2, 1, 2), ["native"] = (0, 1, 1, 1), // shadows -1 = none from the torch; native = as many pixels as a phone has; a PC always does that
        // Audio
        ["volume"] = (0, 1, 0.05f, 1), ["ambience"] = (0, 1, 0.05f, 1), ["effects"] = (0, 1, 0.05f, 1), ["voices"] = (0, 1, 0.05f, 1), ["interface"] = (0, 1, 0.05f, 1), ["music"] = (0, 1, 0.05f, 1), ["mute"] = (0, 1, 1, 0)
    };

    private readonly ConfigFile file = new();
    private readonly string? path;

    /// <summary>
    /// With the name of the option.
    /// </summary>
    public event Action<string>? Changed;

    /// <param name="path">null = start from the defaults and save nothing (for the check).</param>
    public Options(string? path)
    {
        this.path = path;
        if (path != null)
            file.Load(path); // a missing file just leaves the defaults
    }

    public float this[string name]
    {
        get
        {
            var (min, max, _, standard) = Ranges[name];
            if (Array.IndexOf(Parts, name) is >= 0 and var part)
                standard = Presets[(int)this["graphics"]][part];
            return Mathf.Clamp((float)file.GetValue(Section, name, standard), min, max); // the file may be edited by hand
        }
        set
        {
            file.SetValue(Section, name, value);
            Save();
            Changed?.Invoke(name);
        }
    }

    /// <summary>
    /// 0 = low (as fast as it gets, and it may look like it), 1 = medium, 2 = high, 3 = ultra (only for fast cards), -1 = the player's own mixture.
    /// Upscaling depends on the screen: only low brings its own, the others leave the player's choice alone.
    /// </summary>
    public int Preset
    {
        get => Array.FindIndex(Presets, preset => Parts.Zip(preset).All(p => preset != Presets[0] && Upscaling.Contains(p.First) || Mathf.IsEqualApprox(this[p.First], p.Second)));
        set
        {
            bool keep = value > 0 && this["graphics"] > 0 && Mobile == 0; // a phone needs no upscaling of its own there: who turned everything down by hand gets all of it back
            foreach (string part in Parts.Where(p => !keep || !Upscaling.Contains(p)))
                SetText(Section, part, null);
            this["graphics"] = value;
        }
    }

    /// <summary>
    /// Back to the defaults.
    /// </summary>
    public void Reset(params string[] names)
    {
        foreach (string name in names)
        {
            SetText(Section, name, null);
            Changed?.Invoke(name);
        }
    }

    /// <summary>
    /// A setting that is no number; null = not set.
    /// </summary>
    public string? Text(string section, string name) => file.HasSectionKey(section, name) ? file.GetValue(section, name).AsString() : null;

    public void SetText(string section, string name, string? value)
    {
        if (value != null)
            file.SetValue(section, name, value);
        else if (file.HasSectionKey(section, name))
            file.EraseSectionKey(section, name);
        Save();
    }

    /// <summary>
    /// The best time in seconds for a maze, with and without the ghost apart; null = none yet.
    /// </summary>
    /// <param name="maze">The name of a hand-made map; for generated mazes (new every time) the difficulty.</param>
    public double? Best(string maze) => Best(maze, Ghosts);

    public double? Best(string maze, Core.Haunting ghosts) =>
        file.GetValue(Records, RecordKey(maze, ghosts), 0).AsDouble() is > 0 and < 1e7 and var best ? best : null; // the file may be edited by hand

    /// <summary>
    /// Keeps the time if it beats the record, and returns the record before it.
    /// </summary>
    public double? RecordTime(string maze, double seconds)
    {
        var before = Best(maze);
        if (before == null || seconds < before)
        {
            file.SetValue(Records, RecordKey(maze, Ghosts), seconds);
            Save();
        }
        return before;
    }

    private string RecordKey(string maze, Core.Haunting ghosts) => maze + ghosts switch { Core.Haunting.Nightmare => "-nightmare", Core.Haunting.Tilda => "-blind", Core.Haunting.Ansgar => "-ghost", Core.Haunting.Balthasar => "-brass", _ => "" };

    /// <summary>
    /// The ghosts of a chapter of the story, or those the partner chose; null = the player's own choice.
    /// </summary>
    public Core.Haunting? Told { get; set; }
    public Core.Haunting Ghosts => Told ?? (Core.Haunting)this["ghost"];

    private void Save()
    {
        if (path != null)
            file.Save(path);
    }
}
