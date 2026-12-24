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

    public static Plan GeneratePlan(int difficulty, Random random) => PlanGenerator.Generate(PlanSizes[difficulty], random, Argument("plan") is { } style && PlanGenerator.Styles.Contains(style) ? style : null);

    // ponytail: no doors, keys, wardrobes and ghost yet (LABGODOT-42)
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
                    X = column, Y = row,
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
            planWay = plan!.Way(new(x, z), plan.Goal).Select(s => new Vector2((float)s.X, (float)s.Z)).ToList();
        hint.Lay(planWay);
        minimap.Paint(plan!, planWay);
    }

    private void LayInPlan(Node3D lighter)
    {
        var others = lighters.Where(l => l != lighter).Select(l => new Vector2(l.Position.X, l.Position.Z)).Append(new Vector2(x, z)).ToList();
        var line = Enumerable.Range(0, 6).Select(_ => plan!.Corridors[lighterPlaces.Next(plan.Corridors.Count)].Line).Select(l => l[l.Count / 2])
            .Select(s => new Vector2((float)s.X, (float)s.Z)).MaxBy(s => others.Min(o => o.DistanceTo(s)));
        for (int i = 0; i < 40 && plan!.Distance(line.X, line.Y) < -0.2; i++) // not in the way
            line -= OutOfWall(line) * 0.03f;
        lighter.Rotation = new Vector3(0, (float)lighterPlaces.NextDouble() * Mathf.Tau, 0);
        Rest(lighter, new Vector3(line.X, 0, line.Y));
    }

    // ---- The check: walks to the goal and takes pictures on the way ----

    private float walkedPlan;
    private int planShots;
    private readonly HashSet<Room> seenRooms = new();

    private void WalkPlan(float dt, double delta)
    {
        shotAgo++;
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
                Slide(Vector2.Up.Rotated(i / 40 * 2.4f) * 0.2f);
                Expect(plan!.Distance(x, z) < -PlayerRadius + 0.02, $"in the wall at {x:0.0} {z:0.0}");
            }
            (x, z) = (homeX, homeZ);
        }
        if (time > 240)
        {
            GD.Print($"stuck at {x} {z}");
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
        LayPlanHint(true);
        if (planWay.Count < 2)
            return;
        var ahead = planWay[Math.Min(2, planWay.Count - 1)];
        yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(ahead.X - x, z - ahead.Y), Math.Min(1, 12 * dt));
        var before = new Vector2(x, z);
        Move(1, 0, true, dt);
        walkedPlan += before.DistanceTo(new Vector2(x, z));
    }

    private void FinishPlan(bool reached)
    {
        Expect(reached, "goal not reached");
        var times = checkTimes.Order().ToList();
        GD.Print($"PLAN {plan!.Style} {(failed.Count == 0 ? "ok" : "FAILED: " + string.Join(", ", failed.Take(3)))}, {time:0} s, frame {times.Average():0.0} ms, worst percent {times[times.Count * 99 / 100]:0.0} ms, {buildTime} ms to build");
        GetTree().Quit(failed.Count == 0 ? 0 : 1);
    }

    private long buildTime;
}
