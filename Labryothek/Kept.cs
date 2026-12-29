using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// A maze can be left at any time and gone on with later, also after the game has ended: how it stands is written down at every pause, and a phone
/// pauses the game before it goes into the background. There is room for one maze; the next one that is left takes its place.
/// </summary>
public partial class Main
{
    private const double WorthKeeping = 15; // seconds: for less no other maze is given up

    private KeptRun? resuming; // the next maze goes on from there
    private bool kept;         // the one that is kept is this one

    private void Keep()
    {
        // ponytail: not the old mazes of cells, and none that was begun by two; write their state down as well if somebody misses it
        if (plan == null || backdrop || Loading || counted || Together || learning || menu.Testing || autopilot || wonTime >= 0 || played < WorthKeeping || fixedRecord?.StartsWith("together") == true)
            return;
        CountRun(won: false); // up to here: nobody knows whether the player comes back
        // Caught already: as it will be in a moment. In a hiding place: in front of it
        bool lost = caughtTime >= 0, hides = game.PlayerHidden || hideTime >= 0;
        Spot Before(Node3D thing) => FrontOf(thing) is var front ? new(front.X, front.Z) : default;
        menu.Kept = new KeptRun
        {
            Code = code?.ToString(), Drawing = code == null ? drawing : null, File = mapFile, Own = (int)options["own"], Chapter = menu.Chapter, Record = fixedRecord,
            Run = run with { Seconds = played, Caught = caught },
            At = lost ? plan.Start : hides ? new(hideout.Front.X, hideout.Front.Z) : new(x, z),
            Yaw = lost ? LongestView(plan.Start).Yaw : yaw, Pitch = lost || hides ? 0 : pitch, Fuel = lost ? Math.Max(fuel, BurnSeconds / 2) : fuel,
            Keys = Enum.GetValues<KeyColor>().Where(game.HasKey).ToList(), Doors = Enumerable.Range(0, plan.Doors.Count).Where(i => plan.Doors[i].Open).ToList(), Shelves = plan.Shelves.Keys.ToList(),
            Pulled = plan.Riddle?.Pulled ?? 0, Homewards = plan.Homewards && !lost,
            Lighters = lighters.Select(Before).ToList(), Page = diaryPage != null ? Before(diaryPage) : null
        };
        kept = true;
    }

    /// <summary>
    /// This maze is finished or given up.
    /// </summary>
    private void DropKept()
    {
        if (kept)
            menu.Kept = null;
        kept = false;
    }

    private void Resume()
    {
        if (menu.Kept is not { } left || Loading)
            return;
        menu.ChooseAgain(left);
        resuming = left;
        Load(Play);
    }

    /// <summary>
    /// The maze stands and doors, books and shelves are as they were (<see cref="KeptRun.ApplyTo"/>): now the player and what lies around.
    /// </summary>
    private void GoOnWith(KeptRun left)
    {
        if (Free((float)left.At.X, (float)left.At.Z, PlayerRadius - 0.03f)) // else at the start
        {
            (x, z, yaw, pitch) = ((float)left.At.X, (float)left.At.Z, (float)left.Yaw, Mathf.Clamp((float)left.Pitch, -MaxPitch, MaxPitch));
            game.MovePlayerTo((int)x, (int)z);
        }
        fuel = Mathf.Clamp((float)left.Fuel, 0, BurnSeconds);
        foreach (var ghost in Ghosts)
            ghost.Reset(new(x, z));

        MazeMesh.Nook At(Spot front) => maze.Nooks.MinBy(n => new Vector2(n.Front.X - (float)front.X, n.Front.Z - (float)front.Z).Length())!;
        if (maze.Nooks.Count > 0)
            foreach (var (lighter, front) in lighters.Zip(left.Lighters))
                LayInto(lighter, At(front));
        if (diaryPage is { } page)
            if (left.Page is { } front)
            {
                var nook = At(front);
                page.Transform = new Transform3D(nook.Turn, nook.Place);
                fronts[page] = nook.Front;
            }
            else
            {
                page.QueueFree();
                diaryPage = null;
            }
        if (plan!.Homewards)
        {
            carries = true;
            goal.TakenBefore();
            wayHome = HomeLight();
        }
        ShowHint(false); // the map knows
    }
}

public partial class Menu
{
    public event Action? Resume;

    private KeptRun? kept;

    /// <summary>
    /// The maze that was left in the middle, or null.
    /// </summary>
    public KeptRun? Kept
    {
        get => kept;
        set
        {
            kept = value;
            options.SetText("run", "kept", value?.ToJson());
        }
    }

    /// <summary>
    /// Everything as it was chosen for this maze, so its best time and the next maze are the right ones.
    /// </summary>
    public void ChooseAgain(KeptRun left)
    {
        Tell(left.Chapter);
        if (left.Chapter >= 0)
            return;
        (options["own"], options["ghost"], options["difficulty"], options["realm"]) = (left.Own, (int)left.Run.Ghosts, left.Run.Difficulty, (int)left.Run.Realm);
        if (left.Own == 4)
            options.SetText("maps", "code", left.Code);
        else if (left.Own == 1)
            OwnFile = left.File;
    }

    private string LeftOff(KeptRun left) => Languages.Say("Left unfinished: {0}, {1}",
        left.Chapter >= 0 ? Languages.Say("Chapter {0}", left.Chapter + 1) : Tr(left.Maze is { } maze ? $"{Levels[maze.Difficulty]} {(maze.Tower ? "tower" : "maze")}" : "Own maze"), Time(left.Run.Seconds)[..^3]);
}
