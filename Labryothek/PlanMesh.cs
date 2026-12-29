using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The same bookcases, stones and planks along walls of any shape (<see cref="Plan"/>). Every straight piece of a wall gets one of the walls
/// the cells have, stretched to its length; where the wall comes forward round a corner, a post fills the gap.
/// </summary>
public partial class MazeMesh
{
    private enum Look { Shelves, Stone, Panels, Timber, Paper, Pillar, Stairs } // Pillar = plain, behind the foot of an arch

    private sealed record Piece(Vector2 From, Vector2 To, int Level, float LeftGap, float RightGap, Look Look, bool Outer)
    {
        public float Length => From.DistanceTo(To);
        public Vector2 Middle => (From + To) / 2;
        public float Base { get; init; } // how high its floor lies
    }

    public MazeMesh(Plan plan, Node3D parent)
    {
        (this.plan, game, cells, level) = (plan, null!, new(), parent);
        Decor = new Decor { Ground = (x, z) => (float)plan.FloorAt(x, z) };
    }

    private readonly Plan? plan;

    /// <summary>
    /// The cellar is of stone, the attic of timber and boards, the observatory has stars on its walls and a roof of glass.
    /// </summary>
    public Realm Realm { get; init; }

    private IEnumerable<int> BuildPlan(Plan plan)
    {
        var parent = level;
        var tall = new Plan(plan.Style, plan.Wide, plan.Deep, plan.Rooms.Where(r => r.Tall).ToList(), Array.Empty<Spot>(), Array.Empty<Corridor>(), plan.Start, plan.Goal);
        var noise = new FastNoiseLite { Frequency = 0.11f, Seed = (int)(plan.Start.X * 100 + plan.Goal.Z * 1000) };
        Look LookAt(Vector2 at)
        {
            if (Realm == Realm.Observatory)
                return noise.GetNoise2D(at.X * 1.4f, at.Y * 1.4f) switch { > 0.2f => Look.Shelves, < -0.3f => Look.Panels, _ => Look.Paper };
            if (Realm != Realm.Library)
            {
                float which = noise.GetNoise2D(at.X * 1.6f, at.Y * 1.6f);
                return Realm == Realm.Cellar ? which > 0.24f ? Look.Shelves : Look.Stone : which > 0.3f ? Look.Shelves : which < -0.34f ? Look.Panels : Look.Timber;
            }
            if (plan.Rooms.Select((room, i) => (room, i)).FirstOrDefault(r => r.room.Distance(new(at.X, at.Y)) < 0.3) is { room: not null } inside)
            {
                bool one = inside.i % 2 == 0;
                return plan.Themes.GetValueOrDefault(inside.room) switch // a room is of one kind, one that suits it
                {
                    RoomTheme.Fireside => one ? Look.Timber : Look.Panels, RoomTheme.Garden => one ? Look.Stone : Look.Timber,
                    RoomTheme.Study => one ? Look.Paper : Look.Panels, RoomTheme.Statues => one ? Look.Paper : Look.Stone, _ => Look.Shelves
                };
            }
            bool other = noise.GetNoise2D(at.X + 300, at.Y) > 0;
            return noise.GetNoise2D(at.X, at.Y) switch { > 0.2f => other ? Look.Stone : Look.Timber, < -0.2f => other ? Look.Paper : Look.Panels, _ => Look.Shelves };
        }

        var pieces = Cut(plan, 0, LookAt).Concat(Cut(tall, 1, LookAt)).SelectMany(p => OnFloors(plan, p)).ToLookup(p => ChunkAt(p.Middle));
        var flights = plan.Flights.ToLookup(f => ChunkAt(Flat(f.At)));
        var posts = Corners(plan, 0).Concat(Corners(tall, 1)).ToLookup(p => ChunkAt(p.At));
        var beams = Beams(plan).ToLookup(b => ChunkAt(new Vector2(b.At.Origin.X, b.At.Origin.Z)));
        yield return 0;
        Pieces();
        yield return 0;
        for (int chunkX = 0; chunkX * ChunkSize < plan.Wide; chunkX++)
            for (int chunkZ = 0; chunkZ * ChunkSize < plan.Deep; chunkZ++)
            {
                random = new Random(chunkX * 7919 + chunkZ);
                carpenter = new Carpenter(random);
                (books, lying) = (new Books(), new Books(lying: true));
                loose.Clear();
                bool any = false;
                for (int cellX = chunkX * ChunkSize; cellX < (chunkX + 1) * ChunkSize; cellX++)
                    for (int cellZ = chunkZ * ChunkSize; cellZ < (chunkZ + 1) * ChunkSize; cellZ++)
                        if (plan.Distance(cellX + 0.5, cellZ + 0.5) < 0.95)
                        {
                            any = true;
                            var over = plan.FlightAt(cellX + 0.5, cellZ + 0.5);
                            int storey = over?.Level + 1 ?? plan.LevelAt(cellX + 0.5, cellZ + 0.5); // stairs have the ceiling of the floor they lead to
                            if (over == null && Realm == Realm.Attic)
                                Boards(cellX, cellZ);
                            else if (over == null && Realm == Realm.Observatory)
                                carpenter.Box(StarFloor, Transform3D.Identity, new(cellX, storey * Height - 0.1f, cellZ), new(cellX + 1, storey * Height, cellZ + 1), 0, 1, 0);
                            else if (over == null)
                                Floor(new Cell { X = cellX, Y = cellZ, Level = storey });
                            Planks(cellX, cellZ, tall, storey * Height);
                        }
                if (!any && !flights.Contains((chunkX, chunkZ)))
                    continue;
                foreach (var flight in flights[(chunkX, chunkZ)])
                    Stairs(flight);
                foreach (var piece in pieces[(chunkX, chunkZ)])
                    Stand(piece, plan);
                foreach (var post in posts[(chunkX, chunkZ)])
                    CornerPost(post.At, post.Ahead, post.Turn, post.Level);
                foreach (var (at, half, arch) in beams[(chunkX, chunkZ)])
                    if (arch)
                        Arch(at, half);
                    else if (Realm == Realm.Observatory)
                        carpenter.Box(Iron, at, new(-half - 0.2f, Height - 0.06f, -0.03f), new(half + 0.2f, Height + 0.02f, 0.03f), 0, 1, 0.008f);
                    else
                        carpenter.Box(Timbers, at, new(-half - 0.2f, Height - 0.13f, -0.07f), new(half + 0.2f, Height + 0.02f, 0.07f), 0, Between(0.6f, 0.8f), 0.012f);
                bool Here(Block block) => ChunkAt(Flat(block.At)) == (chunkX, chunkZ);
                foreach (var door in plan.Doors.Where(Here))
                    BesideDoor(door);
                for (int i = 0; i < plan.Wardrobes.Count; i++)
                    if (plan.Wardrobes[i] is var one && Here(one))
                    {
                        var outwards = new Vector3((float)one.Way.X, 0, (float)one.Way.Z);
                        Wardrobe((i, -1), On(one.At) - outwards * (float)one.Deep, outwards, parent);
                    }
                foreach (var thing in plan.Things.Where(t => ChunkAt(Flat(t.At)) == (chunkX, chunkZ)))
                    Stand(thing, plan.RoomAt(thing.At.X, thing.At.Z)?.Tall == true, parent);
                carpenter.Place(parent);
                var area = new Rect2(chunkX * ChunkSize, chunkZ * ChunkSize, ChunkSize, ChunkSize);
                if (books.Count > 0)
                {
                    var many = books.Build();
                    parent.AddChild(many);
                    Decor.Loose(many.Multimesh, loose);
                    shelves.Add((area, many));
                }
                if (lying.Count > 0)
                {
                    shelves.Add((area, lying.Build()));
                    parent.AddChild(shelves[^1].books);
                }
                yield return 0;
            }
        AddOccluder(parent);
        parent.AddChild(Decor);
    }

