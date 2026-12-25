namespace Labryothek.Core
{
    public readonly record struct Spot(double X, double Z)
    {
        public static Spot operator +(Spot a, Spot b) => new(a.X + b.X, a.Z + b.Z);
        public static Spot operator -(Spot a, Spot b) => new(a.X - b.X, a.Z - b.Z);
        public static Spot operator *(Spot a, double b) => new(a.X * b, a.Z * b);
        public double Length => Math.Sqrt(X * X + Z * Z);
        public double Dot(Spot b) => X * b.X + Z * b.Z;
        public double Cross(Spot b) => X * b.Z - Z * b.X;
    }

    public enum RoomShape { Round, Oval, Square, Cut, Apse, Cross, Bent }

    /// <summary>
    /// A room: its shape, turned by an angle, half as wide and half as deep as said.
    /// </summary>
    /// <param name="Tall">Twice as high as a corridor.</param>
    public sealed record Room(RoomShape Shape, Spot Middle, double Wide, double Deep, double Turn, bool Tall)
    {
        /// <summary>
        /// How far a place is from the walls of the room; negative inside.
        /// </summary>
        public double Distance(Spot at)
        {
            var away = at - Middle;
            double cos = Math.Cos(Turn), sin = Math.Sin(Turn), x = away.X * cos + away.Z * sin, z = away.Z * cos - away.X * sin;
            static double Box(double x, double z, double wide, double deep, double round = 0)
            {
                double dx = Math.Abs(x) - wide + round, dz = Math.Abs(z) - deep + round;
                return Math.Sqrt(Math.Pow(Math.Max(dx, 0), 2) + Math.Pow(Math.Max(dz, 0), 2)) + Math.Min(Math.Max(dx, dz), 0) - round;
            }
            switch (Shape)
            {
                case RoomShape.Round:
                    return away.Length - Wide;
                case RoomShape.Oval:
                {
                    double stretched = Math.Sqrt(x * x / (Wide * Wide) + z * z / (Deep * Deep));
                    return (stretched - 1) * Math.Min(Wide, Deep);
                }
                case RoomShape.Cut: // the corners cut off
                    return Math.Max(Box(x, z, Wide, Deep), (Math.Abs(x) + Math.Abs(z) - (Wide + Deep) * 0.76) * 0.7071);
                case RoomShape.Apse: // a hall that ends in a half circle
                    return Math.Min(Box(x + Deep / 2, z, Wide - Deep / 2, Deep), new Spot(x - (Wide - Deep), z).Length - Deep);
                case RoomShape.Cross:
                    return Math.Min(Box(x, z, Wide, Deep * 0.52), Box(x, z, Wide * 0.52, Deep));
                case RoomShape.Bent: // round the corner
                    return Math.Min(Box(x, z + Deep * 0.45, Wide, Deep * 0.55, 0.3), Box(x + Wide * 0.45, z, Wide * 0.55, Deep, 0.3));
                default:
                    return Box(x, z, Wide, Deep, 0.25);
            }
        }

        public double Reach => Math.Sqrt(Wide * Wide + Deep * Deep);
    }

    /// <summary>
    /// A corridor along a line, as wide as said at each of its points (half the width). It joins two places: rooms come first, then crossings.
    /// </summary>
    public sealed record Corridor(int From, int To, IReadOnlyList<Spot> Line, IReadOnlyList<double> Half);

    /// <summary>
    /// The ground plan of a library that is not made of cells: rooms and corridors of any shape. What one can walk on is the inside of all of
    /// them together; its edge, cut into straight pieces, is where the walls stand. One unit is as wide as a narrow corridor.
    /// </summary>
    public sealed partial class Plan
    {
        public const double Step = 0.125; // of the grid the distances are kept in

        public string Style { get; }
        public IReadOnlyList<Room> Rooms { get; }
        public IReadOnlyList<Spot> Crossings { get; }
        public IReadOnlyList<Corridor> Corridors { get; }
        public Spot Start { get; }
        public Spot Goal { get; }
        public double Wide { get; }
        public double Deep { get; }

        /// <summary>
        /// The walls: closed rounds of corners, seen from above the walkable side lies to the left of each piece.
        /// </summary>
        public IReadOnlyList<IReadOnlyList<Spot>> Walls { get; }

        private readonly int columns, rows;
        private readonly double[] distances; // to the nearest wall, negative where one can walk

        public Plan(string style, double wide, double deep, IReadOnlyList<Room> rooms, IReadOnlyList<Spot> crossings, IReadOnlyList<Corridor> corridors, Spot start, Spot goal)
        {
            (Style, Wide, Deep, Rooms, Crossings, Corridors, Start, Goal) = (style, wide, deep, rooms, crossings, corridors, start, goal);
            (columns, rows) = ((int)(wide / Step) + 1, (int)(deep / Step) + 1);
            var field = new double[columns * rows];
            Array.Fill(field, 9);
            foreach (var room in rooms)
                Stamp(field, room.Middle, room.Reach + 1, room.Distance);
            foreach (var corridor in corridors)
            {
                Spot begin = corridor.Line[0], end = corridor.Line[^1];
                if (Math.Abs(begin.X - end.X) < 1e-6 || Math.Abs(begin.Z - end.Z) < 1e-6) // along a street: its ends are flat
                {
                    double longer = (end - begin).Length / 2, half = corridor.Half[0];
                    bool across = Math.Abs(begin.Z - end.Z) < 1e-6;
                    var whole = new Room(RoomShape.Square, (begin + end) * 0.5, across ? longer : half, across ? half : longer, 0, false);
                    Stamp(field, whole.Middle, longer + half + 1, whole.Distance);
                    continue;
                }
                for (int i = 0; i + 1 < corridor.Line.Count; i++)
                {
                    var (a, b, from, to) = (corridor.Line[i], corridor.Line[i + 1], corridor.Half[i], corridor.Half[i + 1]);
                    Stamp(field, (a + b) * 0.5, (b - a).Length / 2 + Math.Max(from, to) + 1, at =>
                    {
                        double along = Along(a, b, at);
                        return (at - a - (b - a) * along).Length - from - (to - from) * along;
                    }, i > 0);
                }
            }
            // Where straight corridors meet the corners are square, not round like their ends
            for (int i = 0; i < crossings.Count; i++)
            {
                var at = crossings[i];
                double wideX = 0, wideZ = 0, widest = 0; // half as wide as the corridors that lead up and down, or to the sides
                bool square = true;
                foreach (var corridor in corridors.Where(c => c.From == rooms.Count + i || c.To == rooms.Count + i))
                {
                    var (near, half) = corridor.From == rooms.Count + i ? (corridor.Line[1], corridor.Half[0]) : (corridor.Line[^2], corridor.Half[^1]);
                    var way = near - at;
                    widest = Math.Max(widest, half);
                    if (Math.Abs(way.X) < 1e-6)
                        wideX = Math.Max(wideX, half);
                    else if (Math.Abs(way.Z) < 1e-6)
                        wideZ = Math.Max(wideZ, half);
                    else
                        square = false;
                }
                if (widest > 0)
                {
                    var corner = square ? new Room(RoomShape.Square, at, wideX > 0 ? wideX : wideZ, wideZ > 0 ? wideZ : wideX, 0, false) : new Room(RoomShape.Round, at, widest, widest, 0, false);
                    Stamp(field, at, 2.5, corner.Distance, sharp: true);
                }
            }
            Walls = Outline(field).Select(Pieces).Where(w => w.Count > 2).ToList();
            distances = Measure(field);
        }

        /// <summary>
        /// How far a place is from the nearest wall or thing that blocks the way; negative where one can walk. Beyond one unit not exact.
        /// </summary>
        /// <param name="through">What does not count: doors one has the key for.</param>
        public double Distance(double x, double z, Func<Block, bool>? through = null)
        {
            double away = Bare(x, z);
            if (away > 0)
                return away;
            // Asked thousands of times for one way: nothing here may allocate
            foreach (var block in Doors)
                Stand(block);
            foreach (var block in Wardrobes)
                Stand(block);
            foreach (var block in Shelves.Values)
                Stand(block);
            if (Secret != null)
                Stand(Secret);
            if (ThingsNear(x, z) is { } near)
                foreach (var block in near)
                    if (through?.Invoke(block) != true)
                        away = Math.Max(away, -block.Distance(new(x, z)));
            return away;

            void Stand(Block block)
            {
                if (Math.Abs(block.At.X - x) < 3 && Math.Abs(block.At.Z - z) < 3 && through?.Invoke(block) != true)
                    away = Math.Max(away, -block.Distance(new(x, z)));
            }
        }

        /// <summary>
        /// The same with nothing but the walls.
        /// </summary>
        public double Bare(double x, double z)
        {
            double column = Math.Clamp(x / Step, 0, columns - 1.001), row = Math.Clamp(z / Step, 0, rows - 1.001);
            int c = (int)column, r = (int)row;
            double right = column - c, down = row - r;
            return (distances[r * columns + c] * (1 - right) + distances[r * columns + c + 1] * right) * (1 - down)
                 + (distances[(r + 1) * columns + c] * (1 - right) + distances[(r + 1) * columns + c + 1] * right) * down;
        }

        /// <summary>
        /// Whether nothing stands between two places.
        /// </summary>
        /// <param name="low">Low furniture is in the way, too: somebody ducks.</param>
        public bool Clear(Spot from, Spot to, bool low = false)
        {
            double far = (to - from).Length;
            for (double gone = 0; gone < far;)
            {
                var at = from + (to - from) * (gone / far);
                double room = -Distance(at.X, at.Z, low ? null : b => b.Low);
                if (room < 0)
                    return false;
                gone += Math.Max(0.06, Math.Min(room, 1) * 0.9);
            }
            return true;
        }

        /// <summary>
        /// The shortest way from one place to another for somebody with shoulders, rather in the middle of a corridor than along its walls.
        /// </summary>
        /// <param name="through">As in <see cref="Distance"/>.</param>
        /// <param name="most">Do not look any farther than this.</param>
        /// <returns>A place every fifth of a unit; empty if there is no way.</returns>
        public List<Spot> Way(Spot from, Spot to, Func<Block, bool>? through = null, double most = double.MaxValue) => Way(from, to, through, most, new Search());

        /// <summary>
        /// What searches with the same things in the way share.
        /// </summary>
        private sealed class Search
        {
            public string InTheWay = "";
            public double[]? Room;
            public bool Locked;     // doors are in the way: rather look first whether there is a way at all
            public bool[]? Reached; // everything that hangs together with one place
        }

        private Search onFoot = new(), ofGhost = new(); // the last ones, for the player and for the ghost

        /// <summary>
        /// The one from before, or a new one if something was moved since.
        /// </summary>
        private Search Again(ref Search last, Func<KeyColor, bool> held)
        {
            string inTheWay = $"{Things.Count} {Wardrobes.Count} {Secret != null} {string.Join(",", Shelves.Keys)} {string.Concat(Doors.Select(d => held(d.Color!.Value) ? '-' : d.Open ? 'o' : 'x'))}";
            return last.InTheWay == inTheWay ? last : last = new Search { InTheWay = inTheWay };
        }

        /// <summary>
        /// The same for a ghost: it has no keys, only doors that were unlocked let it through.
        /// </summary>
        public List<Spot> WayOfGhost(Spot from, Spot to, double most = double.MaxValue)
        {
            var shared = Again(ref ofGhost, _ => false);
            shared.Locked = true;
            return Way(from, to, null, most, shared);
        }

        private List<Spot> Way(Spot from, Spot to, Func<Block, bool>? through, double most, Search shared)
        {
            const double mesh = 0.2, shoulders = 0.29;
            int wide = (int)(Wide / mesh) + 1, deep = (int)(Deep / mesh) + 1;
            Spot At(int node) => new(node % wide * mesh, node / wide * mesh);
            var room = shared.Room ??= new double[wide * deep]; // around each node; 0 = not looked at yet
            double Room(int node) => room[node] != 0 ? room[node] : room[node] = At(node) is var at ? -Distance(at.X, at.Z, through) - 1e-9 : 0;
            int Nearest(Spot at)
            {
                var (column, row) = ((int)Math.Round(at.X / mesh), (int)Math.Round(at.Z / mesh));
                return (from c in Enumerable.Range(column - 4, 9) from r in Enumerable.Range(row - 4, 9) where c >= 0 && r >= 0 && c < wide && r < deep
                        let node = r * wide + c where Room(node) > shoulders orderby (At(node) - at).Length select node).DefaultIfEmpty(-1).First();
            }
            int start = Nearest(from), end = Nearest(to);
            if (start < 0 || end < 0)
                return new();
            if (shared.Locked) // the search below would go everywhere to find that out, and that takes long
            {
                if (shared.Reached?[start] != true)
                {
                    var reached = shared.Reached = new bool[wide * deep];
                    var open = new Stack<int>();
                    open.Push(start);
                    reached[start] = true;
                    while (open.TryPop(out int node))
                        for (int c = -1; c <= 1; c++)
                            for (int r = -1; r <= 1; r++)
                                if (node + r * wide + c is var next && next >= 0 && next < wide * deep && !reached[next] && Room(next) > shoulders)
                                {
                                    reached[next] = true;
                                    open.Push(next);
                                }
                }
                if (!shared.Reached[end])
                    return new();
            }
            var before = new int[wide * deep];
            var far = new double[wide * deep];
            Array.Fill(before, -1);
            before[start] = start;
            var queue = new PriorityQueue<int, double>();
            queue.Enqueue(start, 0);
            var done = new bool[wide * deep];
            while (queue.TryDequeue(out int node, out _) && node != end)
            {
                if (done[node])
                    continue;
                done[node] = true;
                for (int c = -1; c <= 1; c++)
                    for (int r = -1; r <= 1; r++)
                    {
                        int next = node + r * wide + c;
                        if (next == node || next < 0 || next >= wide * deep || Room(next) <= shoulders)
                            continue;
                        double way = far[node] + (c != 0 && r != 0 ? 1.41421 : 1) * mesh * (1 + Math.Max(0, 0.6 - Room(next))), left = (At(next) - At(end)).Length;
                        if (before[next] >= 0 && far[next] <= way || way + left > most)
                            continue;
                        (far[next], before[next]) = (way, node);
                        queue.Enqueue(next, way + left);
                    }
            }
            if (before[end] < 0)
                return new();
            var line = new List<Spot> { Distance(to.X, to.Z, through) < -0.2 ? to : At(end) }; // furniture may stand where one wants to go
            for (int node = end; node != start; node = before[node])
                line.Add(At(node));
            line.Add(from);
            line.Reverse();
            for (int round = 0; round < 3; round++) // no zigzag
                for (int i = 1; i + 1 < line.Count; i++)
                    if ((line[i - 1] + line[i] * 2 + line[i + 1]) * 0.25 is var soft && Distance(soft.X, soft.Z, through) < -shoulders)
                        line[i] = soft;
            return line;
        }

        /// <summary>
        /// The room a place lies in, or null.
        /// </summary>
        public Room? RoomAt(double x, double z) => Rooms.FirstOrDefault(r => r.Distance(new(x, z)) < 0);

        internal static double Along(Spot a, Spot b, Spot at) => (b - a) is { Length: > 1e-9 } way ? Math.Clamp((at - a).Dot(way) / way.Dot(way), 0, 1) : 0;

        /// <summary>
        /// Adds a shape. Where it meets another one the corner between them is rounded.
        /// </summary>
        /// <param name="sharp">It goes on from the shape before: nothing to round.</param>
        private void Stamp(double[] field, Spot middle, double reach, Func<Spot, double> distance, bool sharp = false)
        {
            const double soft = 0.12;
            for (int r = Math.Max(0, (int)((middle.Z - reach) / Step)); r < Math.Min(rows, (middle.Z + reach) / Step + 1); r++)
                for (int c = Math.Max(0, (int)((middle.X - reach) / Step)); c < Math.Min(columns, (middle.X + reach) / Step + 1); c++)
                {
                    double one = field[r * columns + c], other = distance(new(c * Step, r * Step)), near = Math.Max(0, soft - Math.Abs(one - other)) / soft;
                    field[r * columns + c] = Math.Min(one, other) - (sharp ? 0 : near * near * soft / 4);
                }
        }

        /// <summary>
        /// The lines where the field changes its sign, as closed rounds.
        /// </summary>
        private List<List<Spot>> Outline(double[] field)
        {
            double At(int c, int r) => c < 1 || r < 1 || c >= columns - 1 || r >= rows - 1 ? 1 : field[r * columns + c] is var d && d == 0 ? 1e-9 : field[r * columns + c];
            // Every crossing of the grid's lines belongs to one line, so the ends of the pieces can be matched exactly
            var next = new Dictionary<(int, int, bool), (int, int, bool)>();
            Spot Place((int c, int r, bool down) edge)
            {
                double a = At(edge.c, edge.r), b = edge.down ? At(edge.c, edge.r + 1) : At(edge.c + 1, edge.r), part = a / (a - b);
                return new((edge.c + (edge.down ? 0 : part)) * Step, (edge.r + (edge.down ? part : 0)) * Step);
            }
            for (int r = 0; r < rows - 1; r++)
                for (int c = 0; c < columns - 1; c++)
                {
                    var corners = new[] { At(c, r) < 0, At(c + 1, r) < 0, At(c + 1, r + 1) < 0, At(c, r + 1) < 0 };
                    var edges = new[] { (c, r, false), (c + 1, r, true), (c, r + 1, false), (c, r, true) }; // edge i lies between corner i and i + 1
                    for (int i = 0; i < 4; i++)
                        if (corners[i] && !corners[(i + 1) % 4]) // leaves the walkable part here: the next edge back in, going round
                        {
                            int back = i;
                            do
                                back = (back + 3) % 4;
                            while (corners[back]);
                            next[edges[back]] = edges[i];
                        }
                }
            var rounds = new List<List<Spot>>();
            while (next.Count > 0)
            {
                var round = new List<Spot>();
                var first = next.Keys.First();
                for (var at = first; next.Remove(at, out var then); at = then)
                    round.Add(Place(at));
                if (round.Count > 12)
                    rounds.Add(round);
            }
            return rounds;
        }

        /// <summary>
        /// Cuts a line into straight pieces a bookcase fits on: about one unit where it is straight, shorter where it bends, and never across a corner.
        /// </summary>
        private static IReadOnlyList<Spot> Pieces(List<Spot> round)
        {
            const double most = 1.05, off = 0.035;
            int count = round.Count;
            // Begin at the sharpest corner
            double Turn(int i)
            {
                Spot a = round[i] - round[(i + count - 4) % count], b = round[(i + 4) % count] - round[i];
                return Math.Abs(Math.Atan2(a.Cross(b), a.Dot(b)));
            }
            int start = Enumerable.Range(0, count).MaxBy(Turn);
            var line = Enumerable.Range(0, count + 1).Select(i => round[(start + i) % count]).ToList();

            // Douglas and Peucker: only the points that matter
            var keep = new SortedSet<int> { 0, count };
            var open = new Stack<(int from, int to)>();
            open.Push((0, count / 2));
            open.Push((count / 2, count));
            keep.Add(count / 2);
            while (open.TryPop(out var part))
            {
                var (from, to) = part;
                double far = off;
                int split = -1;
                for (int i = from + 1; i < to; i++)
                {
                    double away = (line[i] - line[from] - (line[to] - line[from]) * Along(line[from], line[to], line[i])).Length;
                    if (away > far)
                        (far, split) = (away, i);
                }
                if (split < 0)
                    continue;
                keep.Add(split);
                open.Push((from, split));
                open.Push((split, to));
            }
            var corners = keep.Select(i => line[i]).ToList();
            var pieces = new List<Spot>();
            for (int i = 0; i + 1 < corners.Count; i++)
            {
                var way = corners[i + 1] - corners[i];
                int parts = Math.Max(1, (int)Math.Ceiling(way.Length / most - 0.12));
                for (int part = 0; part < parts; part++)
                    pieces.Add(corners[i] + way * ((double)part / parts));
            }
            for (int i = pieces.Count - 1; i >= 0 && pieces.Count > 3; i--) // no slivers
                if ((pieces[(i + 1) % pieces.Count] - pieces[i]).Length < 0.16)
                    pieces.RemoveAt(i);
            return pieces;
        }

        /// <summary>
        /// The true distance to the walls as they stand, so one bumps exactly into what one sees.
        /// </summary>
        private double[] Measure(double[] field)
        {
            const double far = 1.6;
            var away = new double[field.Length];
            Array.Fill(away, far);
            foreach (var wall in Walls)
                for (int i = 0; i < wall.Count; i++)
                {
                    var (a, b) = (wall[i], wall[(i + 1) % wall.Count]);
                    for (int r = Math.Max(0, (int)((Math.Min(a.Z, b.Z) - far) / Step)); r < Math.Min(rows, (Math.Max(a.Z, b.Z) + far) / Step + 1); r++)
                        for (int c = Math.Max(0, (int)((Math.Min(a.X, b.X) - far) / Step)); c < Math.Min(columns, (Math.Max(a.X, b.X) + far) / Step + 1); c++)
                        {
                            var at = new Spot(c * Step, r * Step);
                            away[r * columns + c] = Math.Min(away[r * columns + c], (at - a - (b - a) * Along(a, b, at)).Length);
                        }
                }
            // Inside or outside: how often a line to the left crosses a wall
            for (int r = 0; r < rows; r++)
            {
                double z = r * Step + 1e-7;
                var crossed = (from wall in Walls from i in Enumerable.Range(0, wall.Count)
                               let a = wall[i] let b = wall[(i + 1) % wall.Count] where a.Z > z != b.Z > z
                               select a.X + (b.X - a.X) * (z - a.Z) / (b.Z - a.Z)).Order().ToList();
                for (int c = 0, passed = 0; c < columns; c++)
                {
                    while (passed < crossed.Count && crossed[passed] < c * Step)
                        passed++;
                    if (passed % 2 == 1)
                        away[r * columns + c] *= -1;
                }
            }
            return away;
        }
    }
}
