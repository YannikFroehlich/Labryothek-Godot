using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// Playing on a ground plan of free shapes (<see cref="Plan"/>) instead of cells. Core and ghost still count in cells: they get a map with a
/// path wherever the player can stand, but walls, sight and ways come from the plan.
/// </summary>
public partial class Main
{
    private const float GoalNear = 0.75f;

    private Plan? plan; // null = a maze of cells
    private List<Vector2> planWay = new(); // the hint

    public static readonly int[] PlanSizes = { 26, 36, 46 }; // easy, medium, hard

    public static readonly int[] TowerSizes = { 20, 22, 24 }; // of each floor

    public static Plan GenerateTowerPlan(int difficulty, Random random) => PlanGenerator.GenerateTower(Towers[difficulty].floors, TowerSizes[difficulty], Towers[difficulty].keys, random);

    public static Plan GeneratePlan(int difficulty, Random random) => PlanGenerator.Generate(PlanSizes[difficulty], random, Argument("plan") is { } style && PlanGenerator.Styles.Contains(style) ? style : null, Difficulties[difficulty].keys);

    // Doors, keys, wardrobes and heights are not in there: they belong to the plan
    private static List<Cell> CellsOf(Plan plan)
    {
        var map = new List<Cell>();
        for (int column = 0; column <= plan.Wide; column++)
            for (int row = 0; row <= plan.Deep; row++)
            {
                bool rim = column == 0 || row == 0 || column >= (int)plan.Wide || row >= (int)plan.Deep;
                bool At(Spot spot) => ((int)spot.X, (int)spot.Z) == (column, row);
                map.Add(new Cell
                {
                    X = column, Y = row, Floor = plan.LevelAt(column + 0.5, row + 0.5),
                    Type = At(plan.Start) ? CellType.Start : At(plan.Goal) ? CellType.End : !rim && plan.Distance(column + 0.5, row + 0.5) < 0.5 ? CellType.Path : CellType.Wall
                });
            }
        return map;
    }

    /// <summary>
    /// One step, and out of the wall again: the player slides along it, whatever its shape.
    /// </summary>
    private void Slide(Vector2 step)
    {
        // In pieces shorter than the player, or a slow frame would carry them through a wall
        int parts = Mathf.CeilToInt(step.Length() / 0.15f);
        for (int part = 0; part < parts; part++)
        {
            var to = new Vector2(x, z) + step / parts;
            for (int i = 0; i < 6 && plan!.Distance(to.X, to.Y) + PlayerRadius is > 0.0005 and var deep; i++)
                to += OutOfWall(to) * (float)deep;
            if (plan!.Distance(to.X, to.Y) + PlayerRadius < 0.01)
                (x, z) = (to.X, to.Y);
        }
    }

    private Vector2 OutOfWall(Vector2 at)
    {
        const float by = 0.04f;
        return -new Vector2((float)(plan!.Distance(at.X + by, at.Y) - plan.Distance(at.X - by, at.Y)), (float)(plan.Distance(at.X, at.Y + by) - plan.Distance(at.X, at.Y - by))).Normalized();
    }

    /// <summary>
    /// The way one sees farthest from a place.
    /// </summary>
    private (float Yaw, float Far) LongestView(Spot from)
    {
        var best = (Yaw: 0f, Far: 0f);
        for (int i = 0; i < 48; i++)
        {
            float turn = i * Mathf.Tau / 48, far = 0;
            while (far < 14 && plan!.Distance(from.X + Mathf.Sin(turn) * far, from.Z - Mathf.Cos(turn) * far) < -0.25)
                far += 0.2f;
            if (far > best.Far)
                best = (turn, far);
        }
        return best;
    }

    private void LayPlanHint(bool on)
    {
        var here = new Vector2(x, z);
        int next = planWay.Count == 0 ? -1 : Enumerable.Range(0, Math.Min(12, planWay.Count)).MinBy(i => planWay[i].DistanceTo(here));
        if (!on)
            planWay = new();
        else if (next >= 0 && planWay[next].DistanceTo(here) < 0.9f)
            planWay.RemoveRange(0, next); // still on it
        else
            planWay = plan!.WayOn(new(x, z), game.HasKey).Select(s => new Vector2((float)s.X, (float)s.Z)).ToList();
        hint.Lay(planWay, FloorAt);
        minimap.Paint(plan!, planWay, game.HasKey, shownLevel = plan!.LevelAt(x, z));
    }