    /// <summary>
    /// The floor of the attic, one square of it: worn boards, every one a little different.
    /// </summary>
    private void Boards(int x, int z)
    {
        var at = new Transform3D(Basis.Identity, new Vector3(x, 0, z));
        const int boards = 5;
        carpenter.Box(Oak, at, new(0, -0.1f, 0), new(1, -0.03f, 1), 0, 0.2f, 0); // dark between them
        for (int i = 0; i < boards; i++)
        {
            float from = i / (float)boards + 0.004f, to = (i + 1) / (float)boards - 0.004f, end = Between(0.15f, 0.85f), high = Between(-0.008f, 0.002f);
            foreach (var (left, right) in (x + i * 3) % 4 == 0 ? new[] { (0f, end - 0.003f), (end + 0.003f, 1f) } : new[] { (0f, 1f) }) // where two boards meet
                carpenter.Box(Oak, at, new(left, -0.05f, from), new(right, high, to), 0, Between(0.72f, 1), 0.004f);
        }
    }

    private static (int, int) ChunkAt(Vector2 at) => ((int)at.X / ChunkSize, (int)at.Y / ChunkSize);

    private static Vector2 Flat(Spot at) => new((float)at.X, (float)at.Z);

    /// <summary>
    /// The straight pieces of all walls. Their right side is the one the walkable part lies on when one looks along them, as in <see cref="Wall"/>.
    /// </summary>
    private static IEnumerable<Piece> Cut(Plan plan, int level, Func<Vector2, Look> look)
    {
        foreach (var (wall, forward) in Rounds(plan))
            for (int i = 0; i < wall.Count; i++)
            {
                Vector2 from = wall[i], to = wall[(i + 1) % wall.Count], middle = (from + to) / 2, inwards = Inwards(from, to);
                float before = Gap(wall, i), after = Gap(wall, (i + 1) % wall.Count);
                var behind = middle - inwards * 2.2f;
                bool outer = behind.X < 0.6f || behind.Y < 0.6f || behind.X > plan.Wide - 0.6 || behind.Y > plan.Deep - 0.6;
                var way = (to - from).Normalized();
                float length = from.DistanceTo(to), gone = 0;
                // Behind the pillar of an arch the wall is plain; what is left to both sides goes on as it was
                if (level == 0)
                    foreach (float foot in plan.Pillars.Select(p => Flat(p.At)).Where(p => p.DistanceTo(middle) < length / 2 + 0.6f && Mathf.Abs((p - from).Cross(way)) < 0.36f).Select(p => (p - from).Dot(way)).Order())
                    {
                        float start = Math.Max(foot - 0.27f, gone), end = Math.Min(foot + 0.27f, length);
                        if (end - start < 0.02f)
                            continue;
                        if (start - gone < 0.12f)
                            start = gone;
                        if (length - end < 0.12f)
                            end = length;
                        if (start > gone)
                            yield return new(from + way * gone, from + way * start, level, gone == 0 ? before : 0, 0, look(middle), outer);
                        yield return new(from + way * start, from + way * end, level, start == 0 ? before : 0, end >= length ? after : 0, Look.Pillar, false);
                        gone = end;
                    }
                if (length - gone > 0.01f)
                    yield return new(from + way * gone, to, level, gone == 0 ? before : 0, after, look(middle), outer);
            }
    }

