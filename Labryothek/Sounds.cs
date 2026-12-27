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
    /// as they are, without Godot's import: so the game starts right after a build, without opening the editor first. (Only the photos in
    /// Looks/ are imported, see <see cref="Photos"/>.)
    /// </summary>
    public static byte[] Asset(string path) =>
        Godot.FileAccess.GetFileAsBytes("res://" + path) is { Length: > 0 } content ? content : throw new FileNotFoundException("A file of the game is missing", path);

    /// <param name="path">Of a .glb file.</param>
    public static Node3D Model(string path)
    {
        using var file = new GltfDocument();
        using var state = new GltfState(); // holds everything once more
        if (file.AppendFromBuffer(Asset(path), "", state) != Error.Ok)
            throw new InvalidDataException($"{path} is damaged");
        return (Node3D)file.GenerateScene(state);
    }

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
        sound.LoopEnd = (int)(sound.GetLength() * sound.MixRate) - 1; // the last value that is played: one more would be behind the recording, and reading there ends the game on Android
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

    private static readonly Dictionary<string, AudioStreamRandomizer> varied = new();

    /// <summary>
    /// A sound that is heard again and again: a little higher or lower, louder or softer each time, and never the same
    /// recording twice in a row. Not for melodies, they would be out of tune.
    /// </summary>
    /// <param name="takes">How many recordings there are ("creak" with 3: creak1 to creak3); 0 = one, without a number.</param>
    public static AudioStreamRandomizer Varied(string name, int takes = 0)
    {
        if (varied.TryGetValue(name, out var sound))
            return sound;
        sound = new AudioStreamRandomizer { PlaybackMode = AudioStreamRandomizer.PlaybackModeEnum.RandomNoRepeats, RandomPitch = 1.07f, RandomVolumeOffsetDb = 1.5f };
        for (int take = Math.Min(1, takes); take <= takes; take++)
            sound.AddStream(-1, Get(take == 0 ? name : $"{name}{take}"));
        return varied[name] = sound;
    }

    public static void Vary(this AudioStreamPlayer player, string name, int takes = 0)
    {
        player.Stream = Varied(name, takes);
        player.Play();
    }

    public static void Vary(this AudioStreamPlayer3D player, string name, int takes = 0, float pitch = 1)
    {
        player.Stream = Varied(name, takes);
        player.PitchScale = pitch;
        player.Play();
    }
}