    private Block? DoorBlockAhead()
    {
        for (float far = 0.35f; far < 1.35f; far += 0.1f) // a door is 0.2 deep
        {
            var at = new Spot(x + Mathf.Sin(yaw) * far, z - Mathf.Cos(yaw) * far);
            if (plan!.Distance(at.X, at.Z) > 0)
                return plan.Doors.FirstOrDefault(d => !d.Open && d.Distance(at) < 0.06); // the first thing in the way
        }
        return null;
    }

    private (Vector3 Inside, Vector3 Front, float Yaw, MazeMesh.WardrobeDoors? Doors)? WardrobeNear()
    {
        if (plan == null)
            return maze.Wardrobes.TryGetValue((game.Player.X, game.Player.Y), out var here) ? (here.Inside, here.Front, here.Yaw, here.Doors) : null;
        foreach (var one in maze.Wardrobes.Values)
            if (new Vector2(one.Front.X - x, one.Front.Z - z).Length() < 0.75f)
                return (one.Inside, one.Front, one.Yaw, one.Doors);
        return null;
    }

    // ---- Bookcases that move ----

    private readonly Dictionary<int, Node3D> shelvesInPlan = new(); // by the corridor they close

    private void StandShelf(Node3D shelf, Block block) => shelf.Transform = new Transform3D(new Basis(Vector3.Up, Locks.Across(block)).ScaledLocal(new Vector3((float)block.Wide * 2, 1, 1)), new Vector3((float)block.At.X, FloorAt((float)block.At.X, (float)block.At.Z), (float)block.At.Z));

    /// <summary>
    /// As <see cref="ShiftOne"/>, across corridors of any shape.
    /// </summary>
    private bool ShiftInPlan()
    {
        if (Ghosts.Any(g => g.Mood is GhostMood.Hunting or GhostMood.Searching))
            return false;
        bool Hidden(Block block)
        {
            var away = new Vector2((float)block.At.X - x, (float)block.At.Z - z);
            if (away.Length() < ShiftNear || PartnerNear(block) || Ghosts.Any(g => (g.HomeSpot - block.At).Length < 1 || block.Distance(new(g.X, g.Z)) < 1.2))
                return false;
            if (away.Normalized().Dot(new Vector2(Mathf.Sin(yaw), -Mathf.Cos(yaw))) < -0.1f) // behind the player
                return true;
            Spot way = block.Way, aside = new(-way.Z, way.X), eye = new(Head.X, Head.Y);
            return !new[] { -0.65, 0.65 }.Any(a => new[] { -0.6, 0, 0.6 }.Any(b => plan!.Clear(eye, block.At + way * a + aside * (b * block.Wide))));
        }
        bool Empty(Block block) => !maze.Decor.LightNear(new Vector3((float)block.At.X, FloorAt((float)block.At.X, (float)block.At.Z), (float)block.At.Z), 0.95f) && lighters.Append(diaryPage).Concat(riddleThings).OfType<Node3D>().All(l => FrontOf(l) is var f && block.Distance(new(f.X, f.Z)) > 0.4);

        var from = plan!.Shelves.Where(s => Hidden(s.Value)).OrderBy(_ => shiftPlaces.Next()).Select(s => s.Key).FirstOrDefault(-1);
        if (from < 0)
            return false;
        var near = Enumerable.Range(0, plan.Corridors.Count).Where(c => plan.Across(c) is { } block && new Vector2((float)block.At.X - x, (float)block.At.Z - z).Length() < ShiftFar && Hidden(block) && Empty(block));
        foreach (int to in near.OrderBy(_ => shiftPlaces.Next()).Take(6).ToList())
            if (MoveShelf(from, to))
            {
                if (Together)
                    Rpc(MethodName.ShelfMoved, from, to);
                shiftsSeen++;
                return true;
            }
        return false;
    }

    private bool MoveShelf(int from, int to)
    {
        if (!plan!.MoveShelf(from, to))
            return false;
        shelvesInPlan.Remove(from, out var shelf);
        StandShelf(shelvesInPlan[to] = shelf!, plan.Shelves[to]);
        foreach (var ghost in Ghosts)
            ghost.WayClosed(plan.Shelves[to].At);
        planWay.Clear();
        ShowHint(hintWay != null);
        Shifted(shelf!.Position);
        return true;
    }

    // ---- The check: walks to the goal and takes pictures on the way ----