    /// <summary>
    /// Every round in the order that has the walkable part on the side the walls face.
    /// </summary>
    private static IEnumerable<(List<Vector2> wall, bool forward)> Rounds(Plan plan)
    {
        foreach (var round in plan.Walls)
        {
            var wall = round.Select(Flat).ToList();
            int longest = Enumerable.Range(0, wall.Count).MaxBy(i => wall[i].DistanceTo(wall[(i + 1) % wall.Count]));
            Vector2 a = wall[longest], b = wall[(longest + 1) % wall.Count], probe = (a + b) / 2 + Inwards(a, b) * 0.12f;
            bool forward = plan.Distance(probe.X, probe.Y) < 0;
            if (!forward)
                wall.Reverse();
            yield return (wall, forward);
        }
    }

    /// <summary>
    /// Out of a wall that runs from one point to the other (x to the right, y down on the map).
    /// </summary>
    private static Vector2 Inwards(Vector2 from, Vector2 to) => new Vector2(-(to.Y - from.Y), to.X - from.X).Normalized();

    /// <summary>
    /// How much a piece has to end before its corner, because the bookcase round the corner needs the room behind it.
    /// </summary>
    private static float Gap(List<Vector2> wall, int corner)
    {
        float turn = TurnAt(wall, corner);
        return turn > 0.02f ? Math.Min(Depth * Mathf.Tan(Math.Min(turn, 2) / 2), 0.4f) : 0;
    }

