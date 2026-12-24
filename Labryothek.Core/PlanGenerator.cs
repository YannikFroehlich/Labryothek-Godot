namespace Labryothek.Core
{
    /// <summary>
    /// Invents ground plans. Each belongs to a style that decides what one remembers of it (a great rotunda, a spiral, a long winding gallery ...);
    /// a maze of smaller corridors grows into the space that is left.
    /// </summary>
    public sealed class PlanGenerator
    {
        public static readonly string[] Styles = { "rotunda", "gallery", "snail", "star", "palace", "warren" };

        private const double Between = 0.7; // the thinnest wall: bookcases on both sides have to fit
        private const double Bucket = 3.4;

        private readonly Random random;
        private readonly double size;
        private readonly List<Room> rooms = new();
        private readonly List<Spot> crossings = new();
        private readonly List<(int from, int to, List<Spot> line, List<double> half)> corridors = new(); // rooms count from 0, crossings from 1000
        private readonly Dictionary<(int, int), List<(Spot at, double half, int corridor)>> taken = new();
        private double bends = 0.3; // how much the corridors wind

        private PlanGenerator(double size, Random random) => (this.size, this.random) = (size, random);

        /// <param name="size">Of each side; 24 is small, 48 large.</param>
        /// <param name="style">One of <see cref="Styles"/>; null = any.</param>
        /// <param name="keys">And doors; up to three.</param>
        public static Plan Generate(double size, Random random, string? style = null, int keys = 0)
        {
            for (int tries = 0; ; tries++)
            {
                string chosen = style ?? Styles[random.Next(Styles.Length)];
                var plan = new PlanGenerator(size, random).Create(chosen);
                // Seldom a plan falls apart and only a corner of it is left
                if (plan.Rooms.Count >= 3 && plan.Corridors.Count >= size * size / 45 && plan.Furnish(keys, random) || tries > 40)
                    return plan;
            }
        }

        private double Any(double from, double to) => from + (to - from) * random.NextDouble();
        private Spot Middle => new(size / 2, size / 2);
        private Spot Round(double angle, double far) => Middle + new Spot(Math.Cos(angle), Math.Sin(angle)) * far;
        private Spot Place(int node) => node < 1000 ? rooms[node].Middle : crossings[node - 1000];

        private Plan Create(string style)
        {
            switch (style)
            {
                case "rotunda": Rotunda(); break;
                case "gallery": Gallery(); break;
                case "snail": Snail(); break;
                case "star": Star(); break;
                case "palace": Palace(); break;
                default: Warren(); break;
            }
            Scatter();
            Grow();
            return Finish(style);
        }

        // ---- What makes a style ----

        /// <summary>
        /// A great round hall, with corridors that run round it in rings.
        /// </summary>
        private void Rotunda()
        {
            double hall = Math.Min(4.6, size * 0.12);
            int middle = AddRoom(new(RoomShape.Round, Middle, hall, hall, 0, true));
            double angle = Any(0, 6);
            var rings = new List<List<int>>();
            for (double far = hall + 2.6; far < size / 2 - 2; far += Any(4.4, 5.6))
            {
                int count = Math.Max(5, (int)(far * 6.28 / Any(3.6, 4.6)));
                angle += Any(0.2, 0.8);
                rings.Add(Enumerable.Range(0, count).Select(i => AddCrossing(Round(angle + i * 6.283 / count, far))).ToList());
                bool wide = rings.Count == 1;
                for (int i = 0; i < count; i++)
                    if (wide || random.Next(100) < 68) // the first ring is whole, the others have gaps
                        Join(rings[^1][i], rings[^1][(i + 1) % count], Arc(Place(rings[^1][i]), Place(rings[^1][(i + 1) % count])), wide ? 1.05 : Any(0.55, 0.85));
                if (size < 30) // no space for a second ring and rooms
                {
                    AddRooms(3, far, size);
                    break;
                }
                if (rings.Count == 2)
                    AddRooms((int)(size / 9), far + 3.5, size);
            }
            foreach (int i in Shuffled(rings[0]).Take(random.Next(2, 4)))
                Join(middle, i, null, 0.8);
        }

        /// <summary>
        /// One long, wide gallery winds from one side to the other, with rooms along it.
        /// </summary>
        private void Gallery()
        {
            double turn = Any(0, 6.28), swing = size * Any(0.13, 0.2), waves = Any(1, 1.6), shift = Any(0, 6), length = size - 6;
            Spot On(double part)
            {
                double along = (part - 0.5) * length, aside = swing * Math.Sin(part * waves * 6.283 + shift);
                // turned, but never out of the plan
                double angle = Math.Round(turn / 1.571) * 1.571 + 0.18 * Math.Sin(turn * 3);
                return Middle + new Spot(along * Math.Cos(angle) - aside * Math.Sin(angle), along * Math.Sin(angle) + aside * Math.Cos(angle));
            }
            int count = (int)(size / 5);
            int last = -1;
            for (int i = 0; i <= count; i++)
            {
                int here = AddCrossing(Inside(On((double)i / count)));
                if (last >= 0)
                {
                    int from = i - 1;
                    Join(last, here, Enumerable.Range(0, 9).Select(p => Inside(On((from + p / 8.0) / count))).ToList(), 1.25);
                }
                last = here;
            }
            AddRooms((int)(size / 7), 0, size);
        }

        /// <summary>
        /// A corridor that winds into the middle like a snail's shell; what lies in there is worth it.
        /// </summary>
        private void Snail()
        {
            double hall = 2.6, turns = (size / 2 - 3 - hall - 1.5) / 3.9, begin = Any(0, 6.28), way = random.Next(2) * 2 - 1;
            int middle = AddRoom(new(RoomShape.Round, Middle, hall, hall, 0, true));
            Spot On(double angle) => Round(begin + way * angle, hall + 1.7 + angle / 6.283 * 3.9);
            double end = turns * 6.283;
            int last = middle;
            var line = new List<Spot> { Middle };
            for (double angle = 0; angle < end;)
            {
                double step = Any(3.4, 5.2) / (hall + 1.7 + angle / 6.283 * 3.9), from = angle;
                for (int i = 1; i <= 8; i++)
                    line.Add(On(from + step * i / 8));
                angle += step;
                int here = AddCrossing(On(angle));
                Join(last, here, line, 0.72 + 0.35 * angle / end);
                (last, line) = (here, new() { On(angle) });
            }
            AddRooms((int)(size / 9), size * 0.42, size);
        }

        /// <summary>
        /// Straight wings at any angle, from a hall in the middle to a room at each end.
        /// </summary>
        private void Star()
        {
            int wings = random.Next(5, 8);
            double begin = Any(0, 6.28), far = size / 2 - 4.4;
            int middle = AddRoom(new(random.Next(2) == 0 ? RoomShape.Cut : RoomShape.Round, Middle, Math.Min(4, size * 0.11), Math.Min(4, size * 0.11), begin, true));
            bends = 0.16;
            for (int i = 0; i < wings; i++)
            {
                double angle = begin + i * 6.283 / wings;
                double end = far / Math.Max(Math.Abs(Math.Cos(angle)), Math.Abs(Math.Sin(angle))) * 0.93;
                int last = middle;
                for (double at = 7.2; at < end - 4; at += Any(3.8, 5))
                {
                    int here = AddCrossing(Round(angle, at));
                    Join(last, here, null, 1.1, straight: true);
                    last = here;
                }
                if (RandomRoom(Round(angle, end), Any(2, 3), angle) is var room && Fits(room))
                    Join(last, AddRoom(room), null, 1.0, straight: true);
            }
        }

        /// <summary>
        /// Laid out by an architect: large halls in rows, joined by broad straight corridors; behind them it becomes a maze again.
        /// </summary>
        private void Palace()
        {
            bends = 0.12;
            int across = size < 30 ? 2 : 3;
            double space = size / across;
            var grid = new int[across, across];
            for (int row = 0; row < across; row++)
                for (int column = 0; column < across; column++)
                {
                    var at = new Spot((column + 0.5) * space + Any(-1, 1), (row + 0.5) * space + Any(-1, 1));
                    var shape = new[] { RoomShape.Square, RoomShape.Cut, RoomShape.Apse, RoomShape.Cross, RoomShape.Round, RoomShape.Bent }[random.Next(6)];
                    double wide = space * Any(0.22, 0.3), deep = shape is RoomShape.Round ? wide : wide * Any(0.6, 0.95);
                    grid[column, row] = AddRoom(new(shape, at, wide, deep, random.Next(4) * Math.PI / 2, random.Next(100) < 55));
                }
            for (int row = 0; row < across; row++)
                for (int column = 0; column < across; column++)
                {
                    if (column + 1 < across && random.Next(100) < 62)
                        Join(grid[column, row], grid[column + 1, row], null, 1.05, straight: true);
                    if (row + 1 < across && random.Next(100) < 62)
                        Join(grid[column, row], grid[column, row + 1], null, 1.05, straight: true);
                }
        }

        /// <summary>
        /// Grown, not built: many small rooms and winding ways.
        /// </summary>
        private void Warren()
        {
            bends = 0.42;
            AddRooms((int)(size * size / 95), 0, size);
        }

        // ---- Rooms, crossings, corridors ----

        private Spot Inside(Spot at) => new(Math.Clamp(at.X, 2.6, size - 2.6), Math.Clamp(at.Z, 2.6, size - 2.6));

        private List<T> Shuffled<T>(IEnumerable<T> all) => all.OrderBy(_ => random.Next()).ToList();

        private Room RandomRoom(Spot at, double wide, double turn)
        {
            var shape = (RoomShape)random.Next(Enum.GetValues<RoomShape>().Length);
            double deep = shape == RoomShape.Round ? wide : shape is RoomShape.Cross or RoomShape.Bent ? wide * Any(0.8, 1) : wide * Any(0.55, 0.9);
            if (shape is RoomShape.Cross or RoomShape.Bent)
                (wide, deep) = (wide * 1.15, deep * 1.15);
            return new(shape, at, wide, deep, turn, wide > 2.2 && random.Next(100) < 50);
        }

        private int AddRoom(Room room)
        {
            rooms.Add(room);
            return rooms.Count - 1;
        }

        private int AddCrossing(Spot at)
        {
            crossings.Add(at);
            return 999 + crossings.Count;
        }

        /// <summary>
        /// Rooms at random places whose middle is so far from the middle of the plan.
        /// </summary>
        private void AddRooms(int count, double from, double to)
        {
            for (int tries = 0; count > 0 && tries < 400; tries++)
            {
                double wide = Any(1.5, tries < 100 ? 3.6 : 2.4);
                var at = new Spot(Any(wide + 1.2, size - wide - 1.2), Any(wide + 1.2, size - wide - 1.2));
                if ((at - Middle).Length is var far && (far < from || far > to))
                    continue;
                var room = RandomRoom(at, wide, bends < 0.2 ? random.Next(4) * Math.PI / 2 : Any(0, 6.28));
                if (!Fits(room))
                    continue;
                AddRoom(room);
                count--;
            }
        }

        private bool Fits(Room room)
        {
            const double gap = 1.7;
            for (double a = 0; a < 6.28; a += 0.2) // a ray from the middle to its edge
            {
                var way = new Spot(Math.Cos(a), Math.Sin(a));
                double far = 0;
                while (room.Distance(room.Middle + way * far) < 0)
                    far += 0.2;
                var edge = room.Middle + way * far;
                if (edge.X < 1 || edge.Z < 1 || edge.X > size - 1 || edge.Z > size - 1 || rooms.Any(r => r.Distance(edge) < gap) || Near(edge).Any(t => (t.at - edge).Length < t.half + Between + 0.1))
                    return false;
            }
            return rooms.All(r => (r.Middle - room.Middle).Length > r.Reach * 0.8 + 1) && crossings.All(c => room.Distance(c) > 1.5);
        }

        /// <summary>
        /// Crossings in all the space that is left, evenly but not in rows.
        /// </summary>
        private void Scatter()
        {
            for (int tries = 0; tries < size * size * 1.5; tries++)
            {
                var at = new Spot(Any(1.9, size - 1.9), Any(1.9, size - 1.9));
                if (crossings.All(c => (c - at).Length > 2.75) && rooms.All(r => r.Distance(at) > 1.7) && Near(at).All(t => (t.at - at).Length > t.half + 0.6 + Between))
                    AddCrossing(at);
            }
        }

        private IEnumerable<(Spot at, double half, int corridor)> Near(Spot at)
        {
            var (column, row) = ((int)(at.X / Bucket), (int)(at.Z / Bucket));
            for (int c = column - 1; c <= column + 1; c++)
                for (int r = row - 1; r <= row + 1; r++)
                    if (taken.TryGetValue((c, r), out var here))
                        foreach (var one in here)
                            yield return one;
        }

        /// <summary>
        /// The arc about the middle of the plan from one place to another.
        /// </summary>
        private List<Spot> Arc(Spot from, Spot to)
        {
            Spot a = from - Middle, b = to - Middle;
            double begin = Math.Atan2(a.Z, a.X), turn = Math.IEEERemainder(Math.Atan2(b.Z, b.X) - begin, 2 * Math.PI);
            return Enumerable.Range(0, 11).Select(i => Round(begin + turn * i / 10, a.Length + (b.Length - a.Length) * i / 10)).ToList();
        }

        /// <summary>
        /// Digs a corridor between two places, if it finds a way that keeps clear of everything else.
        /// </summary>
        /// <param name="line">Along this line; null = it winds as it likes.</param>
        private bool Join(int from, int to, List<Spot>? line, double half, bool straight = false)
        {
            if (corridors.Any(c => (c.from, c.to) == (from, to) || (c.to, c.from) == (from, to)))
                return false;
            Spot a = Place(from), b = Place(to), way = b - a, aside = new(-way.Z, way.X);
            var tries = new List<List<Spot>>();
            if (line != null)
                tries.Add(line);
            else
            {
                List<Spot> Bent(double one, double two)
                {
                    int count = Math.Max(4, (int)(way.Length / 0.4));
                    return Enumerable.Range(0, count + 1).Select(i => (double)i / count).Select(t => a + way * t + aside * (3 * t * (1 - t) * ((1 - t) * one + t * two))).ToList();
                }
                double most = straight ? 0 : bends;
                if (!straight)
                    for (int i = 0; i < 6; i++)
                        tries.Add(Bent(Any(-most, most) * 1.5, Any(-most, most) * 1.5));
                tries.Add(Bent(0, 0));
            }
            foreach (double narrow in new[] { 1, 0.75 })
                foreach (var one in tries)
                    if (Dig(from, to, one, Math.Max(0.56, half * narrow)))
                        return true;
            return false;
        }

        private bool Dig(int from, int to, List<Spot> line, double half)
        {
            // Now narrower, now wider
            double wave = Any(0.5, 1.1), shift = Any(0, 6), much = half > 0.6 ? 0.13 : 0.04, gone = 0;
            var halves = new List<double>();
            for (int i = 0; i < line.Count; i++)
            {
                gone += i > 0 ? (line[i] - line[i - 1]).Length : 0;
                halves.Add(half * (1 + much * Math.Sin(gone * wave + shift)));
            }
            Spot a = Place(from), b = Place(to);
            bool InEnd(Spot at) => from < 1000 && rooms[from].Distance(at) < 0.1 || to < 1000 && rooms[to].Distance(at) < 0.1;
            for (int i = 0; i < line.Count; i++)
            {
                var at = line[i];
                double room = halves[i] + 0.9;
                if (at.X < room || at.Z < room || at.X > size - room || at.Z > size - room)
                    return false;
                if (InEnd(at))
                    continue;
                for (int r = 0; r < rooms.Count; r++)
                    if (r != from && r != to && rooms[r].Distance(at) < halves[i] + Between)
                        return false;
                for (int c = 0; c < crossings.Count; c++)
                    if (c + 1000 != from && c + 1000 != to && (crossings[c] - at).Length < halves[i] + Between + 0.55)
                        return false;
                foreach (var other in Near(at))
                {
                    if ((other.at - at).Length > halves[i] + other.half + Between)
                        continue;
                    var beside = corridors[other.corridor];
                    // Those that begin at the same crossing may be close there, if they lead somewhere else
                    int shared = beside.from == from || beside.to == from ? from : beside.from == to || beside.to == to ? to : -1;
                    if (shared < 1000)
                        return false;
                    Spot node = Place(shared), one = at - node, two = other.at - node;
                    double reach = halves[i] + other.half + 0.9;
                    if (one.Length > reach && two.Length > reach || one.Length > 0.8 && two.Length > 0.8 && one.Dot(two) / one.Length / two.Length > 0.6)
                        return false;
                }
            }
            for (int i = 0; i < line.Count; i++)
                if (!InEnd(line[i]))
                {
                    var key = ((int)(line[i].X / Bucket), (int)(line[i].Z / Bucket));
                    if (!taken.TryGetValue(key, out var here))
                        taken[key] = here = new();
                    here.Add((line[i], halves[i], corridors.Count));
                }
            corridors.Add((from, to, line, halves));
            return true;
        }

        // ---- The maze ----

        private double AnyWidth() => random.Next(100) switch { < 45 => Any(0.56, 0.66), < 85 => Any(0.65, 0.85), _ => Any(0.95, 1.2) };

        /// <summary>
        /// Joins everything to one maze, mostly with a single way between two places, and a few more so there are loops.
        /// </summary>
        private void Grow()
        {
            var nodes = Enumerable.Range(0, rooms.Count).Concat(Enumerable.Range(1000, crossings.Count)).ToList();
            var part = nodes.ToDictionary(n => n, n => n);
            int Part(int node)
            {
                while (part[node] != node)
                    node = part[node] = part[part[node]];
                return node;
            }
            foreach (var (from, to, _, _) in corridors)
                part[Part(from)] = Part(to);
            double Far(int a, int b) => (Place(a) - Place(b)).Length - (a < 1000 ? rooms[a].Wide : 0) - (b < 1000 ? rooms[b].Wide : 0);
            var pairs = (from a in nodes from b in nodes where a < b && Far(a, b) < 6.5 orderby Far(a, b) + Any(0, 3) select (a, b)).ToList();
            foreach (var (a, b) in pairs)
                if (Part(a) != Part(b) && Join(a, b, null, AnyWidth()))
                    part[Part(a)] = Part(b);
            int loops = (int)(corridors.Count * 0.13);
            foreach (var (a, b) in Shuffled(pairs))
                if (loops > 0 && Part(a) == Part(b) && Steps(a).TryGetValue(b, out double way) && way > 14 && Join(a, b, null, AnyWidth()))
                    loops--;
        }

        /// <summary>
        /// The length of the way from one place to all others.
        /// </summary>
        private Dictionary<int, double> Steps(int from)
        {
            var steps = new Dictionary<int, double> { [from] = 0 };
            var queue = new PriorityQueue<int, double>();
            queue.Enqueue(from, 0);
            while (queue.TryDequeue(out int node, out double far))
                if (far <= steps[node])
                    foreach (var c in corridors)
                        if (c.from == node || c.to == node)
                        {
                            int next = c.from == node ? c.to : c.from;
                            double way = far + (Place(c.from) - Place(c.to)).Length;
                            if (!steps.TryGetValue(next, out double known) || way < known)
                                queue.Enqueue(next, steps[next] = way);
                        }
            return steps;
        }

        /// <summary>
        /// Leaves out what is not joined to the rest, and puts start and goal as far apart as it goes.
        /// </summary>
        private Plan Finish(string style)
        {
            var nodes = Enumerable.Range(0, rooms.Count).Concat(Enumerable.Range(1000, crossings.Count)).ToHashSet();
            var all = new Dictionary<int, double>();
            while (nodes.Count > 0)
            {
                var one = Steps(nodes.First());
                nodes.ExceptWith(one.Keys);
                if (one.Count > all.Count)
                    all = one;
            }
            int start = all.MaxBy(n => n.Value + (n.Key < 1000 ? -100 : 0)).Key;
            var ways = Steps(start);
            int goal = ways.MaxBy(n => n.Value + (n.Key < 1000 ? 6 : 0)).Key; // rather in a room
            var keep = all.Keys.Order().ToList();
            var number = keep.Select((node, i) => (node, i)).ToDictionary(n => n.node, n => n.i);
            return new Plan(style, size, size, keep.Where(n => n < 1000).Select(n => rooms[n]).ToList(), keep.Where(n => n >= 1000).Select(Place).ToList(),
                corridors.Where(c => all.ContainsKey(c.from)).Select(c => new Corridor(number[c.from], number[c.to], c.line, c.half)).ToList(), Place(start), Place(goal));
        }
    }
}
