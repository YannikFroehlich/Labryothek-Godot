namespace Labryothek.Core
{
    /// <summary>
    /// Invents ground plans. Each belongs to a style that decides what one remembers of it (a great rotunda, a spiral, a wide gallery ...).
    /// The space that is left gets streets at irregular distances: straight corridors with clear corners, and a maze is made of their pieces.
    /// </summary>
    public sealed partial class PlanGenerator
    {
        public static readonly string[] Styles = { "rotunda", "gallery", "snail", "star", "palace", "warren" };

        private const double Between = 0.7; // the thinnest wall: bookcases on both sides have to fit
        private const double Bucket = 3.4;
        private const double Rim = 2.1; // where the outermost streets run

        private readonly Random random;
        private readonly double size;
        private readonly List<Room> rooms = new();
        private readonly List<Spot> crossings = new();
        private readonly List<(int from, int to, List<Spot> line, List<double> half)> corridors = new(); // rooms count from 0, crossings from 1000
        private readonly Dictionary<(int, int), List<(Spot at, double half, int corridor)>> taken = new();
        private List<double> columns = new(), rows = new(); // where the streets run
        private readonly Dictionary<(bool across, double at), (double half, double cost)> streets = new(); // each has its own width; the great ones are kept whole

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
            Lay(style);
            return Finish(style);
        }

        private void Lay(string style)
        {
            ports.ForEach(p => AddCrossing(p));
            switch (style)
            {
                case "rotunda": Rotunda(); break;
                case "gallery": Gallery(); break;
                case "snail": Snail(); break;
                case "star": Star(); break;
                case "palace": Palace(); break;
                default: Warren(); break;
            }
            if (columns.Count == 0)
                LayStreets();
            Scatter();
            Grow();
        }

        // ---- What makes a style ----

        /// <summary>
        /// A great round hall, with corridors that run round it in rings.
        /// </summary>
        private void Rotunda()
        {
            LayStreets(new[] { size / 2 }, new[] { size / 2 });
            double hall = Math.Min(4.6, size * 0.12);
            int middle = AddRoom(new(RoomShape.Round, Middle, hall, hall, 0, true));
            var rings = new List<List<int>>();
            for (double far = hall + 2.6; far < size / 2 - 2 && rings.Count < 2; far += Any(4.4, 5.6))
            {
                // Where the streets come in, so they meet it straight on
                var ring = new List<Spot>();
                foreach (var spot in columns.SelectMany(x => On(x - size / 2).Select(o => new Spot(x, size / 2 + o))).Concat(rows.SelectMany(z => On(z - size / 2).Select(o => new Spot(size / 2 + o, z)))).OrderBy(p => (p - Middle) is var o && Math.Min(Math.Abs(o.X), Math.Abs(o.Z)) < 0.01 ? 0 : 1 + random.NextDouble()))
                    if (ring.All(r => (r - spot).Length > 2.6))
                        ring.Add(spot);
                rings.Add(ring.OrderBy(p => Math.Atan2(p.Z - size / 2, p.X - size / 2)).Select(AddCrossing).ToList());
                IEnumerable<double> On(double off) => Math.Abs(off) < far * 0.8 ? new[] { -Math.Sqrt(far * far - off * off), Math.Sqrt(far * far - off * off) } : Array.Empty<double>();
                int count = ring.Count;
                bool wide = rings.Count == 1;
                for (int i = 0; i < count; i++)
                    if (wide || random.Next(100) < 75) // the first ring is whole, the others have gaps
                        Join(rings[^1][i], rings[^1][(i + 1) % count], wide ? 1.05 : 0.75, Arc(Place(rings[^1][i]), Place(rings[^1][(i + 1) % count])));
                if (size < 30) // no space for a second ring and rooms
                {
                    AddRooms(3, far, size);
                    break;
                }
                if (rings.Count == 2)
                    AddRooms((int)(size / 9), far + 3.5, size);
            }
            foreach (int i in Shuffled(rings[0].Where(i => StreetOf(Place(i), Middle) != null)).Take(random.Next(2, 4)))
                Join(middle, i, 0.8);
        }

        /// <summary>
        /// One long, wide gallery from one side to the other, with two or three sharp turns and rooms along it.
        /// </summary>
        private void Gallery()
        {
            bool turned = random.Next(2) == 0;
            int turns = size < 30 ? 2 : random.Next(2, 4);
            bool high = random.Next(2) == 0;
            // Along it, and aside of it
            var ends = Enumerable.Range(0, turns + 2).Select(i => 3 + (size - 6) * i / (turns + 1) + (i == 0 || i > turns ? 0 : Any(-1.2, 1.2))).ToList();
            var sides = Enumerable.Range(0, turns + 1).Select(i => size * (i % 2 == 0 == high ? Any(0.2, 0.32) : Any(0.66, 0.8))).ToList();
            LayStreets(turned ? sides : ends, turned ? ends : sides);
            Spot At(double along, double aside) => turned ? new(aside, along) : new(along, aside);
            for (int i = 0; i <= turns; i++)
            {
                Street(At(ends[i], sides[i]), At(ends[i + 1], sides[i]), 1.25);
                if (i < turns)
                    Street(At(ends[i + 1], sides[i]), At(ends[i + 1], sides[i + 1]), 1.25);
            }
            AddRooms((int)(size / 6), 0, size);
        }

        /// <summary>
        /// A corridor that winds round and round into the middle, with right angles; what lies in there is worth it.
        /// </summary>
        private void Snail()
        {
            double pitch = size < 30 ? 3.9 : 4.6, hall = size < 30 ? 2.6 : 3.4, most = size * (size < 30 ? 0.3 : 0.36);
            int begin = random.Next(4), way = random.Next(2) * 2 - 1;
            Spot Normal(int leg) => (((begin + way * leg) % 4 + 4) % 4) switch { 0 => new Spot(1, 0), 1 => new Spot(0, 1), 2 => new Spot(-1, 0), _ => new Spot(0, -1) };
            double Off(int leg) => hall + 1.9 + pitch * leg / 4;
            var corners = new List<Spot> { Middle, Middle + Normal(0) * Off(0) };
            for (int leg = 0; Off(leg + 1) < most; leg++)
                corners.Add(Middle + Normal(leg) * Off(leg) + Normal(leg + 1) * Off(leg + 1));
            LayStreets(corners.Select(c => c.X).Distinct(), corners.Select(c => c.Z).Distinct());
            AddRoom(new(random.Next(2) == 0 ? RoomShape.Cut : RoomShape.Round, Middle, hall, hall, 0, true));
            for (int i = 0; i + 1 < corners.Count; i++)
                Street(corners[i], corners[i + 1], 0.72 + 0.3 * i / corners.Count);
            AddRooms((int)(size / 7), most + 1, size);
        }

        /// <summary>
        /// Straight wings at any angle, from a hall in the middle to a room at each end.
        /// </summary>
        private void Star()
        {
            int wings = random.Next(5, 8);
            double begin = Any(0, 6.28), far = size / 2 - 4.4;
            int middle = AddRoom(new(random.Next(2) == 0 ? RoomShape.Cut : RoomShape.Round, Middle, Math.Min(4, size * 0.11), Math.Min(4, size * 0.11), begin, true));
            for (int i = 0; i < wings; i++)
            {
                double angle = begin + i * 6.283 / wings;
                double end = far / Math.Max(Math.Abs(Math.Cos(angle)), Math.Abs(Math.Sin(angle))) * 0.93;
                int last = middle;
                for (double at = 7.2; at < end - 4; at += Any(3.8, 5))
                {
                    int here = AddCrossing(Round(angle, at));
                    Join(last, here, 1.1);
                    last = here;
                }
                if (RandomRoom(Round(angle, end), Any(2, 3), angle) is var room && Fits(room))
                    Join(last, AddRoom(room), 1.0);
            }
        }

        /// <summary>
        /// Laid out by an architect: large halls in rows, joined by broad straight corridors; behind them it becomes a maze again.
        /// </summary>
        private void Palace()
        {
            int across = size < 30 ? 2 : 3;
            double space = size / across;
            List<double> Axis() => Enumerable.Range(0, across).Select(i => (i + 0.5) * space + Any(-1.2, 1.2)).ToList();
            var (xs, zs) = (Axis(), Axis());
            LayStreets(xs, zs);
            foreach (double z in zs)
                foreach (double x in xs)
                {
                    var shape = new[] { RoomShape.Square, RoomShape.Cut, RoomShape.Apse, RoomShape.Cross, RoomShape.Round, RoomShape.Bent }[random.Next(6)];
                    double wide = space * Any(0.22, 0.3), deep = shape is RoomShape.Round ? wide : wide * Any(0.6, 0.95);
                    AddRoom(new(shape, new(x, z), wide, deep, random.Next(4) * Math.PI / 2, random.Next(100) < 55));
                }
            for (int i = 0; i < across; i++)
                for (int j = 0; j + 1 < across; j++)
                {
                    if (random.Next(100) < 70)
                        Street(new(xs[j], zs[i]), new(xs[j + 1], zs[i]), 1.05);
                    if (random.Next(100) < 70)
                        Street(new(xs[i], zs[j]), new(xs[i], zs[j + 1]), 1.05);
                }
        }

        /// <summary>
        /// Not built at once: many rooms, and the ways that were left between them.
        /// </summary>
        private void Warren() => AddRooms((int)(size * size / 95), 0, size);

        // ---- Streets ----

        /// <summary>
        /// Decides where the streets run: from one side to the other, at irregular distances.
        /// </summary>
        private void LayStreets(IEnumerable<double>? columns = null, IEnumerable<double>? rows = null)
        {
            List<double> Fill(IEnumerable<double> given)
            {
                var all = new List<double>();
                var ends = given.Where(g => g > Rim + 2.4 && g < size - Rim - 2.4).Append(Rim).Append(size - Rim).Order().ToList();
                for (int i = 0; i + 1 < ends.Count; i++)
                {
                    all.Add(ends[i]);
                    double gap = ends[i + 1] - ends[i];
                    int parts = Math.Max(1, (int)Math.Round(gap / Any(3, 3.7)));
                    var widths = Enumerable.Range(0, parts).Select(_ => Any(0.8, 1.25)).ToList();
                    for (int part = 1; part < parts; part++)
                        all.Add(ends[i] + gap * widths.Take(part).Sum() / widths.Sum());
                }
                all.Add(ends[^1]);
                return all;
            }
            (this.columns, this.rows) = (Fill((columns ?? Array.Empty<double>()).Concat(ports.Select(p => p.X)).Distinct()), Fill((rows ?? Array.Empty<double>()).Concat(ports.Select(p => p.Z)).Distinct()));
            foreach (var (across, at) in this.rows.Select(r => (true, r)).Concat(this.columns.Select(c => (false, c))))
                streets[(across, at)] = random.Next(100) < 35 ? (Any(0.85, 1.2), 0) : (random.Next(100) < 55 ? Any(0.56, 0.66) : Any(0.65, 0.85), Any(1, 4));
        }

        /// <summary>
        /// The street that leads straight from one place to another, or null.
        /// </summary>
        private (double half, double cost)? StreetOf(Spot a, Spot b) =>
            Math.Abs(a.Z - b.Z) < 1e-6 && streets.TryGetValue((true, a.Z), out var row) ? row : Math.Abs(a.X - b.X) < 1e-6 && streets.TryGetValue((false, a.X), out var column) ? column : null;

        /// <summary>
        /// A corridor along a street, with a crossing where others meet it; it may begin and end in rooms.
        /// </summary>
        private void Street(Spot from, Spot to, double half)
        {
            bool across = Math.Abs(from.Z - to.Z) < 1e-6;
            double begin = across ? from.X : from.Z, end = across ? to.X : to.Z;
            var stops = (across ? columns : rows).Where(l => l > Math.Min(begin, end) + 1.6 && l < Math.Max(begin, end) - 1.6).Append(begin).Append(end).Order().ToList();
            int last = -1;
            foreach (double stop in stops)
            {
                var at = across ? new Spot(stop, from.Z) : new Spot(from.X, stop);
                int room = rooms.FindIndex(r => (r.Middle - at).Length < 0.01);
                if (room < 0 && rooms.Any(r => r.Distance(at) < 1.3))
                    continue;
                int known = crossings.FindIndex(c => (c - at).Length < 0.01);
                int here = room >= 0 ? room : known >= 0 ? known + 1000 : AddCrossing(at);
                if (last >= 0)
                    Join(last, here, half);
                last = here;
            }
        }

        // ---- Rooms, crossings, corridors ----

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
        /// Rooms where two streets meet, whose middle is so far from the middle of the plan.
        /// </summary>
        private void AddRooms(int count, double from, double to)
        {
            if (columns.Count == 0)
                LayStreets();
            for (int tries = 0; count > 0 && tries < 400; tries++)
            {
                double wide = Any(1.5, tries < 100 ? 3.8 : 2.4);
                var at = new Spot(columns[random.Next(columns.Count)], rows[random.Next(rows.Count)]);
                if ((at - Middle).Length is var far && (far < from || far > to))
                    continue;
                var room = RandomRoom(at, wide, (random.Next(4) + (random.Next(100) < 20 ? 0.5 : 0)) * Math.PI / 2);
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
        /// Crossings where streets meet, in all the space that is left. Some are missing, so not every street can be left at every corner.
        /// </summary>
        private void Scatter()
        {
            foreach (double x in columns)
                foreach (double z in rows)
                    if (new Spot(x, z) is var at && random.Next(100) < 84 && crossings.All(c => (c - at).Length > 2.1) && rooms.All(r => r.Distance(at) > 1.35) && Near(at).All(t => (t.at - at).Length > t.half + 0.6 + Between))
                        AddCrossing(at);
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
        /// Digs a corridor between two places, if nothing else is in the way.
        /// </summary>
        /// <param name="line">Along this line; null = straight.</param>
        private bool Join(int from, int to, double half, List<Spot>? line = null)
        {
            if (corridors.Any(c => (c.from, c.to) == (from, to) || (c.to, c.from) == (from, to)))
                return false;
            Spot a = Place(from), way = Place(to) - a;
            int count = Math.Max(4, (int)(way.Length / 0.4));
            line ??= Enumerable.Range(0, count + 1).Select(i => a + way * ((double)i / count)).ToList();
            return Dig(from, to, line, half) || half > 0.6 && Dig(from, to, line, Math.Max(0.56, half * 0.75));
        }

        private bool Dig(int from, int to, List<Spot> line, double half)
        {
            var halves = Enumerable.Repeat(half, line.Count).ToList();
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
            // Along the streets, the great ones first: so they stay whole and one can look far. Any other way only where there is no street
            var pairs = (from a in nodes from b in nodes where a < b
                         let street = StreetOf(Place(a), Place(b)) where Far(a, b) < (street == null ? 5.5 : 8)
                         orderby (street?.cost ?? 9) + Far(a, b) * 0.3 + Any(0, 2.5) select (a, b, street, half: street?.half ?? Any(0.56, 0.8))).ToList();
            foreach (var (a, b, street, half) in pairs)
                if (Part(a) != Part(b) && (street != null || Large(a) && Large(b)) && Join(a, b, half))
                    part[Part(a)] = Part(b);
            bool Large(int node) => nodes.Count(n => Part(n) == Part(node)) > 3; // no crooked way to a single corner; that is left out
            int loops = (int)(corridors.Count * 0.18);
            foreach (var (a, b, street, half) in Shuffled(pairs))
                if (loops > 0 && (street != null || random.Next(100) < 12) && Part(a) == Part(b) && Steps(a).TryGetValue(b, out double way) && way > 13 && Join(a, b, half))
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
        /// The largest part of the plan that hangs together.
        /// </summary>
        private List<int> Largest()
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
            return all.Keys.Order().ToList();
        }

        /// <summary>
        /// Leaves out what is not joined to the rest, and puts start and goal as far apart as it goes.
        /// </summary>
        private Plan Finish(string style)
        {
            var keep = Largest();
            int start = Steps(keep[0]).MaxBy(n => n.Value + (n.Key < 1000 ? -100 : 0)).Key;
            var ways = Steps(start);
            int goal = ways.MaxBy(n => n.Value + (n.Key < 1000 ? 6 : 0)).Key; // rather in a room
            var number = keep.Select((node, i) => (node, i)).ToDictionary(n => n.node, n => n.i);
            return new Plan(style, size, size, keep.Where(n => n < 1000).Select(n => rooms[n]).ToList(), keep.Where(n => n >= 1000).Select(Place).ToList(),
                corridors.Where(c => keep.Contains(c.from)).Select(c => new Corridor(number[c.from], number[c.to], c.line, c.half)).ToList(), Place(start), Place(goal));
        }
    }
}
