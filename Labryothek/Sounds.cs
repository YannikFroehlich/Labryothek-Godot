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
        loaded.TryGetValue(name, out var sound) ? sound : loaded[name] = Load($"Sounds/{name}.wav", file =>
        {
            var its = AudioStreamWav.LoadFromBuffer(file);
            if (its != null)
                its.LoopMode = AudioStreamWav.LoopModeEnum.Disabled; // a recording may say something about that, too
            return its;
        });

    /// <summary>
    /// The file of a mod, if there is one that can be read, else the one of the game.
    /// </summary>
    private static T Load<T>(string path, Func<byte[], T?> read) where T : class =>
        Mods.Read(path) is { } other && read(other) is { } changed ? changed : read(Asset(path)) ?? throw new InvalidDataException($"{path} is damaged");

    /// <summary>
    /// The content of a file of the project, in the exported game out of its pack. Sounds, figures, pictures and the font are read
    /// as they are, without Godot's import: so the game starts right after a build, without opening the editor first. (Only the photos in
    /// Looks/ are imported, see <see cref="Photos"/>.)
    /// </summary>
    public static byte[] Asset(string path) =>
        Godot.FileAccess.GetFileAsBytes("res://" + path) is { Length: > 0 } content ? content : throw new FileNotFoundException("A file of the game is missing", path);

    /// <param name="path">Of a .glb file.</param>
    public static Node3D Model(string path) => Load(path, content =>
    {
        using var file = new GltfDocument();
        using var state = new GltfState(); // holds everything once more
        return file.AppendFromBuffer(content, "", state) == Error.Ok ? file.GenerateScene(state) as Node3D : null;
    });

    public static Image Picture(string name) => Load($"Pictures/{name}{(name.StartsWith("laden_") ? ".webp" : ".png")}", Unpacked);

    /// <summary>
    /// A PNG, JPEG or WebP picture; null if it is damaged.
    /// </summary>
    public static Image? Unpacked(byte[] file)
    {
        var image = new Image();
        return (file switch { [0x89, ..] => image.LoadPngFromBuffer(file), [0xff, ..] => image.LoadJpgFromBuffer(file), _ => image.LoadWebpFromBuffer(file) }) == Error.Ok ? image : null;
    }

    /// <summary>
    /// The music of the main menu (tools/make_music.py), without an end.
    /// </summary>
    public static AudioStreamOggVorbis Song(string name)
    {
        var song = Load($"Sounds/{name}.ogg", file => AudioStreamOggVorbis.LoadFromBuffer(file));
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

    /// <summary>
    /// Told of every sound that begins: its name, where it is (null = nowhere in the maze) and how far it reaches. For the subtitles.
    /// </summary>
    public static Action<string, Vector3?, float>? Heard { get; set; }

    private static void Tell(AudioStreamPlayer3D player, string name) => Heard?.Invoke(name, player.IsInsideTree() ? player.GlobalPosition : null, player.MaxDistance);

    public static void Play(this AudioStreamPlayer player, string name)
    {
        Heard?.Invoke(name, null, 0);
        player.Stream = Get(name);
        player.Play();
    }

    public static void Play(this AudioStreamPlayer3D player, string name, float pitch = 1)
    {
        Tell(player, name);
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
        Heard?.Invoke(name, null, 0);
        player.Stream = Varied(name, takes);
        player.Play();
    }

    public static void Vary(this AudioStreamPlayer3D player, string name, int takes = 0, float pitch = 1)
    {
        Tell(player, name);
        player.Stream = Varied(name, takes);
        player.PitchScale = pitch;
        player.Play();
    }
}