    /// <summary>
    /// How far the wall turns at a corner; more than 0 where the wall comes forward.
    /// </summary>
    private static float TurnAt(List<Vector2> wall, int corner)
    {
        Vector2 before = wall[(corner + wall.Count - 1) % wall.Count], at = wall[corner], after = wall[(corner + 1) % wall.Count];
        return -(at - before).AngleTo(after - at);
    }

    private IEnumerable<(Vector2 At, Vector2 Ahead, float Turn, int Level)> Corners(Plan plan, int level)
    {
        foreach (var (wall, _) in Rounds(plan))
            for (int i = 0; i < wall.Count; i++)
                if (TurnAt(wall, i) is > 0.02f and var turn)
                {
                    Vector2 before = wall[(i + wall.Count - 1) % wall.Count], after = wall[(i + 1) % wall.Count];
                    yield return (wall[i], (Inwards(before, wall[i]) + Inwards(wall[i], after)).Normalized(), turn, level);
                }
    }

    /// <summary>
    /// In front of the gap between two pieces round a corner.
    /// </summary>
    private void CornerPost(Vector2 corner, Vector2 ahead, float turn, int storey)
    {
        float gap = Math.Min(Depth * Mathf.Tan(Math.Min(turn, 2) / 2), 0.4f), half = gap * Mathf.Cos(turn / 2), back = gap * Mathf.Sin(turn / 2), shade = Between(0.85f, 1.05f);
        var outwards = new Vector3(ahead.X, 0, ahead.Y);
        var at = new Transform3D(new Basis(Vector3.Up.Cross(outwards), Vector3.Up, outwards), new Vector3(corner.X, plan!.LevelAt(corner.X, corner.Y) * Height + storey * Height, corner.Y));
        carpenter.Box(Wood, at, new(-half - 0.012f, 0, -back - 0.2f), new(half + 0.012f, Height, -back + 0.012f), 1, shade, 0.008f);
        if (turn < 0.7f)
            return;
        // A sharp corner: a slender column stands before it, to its very edge
        for (int i = 0; i < 3; i++)
        {
            var turned = at * new Transform3D(new Basis(Vector3.Up, i * Mathf.Pi / 6), new Vector3(0, 0, -back / 2 - 0.02f));
            float thick = Math.Min(0.085f, back / 2 + 0.03f);
            carpenter.Box(Wood, turned, new(-thick, 0.14f, -thick), new(thick, Top - 0.06f, thick), 1, shade * 1.05f, 0.01f);
            carpenter.Box(Wood, turned, new(-thick - 0.03f, 0, -thick - 0.03f), new(thick + 0.03f, 0.14f, thick + 0.03f), 0, shade * 0.9f, 0.014f);
            carpenter.Box(Wood, turned, new(-thick - 0.03f, Top - 0.08f, -thick - 0.03f), new(thick + 0.03f, Height, thick + 0.03f), 0, shade, 0.014f);
        }
    }

