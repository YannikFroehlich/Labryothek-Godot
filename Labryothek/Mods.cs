using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The mods this player has: ZIPs from the list or from a file, in a folder of the game, and on a PC those the player is making, in the folder of their mazes.
/// Which of them are on is found out once, before the first file is read. So sounds and looks change with the next start, mazes at once.
/// </summary>
public static class Mods
{
    private static readonly string folder = ProjectSettings.GlobalizePath(Main.Argument("check") is { } check ? $"{check}/mods" : "user://mods"),
        off = Path.Combine(folder, "off.txt"), running = Path.Combine(folder, "running"), mazes = Path.Combine(folder, "mazes");

    /// <summary>
    /// For those who make mods: each a ZIP or a folder. Nobody can look in there on a phone.
    /// </summary>
    public static readonly string? Workshop = OS.HasFeature("mobile") ? null : Path.Combine(Editor.Folder, "Mods");

    private static readonly object turn = new(); // files arrive and are read on several cores
    private static FileStream? watch;
    private static bool blamed, fell;
    private static readonly List<Mod> active = Start(); // last: it needs all of the above

    /// <summary>
    /// The game did not get to its end last time, so all mods are off, until the player turns one on again.
    /// </summary>
    public static bool Fell => fell && All() is { Count: > 0 } all && all.All(m => !m.On);

    /// <param name="Its">Null if the game cannot use it, because of the <paramref name="Problem"/>.</param>
    /// <param name="Mine">From the workshop: the game does not take it away.</param>
    /// <param name="Unused">Files in it the game does not know.</param>
    public sealed record Found(string Id, string Place, bool Mine, bool On, Mod? Its, string Problem, List<string> Unused);

    /// <summary>
    /// The one that is on and has an interface; there is only one screen.
    /// </summary>
    public static Mod? Face => active.FirstOrDefault(HasFace);

    private static bool HasFace(Mod? mod) => mod?.Kinds.Contains("interface") == true;

    /// <summary>
    /// Every mod that is there, by its name.
    /// </summary>
    public static List<Found> All()
    {
        lock (turn)
            return Look();
    }

    private static List<Found> Look()
    {
        var dark = File.Exists(off) ? File.ReadAllLines(off).ToHashSet() : new();
        var all = new Dictionary<string, Found>();
        var places = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.zip").Select(p => (p, mine: false)) : Array.Empty<(string p, bool mine)>();
        if (Directory.Exists(Workshop)) // after the others: the one that is being made takes the place of what the list has of it
            places = places.Concat(Directory.GetFiles(Workshop, "*.zip").Concat(Directory.GetDirectories(Workshop)).Select(p => (p, mine: true)));
        foreach (var (place, mine) in places)
        {
            string id = Path.GetFileNameWithoutExtension(place);
            try
            {
                var mod = new Mod(place);
                List<string> unused = new(), wrong = mine ? mod.Check(Game, out unused) : new(); // the others were looked at when they came
                id = mod.Info.Id;
                all[id] = new(id, place, mine, !dark.Contains(id), wrong.Count == 0 ? mod : null, string.Join("\n", wrong), unused);
            }
            catch (Exception e) // whatever somebody put there
            {
                all[id] = new(id, place, mine, false, null, e.Message, new());
            }
        }
        return all.Values.OrderBy(m => m.Id, StringComparer.Ordinal).ToList();
    }

    private static List<Mod> Start()
    {
        try
        {
            if (!Directory.Exists(folder) && !Directory.Exists(Workshop))
                return new();
            Directory.CreateDirectory(folder);
            foreach (string half in Directory.GetFiles(folder, "*.new"))
                File.Delete(half);
            if (Unfinished())
            {
                fell = true;
                File.WriteAllLines(off, Look().Select(m => m.Id));
                File.Delete(running);
            }
            var on = Unpack();
            if (on.Count > 0)
                Watch(true);
            return on;
        }
        catch (Exception e) // the game itself always starts
        {
            GD.PushWarning($"Starts without mods: {e.Message}");
            return new();
        }
    }

    /// <summary>
    /// Puts the mazes of the mods that are on where the menu finds them.
    /// </summary>
    /// <returns>The mods that are on.</returns>
    private static List<Mod> Unpack()
    {
        var on = Look().Where(m => m.On && m.Its != null).OrderBy(m => !m.Mine).Select(m => m.Its!).ToList(); // where two have the same file, the one being made goes first
        if (Directory.Exists(mazes))
            Directory.Delete(mazes, true);
        foreach (var mod in on.Where(m => m.Mazes.Count > 0))
        {
            string to = Path.Combine(mazes, mod.Info.Id);
            Directory.CreateDirectory(to);
            foreach (string maze in mod.Mazes)
                if (Read(mod, maze) is { } file)
                    File.WriteAllBytes(Path.Combine(to, Path.GetFileName(maze)), file);
        }
        return on;
    }

