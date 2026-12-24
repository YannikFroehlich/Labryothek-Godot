using Godot;

namespace Labryothek;

/// <summary>
/// The sounds by name, and the other files of the game.
/// </summary>
public static class Sounds
{
    // The groups with a volume of their own
    public const string Ambience = "Ambience", Effects = "Effects", Ghost = "Ghost", Interface = "Interface", Music = "Music";

    public static void CreateBuses()
    {
        foreach (string bus in new[] { Ambience, Effects, Ghost, Interface, Music })
        {
            AudioServer.AddBus();
            AudioServer.SetBusName(AudioServer.BusCount - 1, bus);
        }
    }

    private static readonly Dictionary<string, AudioStreamWav> loaded = new();

    public static AudioStreamWav Get(string name) =>
        loaded.TryGetValue(name, out var sound) ? sound : loaded[name] = AudioStreamWav.LoadFromBuffer(Asset($"Sounds/{name}.wav"));

    /// <summary>
    /// The content of a file of the project, in the exported game out of its pack. Sounds, figures, pictures and the font are read
    /// as they are, without Godot's import: so the game starts right after a build, without opening the editor first.
    /// </summary>
    public static byte[] Asset(string path) =>
        Godot.FileAccess.GetFileAsBytes("res://" + path) is { Length: > 0 } content ? content : throw new FileNotFoundException("A file of the game is missing", path);

    public static Image Picture(string name)
    {
        var image = new Image();
        image.LoadPngFromBuffer(Asset($"Pictures/{name}.png"));
        return image;
    }

    /// <summary>
    /// The music of the main menu (tools/make_music.py), without an end.
    /// </summary>
    public static AudioStreamOggVorbis Song(string name)
    {
        var song = AudioStreamOggVorbis.LoadFromBuffer(Asset($"Sounds/{name}.ogg"));
        song.Loop = true;
        return song;
    }

    public static AudioStreamWav Loop(string name)
    {
        var sound = Get(name);
        sound.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        sound.LoopEnd = (int)(sound.GetLength() * sound.MixRate);
        return sound;
    }

    public static void Play(this AudioStreamPlayer player, string name)
    {
        player.Stream = Get(name);
        player.Play();
    }

    public static void Play(this AudioStreamPlayer3D player, string name, float pitch = 1)
    {
        player.Stream = Get(name);
        player.PitchScale = pitch;
        player.Play();
    }
}