    /// <summary>
    /// One piece of a wall.
    /// </summary>
    private void Stand(Piece piece, Plan plan)
    {
        float length = piece.Length, wide = length - piece.LeftGap - piece.RightGap;
        if (wide < 0.03f)
            return;
        // Local: as in Wall, with the middle at x = 0.5, whatever the length
        var along = (piece.To - piece.From) / length;
        var at = new Transform3D(new Basis(new Vector3(along.X, 0, along.Y), Vector3.Up, new Vector3(along.X, 0, along.Y).Cross(Vector3.Up)), Vector3.Zero);
        float left = 0.5f - length / 2 + piece.LeftGap, right = 0.5f + length / 2 - piece.RightGap;
        at.Origin = new Vector3(piece.Middle.X, piece.Base + piece.Level * Height, piece.Middle.Y) - at.Basis.X * 0.5f;
        bool low = piece.Level == 0;

        foreach (var (cornerX, cornerY) in new[] { (left, 0f), (right, 0f), (right, Height), (left, Height) })
            hiding.Add(at * new Vector3(cornerX, cornerY, -Depth - 0.01f));

        if (piece.Look == Look.Pillar)
        {
            Masonry(at, left, right);
            return;
        }
        float shade = Between(0.85f, 1.1f);
        if (piece.Look == Look.Stairs)
        {
            carpenter.Box(Wood, at, new(left, 0, -0.06f), new(right, Plinth, 0.015f), 0, shade * 0.9f);
            carpenter.Box(Wood, at, new(left, Top, -0.06f), new(right, Height, 0.03f), 0, shade, 0.008f);
            if (wide < 0.28f)
                carpenter.Box(Wood, at, new(left, 0, -0.1f), new(right, Top + 0.05f, 0), 1, shade);
            else
                Panelling(at, left, right, shade);
            if (!low && wide > 0.7f && random.Next(100) < 45)
                Painting(at, left, right, true);
            return;
        }
        var place = new Spot(piece.Middle.X, piece.Middle.Y);
        bool behind = low && plan.Wardrobes.Concat(plan.Things.Where(t => t.Block is { Low: false } && t.Kind != "column" || t.Kind == "ladder").Select(t => t.Block!)).Any(b => b.Distance(place) < piece.Length / 2 + 0.1);
        bool nook = low && plan.Nooks.Any(n => (n.Wall - place).Length < 0.05);
        bool shelf = low && plan.ShelfPlaces.Any(s => s.Distance(place) < length / 2 + 0.05); // a bookcase may stand before it
        if (!nook && !shelf && piece.Outer && length > 0.8f && !behind && Decor.RoomForMoon(at * new Vector3(0.5f, 1, 0)) && random.Next(100) < WindowPercent)
        {
            Window(at, left, right, piece.Level * Height); // above its own floor
            return;
        }
        int kind = random.Next(100);
        bool covered = behind || low && plan.Doors.Any(d => d.Distance(place) < 0.5); // nothing hangs there
        if (piece.Look == Look.Stone && !nook)
        {
            if (kind >= 84 && low && wide > 0.8f && !covered && !shelf)
            {
                Grave(at, left, right);
                return;
            }
            Masonry(at, left, right);
            if (wide < 0.7f || covered || shelf)
                return;
            if (kind < 18 && low)
                TorchHolder(at);
            else if (kind < 45)
                Quad(at, new Vector2(wide, Height), new Vector3((left + right) / 2, Height / 2, 0.012f), "crack");
            else if (kind < 70)
                Ivy(at, left, right);
            else if (kind < 78)
                Painting(at, left, right, !low);
            return;
        }
        if (piece.Look is Look.Timber or Look.Paper && !nook)
        {
            if (piece.Look == Look.Timber)
                Timber(at, left, right, shade);
            else
                Paper(at, left, right, shade, Realm == Realm.Observatory ? 3 : (1 + plan.Rooms.ToList().FindIndex(r => r.Distance(place) < 0.3)) % 3); // the same all round a room
            if (wide < 0.7f || covered || shelf)
                return;
            if (kind < 14 && low)
                TorchHolder(at);
            else if (kind < (piece.Look == Look.Paper ? 60 : 34))
                Painting(at, left, right, !low);
            return;
        }
        carpenter.Box(Wood, at, new(left, 0, -0.06f), new(right, Plinth, 0.015f), 0, shade * 0.9f);
        carpenter.Box(Wood, at, new(left, Top, -0.06f), new(right, Top + 0.06f, 0.02f), 0, shade, 0.008f);
        carpenter.Box(Wood, at, new(left, Top + 0.05f, -0.06f), new(right, Height, 0.045f), 0, shade, 0.012f);
        if (wide < 0.28f)
            carpenter.Box(Wood, at, new(left, 0, -0.1f), new(right, Top + 0.05f, 0), 1, shade);
        else if (nook)
            Bookcase(at, left, right, shade, -1, nook: true);
        else if (piece.Look == Look.Panels || kind < PanelPercent || covered)
        {
            Panelling(at, left, right, shade);
            if (covered || shelf)
                return;
            if (wide > 0.7f && kind < 12)
                Tapestry(at, (left + right) / 2);
            else if (wide > 0.6f && kind < 34)
                Painting(at, left, right, !low);
        }
        else if (wide > 0.7f && kind > (Realm == Realm.Observatory ? 58 : 95))
            Charts(at, left, right, shade);
        else if (wide > 0.7f && kind > 90)
            Broken(at, left, right, shade);
        else if (wide > 0.7f && kind > 82 && low && !shelf)
            Curios(at, left, right, shade);
        else
        {
            bool candle = low && !shelf && wide > 0.6f && random.Next(100) < 35 && Decor.RoomForCandles(at * new Vector3(0.5f, 1, 0.12f));
            Bookcase(at, left, right, shade, candle ? random.Next(1, 3) : -1);
            if (low && !candle && !shelf && wide > 0.5f && random.Next(100) < 12 && Decor.RoomForCandles(at * new Vector3(0.5f, 0.32f, 0.16f)))
                Decor.Candles(Enumerable.Range(0, random.Next(2, 5)).Select(i => (at * new Vector3(0.38f + 0.07f * i, 0, 0.07f + 0.05f * (i % 2)), Between(0.05f, 0.2f))).ToList(), at * new Vector3(0.5f, 0.32f, 0.16f));
        }
    }