    /// <summary>
    /// The files of their mazes.
    /// </summary>
    public static string[] Mazes()
    {
        lock (turn)
            return Directory.Exists(mazes) ? Directory.GetFiles(mazes, "*.json", SearchOption.AllDirectories).Order(StringComparer.CurrentCultureIgnoreCase).ToArray() : Array.Empty<string>();
    }

    /// <summary>
    /// What a mod has in place of a file of the game; null = nothing.
    /// </summary>
    public static byte[]? Read(string path)
    {
        lock (turn)
            return active.Select(m => Read(m, path)).FirstOrDefault(f => f != null);
    }

    public static byte[]? Read(Mod mod, string path)
    {
        try
        {
            return mod.Read(path);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) // taken away meanwhile, or damaged
        {
            GD.PushWarning($"{path} of {mod.Info.Id} cannot be read: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// A file of the game, for <see cref="Mod.Check"/>. The surfaces are there only as the graphics card reads them.
    /// </summary>
    private static byte[]? Game(string name) => "res://" + name is var path && Godot.FileAccess.FileExists(path) ? Godot.FileAccess.GetFileAsBytes(path) : ResourceLoader.Exists(path) ? Array.Empty<byte>() : null;

    /// <summary>
    /// Where a mod may be put before <see cref="Take"/>.
    /// </summary>
    public static string Arriving(string id)
    {
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, id + ".new");
    }

    /// <summary>
    /// Adds a ZIP that has arrived, if the game can use it. It takes a while: for another core.
    /// </summary>
    /// <returns>What is wrong with it; "" = it is there and on.</returns>
    public static string Take(string arrived)
    {
        try
        {
            var mod = new Mod(arrived);
            if (mod.Check(Game, out _) is { Count: > 0 } wrong)
                return wrong[0];
            lock (turn)
            {
                File.Move(arrived, Path.Combine(folder, mod.Info.Id + ".zip"), overwrite: true);
                Switch(mod.Info.Id, true);
            }
            return "";
        }
        catch (Exception e)
        {
            return e.Message;
        }
        finally
        {
            File.Delete(arrived);
        }
    }

    public static void Switch(string id, bool on)
    {
        lock (turn)
        {
            var dark = File.Exists(off) ? File.ReadAllLines(off).ToHashSet() : new();
            bool other = on ? dark.Remove(id) : dark.Add(id);
            if (on && Look().Where(m => HasFace(m.Its)).Select(m => m.Id).ToList() is var faces && faces.Remove(id))
                foreach (string face in faces)
                    other |= dark.Add(face);
            if (other)
                File.WriteAllLines(off, dark);
            Unpack();
        }
    }

    public static void Remove(string id)
    {
        lock (turn)
        {
            File.Delete(Path.Combine(folder, id + ".zip"));
            Switch(id, true);
        }
    }

    /// <summary>
    /// Whether the next start sounds or looks different from this one.
    /// </summary>
    public static bool Waiting(List<Found> all)
    {
        static HashSet<(string, int)> Changing(IEnumerable<Mod?> mods) => mods.Where(m => m?.Changes == true).Select(m => (m!.Info.Id, m.Info.Version)).ToHashSet();
        return !Changing(active).SetEquals(Changing(all.Where(m => m.On).Select(m => m.Its)));
    }

    /// <summary>
    /// While the game runs with mods there is a file. If it is there at a start and nobody holds it, the game fell.
    /// On a phone it is away as long as the game is in the background: it may be ended there at any time.
    /// </summary>
    public static void Watch(bool on)
    {
        try
        {
            if (on && watch == null && (active == null || active.Count > 0)) // null: at the start
                watch = new FileStream(running, FileMode.Create, System.IO.FileAccess.Write, FileShare.None);
            else if (!on && watch != null && !blamed)
            {
                watch.Dispose();
                watch = null;
                File.Delete(running);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) // the game is open twice
        {
        }
    }

    private static bool Unfinished()
    {
        try
        {
            if (!File.Exists(running))
                return false;
            File.Open(running, FileMode.Open, System.IO.FileAccess.ReadWrite, FileShare.None).Dispose();
            return true;
        }
        catch (IOException) // the game is open twice
        {
            return false;
        }
    }

    /// <summary>
    /// No maze came out of the start, whatever the player does now: the next one is without mods. For the filter of a "catch", which only takes note.
    /// </summary>
    public static bool Blame()
    {
        blamed = true;
        return false;
    }
}