    private float walkedPlan;
    private int planShots, doorsShot, keysShot, shiftsSeen;
    private int stairShots;
    private bool hid, hidBefore, underTable;
    private readonly HashSet<Room> seenRooms = new();

    private readonly List<double> roomTimes = new(), frameTimes = new(); // ms for the graphics card in the rooms, and between two pictures anywhere

    /// <summary>
    /// With "--rooms=1": a picture of every room from its edge and of one piece of furniture of each kind, then the end.
    /// </summary>
    private void TourRooms()
    {
        var rooms = plan!.Rooms.Where(r => plan.Themes.ContainsKey(r)).ToList();
        var things = plan.Things.Where(t => t.Block != null).DistinctBy(t => t.Kind).ToList();
        game.Ghost = null;
        figure!.Visible = false;
        notice.Stop();
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        if (shotAgo is > 15 and < 40 && planShots > 0 && planShots <= rooms.Count)
            roomTimes.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid()));
        if (shotAgo is > 15 and < 40 && planShots > 0)
            frameTimes.Add(GetProcessDeltaTime() * 1000 / Engine.TimeScale);
        if (shotAgo == 40 && planShots > 0) // the eyes got used to it
        {
            _ = Shot(planShots <= rooms.Count ? $"room{planShots:00}_{plan.Themes[rooms[planShots - 1]]}" : $"thing_{things[planShots - rooms.Count - 1].Kind}");
            shotAgo = 41;
        }
        if (shotAgo < 45)
            return;
        if (planShots >= rooms.Count && planShots < rooms.Count + things.Count)
        {
            var thing = things[planShots++ - rooms.Count];
            var place = new Vector2((float)thing.At.X, (float)thing.At.Z);
            var stand = new[] { 0.45f, -0.45f, 0.9f, -0.9f, 0, 1.6f, -1.6f, 3 }.SelectMany(turn => new[] { 1.1f, 0.9f }.Select(far => place + Vector2.Right.Rotated((float)thing.Turn + turn) * far))
                .Where(p => Free(p.X, p.Y)).DefaultIfEmpty(place).First();
            (x, z, pitch) = (stand.X, stand.Y, -0.5f);
            yaw = Mathf.Atan2(place.X - x, z - place.Y);
            shotAgo = 0;
            return;
        }
        if (planShots == rooms.Count + things.Count)
        {
            planShots++; // once
            GD.Print($"GPU {roomTimes.Average():0.00} ms on average, {roomTimes.Max():0.00} at most, {1000 / frameTimes.Average():0} FPS, slowest 5 percent {1000 / frameTimes.Order().ElementAt(frameTimes.Count * 95 / 100):0}");
            GetTree().CreateTimer(0.3).Timeout += () => GetTree().Quit();
            return;
        }
        if (stairShots < plan.Flights.Count * 3) // from below, from above and on them
        {
            var flight = plan.Flights[stairShots / 3];
            bool down = stairShots % 3 == 1;
            var place = flight.At + flight.Way * (stairShots % 3 switch { 0 => -3.6, 1 => 3.6, _ => -1 });
            (x, z, pitch) = ((float)place.X, (float)place.Z, down ? -0.35f : 0.22f);
            yaw = Mathf.Atan2((float)flight.Way.X, -(float)flight.Way.Z) + (down ? Mathf.Pi : 0);
            string name = $"stairs{stairShots++}";
            ShowHint(true);
            shotAgo = 0;
            GetTree().CreateTimer(0.6).Timeout += () => _ = Shot(name);
            return;
        }
        if (planShots > rooms.Count + things.Count)
            return;
        var room = rooms[planShots++];
        var middle = new Vector2((float)room.Middle.X, (float)room.Middle.Z);
        var from = Enumerable.Range(0, 32).SelectMany(i => Enumerable.Range(0, 12).Select(far => middle + Vector2.Up.Rotated(i * Mathf.Tau / 32) * (0.8f + 0.3f * far)))
            .Where(p => room.Distance(new(p.X, p.Y)) < 0.1 && plan.Distance(p.X, p.Y) < -0.42 && plan.Clear(new(p.X, p.Y), room.Middle)).DefaultIfEmpty(middle).MaxBy(p => p.DistanceTo(middle));
        (x, z, pitch) = (from.X, from.Y, -0.08f);
        yaw = Mathf.Atan2(middle.X - x, z - middle.Y);
        shotAgo = 0;
    }

    private void WalkPlan(float dt, double delta)
    {
        shotAgo++;
        if (Argument("rooms") != null)
        {
            TourRooms();
            return;
        }
        if (planShots == 0)
        {
            Engine.TimeScale = 3;
            notice.Stop();
            planShots++;
            ShowHint(true);
            // Pressed against the walls from everywhere: never into one
            var (homeX, homeZ) = (x, z);
            var random = new Random(1);
            for (int i = 0; i < 4000; i++)
            {
                if (i % 40 == 0)
                {
                    var line = plan!.Corridors[random.Next(plan.Corridors.Count)].Line;
                    (x, z) = ((float)line[line.Count / 2].X, (float)line[line.Count / 2].Z);
                }
                if (plan!.Distance(x, z) > -PlayerRadius + 0.02) // where a bookcase stands
                    continue;
                Slide(Vector2.Up.Rotated(i / 40 * 2.4f) * 0.2f);
                Expect(plan!.Distance(x, z) < -PlayerRadius + 0.02, $"in the wall at {x:0.0} {z:0.0}");
            }
            (x, z) = (homeX, homeZ);
            if (Argument("dark") != null) // how it looks without the torch
                fuel = 0;
            locks.DoorOpens += _ => doorsOpened++;
            // Into the first wardrobe
            var wardrobe = maze.Wardrobes.Values.First();
            (x, z, yaw) = (wardrobe.Front.X, wardrobe.Front.Z, wardrobe.Yaw + Mathf.Pi);
            _ = Shot("wardrobe");
            ToggleHide();
            Expect(hideTime >= 0, "no wardrobe at hand");
            return;
        }
        if (game.PlayerHidden)
        {
            _ = Shot(underTable ? "under" : "inside");
            hid = true;
            float came = hideout.Yaw;
            if (underTable)
            {
                yaw = came + Mathf.Pi; // turned round, out on the other side
                GetTree().CreateTimer(0.7).Timeout += () => _ = Shot("crawl_out");
            }
            ToggleHide();
            var over = new Vector2(hideout.Inside.X, hideout.Inside.Z) - 0.9f * new Vector2(Mathf.Sin(came), -Mathf.Cos(came));
            Expect(!underTable || !Free(over.X, over.Y) || Mathf.Abs(Mathf.AngleDifference(hideout.Yaw, yaw)) < 0.7f, "crawls out where it came in, not where it looks");
            return;
        }
        if (hid && !hidBefore)
        {
            hidBefore = true;
            if (plan!.Things.FirstOrDefault(t => t.Kind == "roundtable") is { } table)
            {
                var middle = new Vector2((float)table.At.X, (float)table.At.Z);
                var way = Enumerable.Range(0, 24).Select(i => Vector2.Up.Rotated(i * Mathf.Tau / 24)).FirstOrDefault(w => Free(middle.X + 0.8f * w.X, middle.Y + 0.8f * w.Y));
                (x, z, yaw, pitch) = (middle.X + 0.8f * way.X, middle.Y + 0.8f * way.Y, Mathf.Atan2(-way.X, way.Y), -0.3f);
                Expect(TableAhead() != null, "no hiding under the table");
                _ = Shot("table");
                hidBefore = false;
                hid = true;
                if (way != default && !underTable)
                {
                    underTable = true;
                    ToggleHide();
                    foreach (float when in new[] { 0.35f, 0.75f, 1.1f })
                        GetTree().CreateTimer(when).Timeout += () => _ = Shot($"crawl_in{when * 100:000}");
                    return;
                }
                (hidBefore, pitch) = (true, 0);
            }
            Expect(plan!.Distance(x, z) < -PlayerRadius + 0.02, "steps out of the wardrobe into a wall");
            PutPlayerAtStart();
        }
        if (caught >= 3 && game.Ghost != null) // it goes on alone, to see that the goal can be reached
        {
            game.Ghost = null;
            figure!.Visible = false;
        }
        if (game.Ghost is { } ghost && !ghostShot && ghost.Sees(x, z, false) && new Vector2((float)ghost.X - x, (float)ghost.Z - z).Length() is > 1 and < 4)
        {
            ghostShot = true;
            yaw = Mathf.Atan2((float)ghost.X - x, z - (float)ghost.Z);
            _ = Shot("ghost");
            return;
        }
        nextShift = Math.Min(nextShift, 3);
        if (time > (Argument("most") is { } most ? float.Parse(most) : 240))
        {
            GD.Print($"PLAN stuck at {x} {z} yaw {yaw}, wall {plan!.Distance(x, z)}, near {BookNear()}, shot {shotAgo}, way {string.Join(" ", planWay.Take(4))}, things {string.Join(" ", plan.Things.Where(t => (t.At - new Spot(x, z)).Length < 2).Select(t => $"{t.Kind} {t.At.X:0.0}/{t.At.Z:0.0}"))}, free to {string.Join(" ", Enumerable.Range(0, 12).Where(i => Free(x + 0.1f * Mathf.Sin(i * 0.5236f), z - 0.1f * Mathf.Cos(i * 0.5236f))))}");
            FinishPlan(false);
            return;
        }
        if (shotAgo > 3)
            checkTimes.Add(delta * 1000 / Engine.TimeScale);
        var room = plan!.RoomAt(x, z);
        if (room != null ? new Vector2(x - (float)room.Middle.X, z - (float)room.Middle.Z).Length() < room.Wide * 0.8 && seenRooms.Add(room) : walkedPlan > 9)
        {
            walkedPlan = 0;
            if (room != null)
                yaw = LongestView(new(x, z)).Yaw;
            _ = Shot($"walk{planShots++:00}{(room == null ? "" : "_" + room.Shape + (room.Tall ? "_tall" : ""))}");
            return;
        }
        if (shotAgo < 3) // the picture is taken at the end of the frame
            return;
        if (taking >= 0)
            return;
        foreach (var key in locks.Keys)
            if (new Vector2(key.Front.X - x, key.Front.Z - z).Length() < 0.35f)
            {
                yaw = Mathf.Atan2(key.At.X - x, z - key.At.Z);
                if (keysShot++ < 3)
                    _ = Shot($"key{keysShot}");
                Expect(KeyNear() != null, "a key out of reach");
                Interact();
                return;
            }
        if (BookNear() is { } riddleBook && plan.Riddle!.Books[plan.Riddle.Pulled].Sign == riddleBook)
        {
            _ = Shot($"riddle{plan.Riddle.Pulled}");
            Interact();
            return;
        }
        LayPlanHint(true);
        if (planWay.Count < 2)
            return;
        // Not through a corner: pressed straight against its wall nobody gets on
        var ahead = planWay.Take(3).Reverse().Where(p => plan.Clear(new(x, z), new(p.X, p.Y))).DefaultIfEmpty(planWay[1]).First();
        yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(ahead.X - x, z - ahead.Y), Math.Min(1, 12 * dt));
        if (DoorAhead() is { } door)
        {
            if (doorsShot++ == 0)
                _ = Shot("door");
            Expect(game.HasKey(door.KeyColor), "the way leads to a door without its key");
            Interact();
            return;
        }
        var before = new Vector2(x, z);
        Move(1, 0, true, dt);
        walkedPlan += before.DistanceTo(new Vector2(x, z));
    }

    private void FinishPlan(bool reached)
    {
        Expect(reached, $"goal not reached, at {x:0.0} {z:0.0}, on to {string.Join(" ", plan!.WayOn(new(x, z), game.HasKey).Take(3).Select(s => $"{s.X:0.0}/{s.Z:0.0}"))}, busy {Busy} {taking} {relight} {caughtTime} {InMenu}, books {string.Join(" ", plan.Riddle?.Books.Select(b => $"{b.Nook.Front.X:0.0}/{b.Nook.Front.Z:0.0}") ?? Array.Empty<string>())}");
        Expect(doorsOpened == plan!.Doors.Count(d => d.Open) && plan.Keys.Count == (tower ? Towers[(int)options["difficulty"]].keys : Difficulties[(int)options["difficulty"]].keys), "keys and doors");
        Expect(hid, "not hidden");
        Expect(plan.Riddle is not { Solved: false } || plan.Secret == null, "round the riddle");
        var times = checkTimes.Order().ToList();
        GD.Print($"PLAN {plan!.Style} {(failed.Count == 0 ? "ok" : "FAILED: " + string.Join(", ", failed.Take(3)))}, {time:0} s, {doorsOpened} of {plan.Doors.Count} doors, riddle {plan.Riddle?.Pulled}, {Realm}, caught {caught}, ghost seen {ghostShot}, {shiftsSeen} shifts, frame {times.Average():0.0} ms, worst percent {times[times.Count * 99 / 100]:0.0} ms, {buildTime} ms to build");
        GetTree().Quit(failed.Count == 0 ? 0 : 1);
    }

    private long buildTime;
}