    /// <summary>
    /// A door is as wide as a narrow corridor: walls of stone to both sides of it.
    /// </summary>
    private void BesideDoor(Block door)
    {
        var at = new Transform3D(new Basis(Vector3.Up, Locks.Across(door)), On(door.At));
        const int rows = 6;
        foreach (int side in new[] { -1, 1 })
            for (int row = 0; row < rows; row++)
            {
                float inner = 0.53f * side, outer = ((float)door.Wide + 0.15f) * side;
                if (outer * side > 0.56f)
                    carpenter.Box(Stone, at, new(Math.Min(inner, outer), row * Height / rows + 0.003f, -0.1f), new(Math.Max(inner, outer), (row + 1) * Height / rows - 0.003f, 0.1f), 0, Between(0.7f, 1), 0.014f);
            }
    }

    /// <summary>
    /// The ceiling over one square: planks, cut off where a tall room begins; those have theirs one storey higher.
    /// </summary>
    private void Planks(int x, int z, Plan tall, float ground)
    {
        double away = tall.Distance(x + 0.5, z + 0.5);
        bool glass = Realm == Realm.Observatory;
        int planks = glass ? 4 : 5;
        for (int storey = 1; storey <= 2; storey++)
        {
            if (storey == 2 ? away > 0.95 : away < -0.8)
                continue;
            var at = new Transform3D(Basis.Identity, new Vector3(x, ground + storey * Height, z));
            for (int i = 0; i < planks; i++)
            {
                float from = 0, front = i / (float)planks + 0.002f, back = (i + 1) / (float)planks - 0.002f, lift = Between(0, 0.008f), shade = Between(0.5f, 0.75f);
                const int steps = 20;
                for (int step = 0; step <= steps; step++) // whole pieces of the plank outside the room
                {
                    bool here = step < steps && (storey == 2 || away > 0.8 || tall.Distance(x + (step + 0.5) / steps, z + (i + 0.5) / planks) > (glass ? 0.14 : 0.03)); // glass would shine through the gaps of the wall
                    if (here)
                        continue;
                    float to = step / (float)steps;
                    if (glass && to - from > 0.01f)
                    {
                        carpenter.Box(Dome, at, new(from, 0, i / (float)planks), new(to, 0.03f, (i + 1) / (float)planks), 0, 1, 0);
                        if (i % 2 == 0) // the frame of the panes
                            carpenter.Box(Iron, at, new(from, -0.022f, front - 0.012f), new(to, 0.01f, front + 0.012f), 0, 1, 0.004f);
                        if (from == 0)
                            carpenter.Box(Iron, at, new(-0.014f, -0.026f, front), new(0.014f, 0.01f, back), 2, 1, 0.004f);
                    }
                    else if (to - from > 0.01f)
                        carpenter.Box(Wood, at, new(from, lift, front), new(to, 0.04f, back), 0, shade, 0.005f);
                    from = (step + 1) / (float)steps;
                }
            }
        }
    }

    /// <summary>
    /// Beams across the corridors, and an arch where one leads into a room.
    /// </summary>
    private IEnumerable<(Transform3D At, float Half, bool Arch)> Beams(Plan plan)
    {
        foreach (var arch in plan.Arches)
            yield return (new Transform3D(new Basis(Vector3.Up, Locks.Across(arch)), On(arch.At)), (float)arch.Wide, true);
        foreach (var corridor in plan.Corridors)
        {
            double gone = 0.9;
            bool inside = plan.Rooms.Any(r => r.Distance(corridor.Line[0]) < 0.45);
            for (int i = 1; i < corridor.Line.Count; i++)
            {
                Vector2 from = Flat(corridor.Line[i - 1]), to = Flat(corridor.Line[i]), way = (to - from).Normalized();
                gone += from.DistanceTo(to);
                bool now = plan.Rooms.Any(r => r.Distance(corridor.Line[i]) < 0.45);
                var at = new Transform3D(new Basis(new Vector3(-way.Y, 0, way.X), Vector3.Up, new Vector3(-way.Y, 0, way.X).Cross(Vector3.Up)), new Vector3(to.X, (plan.FlightAt(to.X, to.Y)?.Level + 1 ?? plan.LevelAt(to.X, to.Y)) * Height, to.Y));
                if (now != inside)
                    gone = 0.9;
                else if (!now && gone > 1.7 && plan.Arches.All(a => (a.At - corridor.Line[i]).Length > 0.6))
                    yield return (at, (float)corridor.Half[i], false);
                else
                    continue;
                (gone, inside) = (now != inside ? 0.9 : 0, now);
            }
        }
    }

    /// <summary>
    /// Two pillars of stone and a round arch between them.
    /// </summary>
    private void Arch(Transform3D at, float half)
    {
        const float thick = 0.13f, deep = 0.12f;
        float spring = Math.Max(0.9f, Height - 0.1f - half * 0.75f), rise = Height - 0.1f - spring;
        foreach (int side in new[] { -1, 1 })
        {
            float inner = side * (half - 0.07f), outer = side * (half + 0.24f);
            for (int i = 0; i < 4; i++)
                carpenter.Box(Stone, at, new(Math.Min(inner, outer), i * spring / 4 + 0.003f, -deep), new(Math.Max(inner, outer), (i + 1) * spring / 4 - 0.003f, deep), 0, Between(0.7f, 1), 0.016f);
            carpenter.Box(Stone, at, new(Math.Min(inner - side * 0.035f, outer), spring - 0.03f, -deep - 0.035f), new(Math.Max(inner - side * 0.035f, outer), spring + 0.045f, deep + 0.035f), 0, 0.95f, 0.014f);
        }
        const int stones = 9;
        for (int i = 0; i < stones; i++)
        {
            float a = Mathf.Pi * (i + 0.5f) / stones;
            Vector2 on = new((half - 0.07f + thick / 2) * Mathf.Cos(a), spring + (rise + thick / 2 - 0.05f) * Mathf.Sin(a));
            float next = Mathf.Pi * (i + 1.5f) / stones, last = Mathf.Pi * (i - 0.5f) / stones;
            var way = new Vector2(half * (Mathf.Cos(last) - Mathf.Cos(next)), rise * (Mathf.Sin(last) - Mathf.Sin(next)));
            var stone = at * new Transform3D(new Basis(Vector3.Back, Mathf.Atan2(way.Y, way.X)), new Vector3(on.X, on.Y, 0));
            carpenter.Box(Stone, stone, new(-way.Length() / 4 - 0.012f, -thick / 2, -deep), new(way.Length() / 4 + 0.012f, thick / 2, deep), 0, Between(0.75f, 1.05f), 0.012f);
            // the wall above it, up to the ceiling
            float width = half * Mathf.Pi / stones;
            carpenter.Box(Stone, at, new(on.X - width / 2 - 0.02f, on.Y, -deep + 0.03f), new(on.X + width / 2 + 0.02f, Height + 0.03f, deep - 0.03f), 0, 0.72f, 0.002f);
        }
    }
}
