namespace Labryothek.Core
{
    /// <summary>
    /// Something that stands in the way on a ground plan: a door across a corridor, a bookcase that moves, a wardrobe. A box, seen from above.
    /// </summary>
    public sealed class Block
    {
        public Spot At { get; init; }

        /// <summary>
        /// Which way one goes through it (or steps out of the wardrobe): (cos, sin).
        /// </summary>
        public double Turn
        {
            get => turn;
            init => (turn, Way) = (value, new(Math.Cos(value), Math.Sin(value)));
        }
        private readonly double turn;
        public double Wide { get; init; } // to each side
        public double Deep { get; init; } // from its middle to its front

        /// <summary>
        /// The key a door needs; null = no door.
        /// </summary>
        public KeyColor? Color { get; init; }

        /// <summary>
        /// A door that was unlocked. Only its frame is in the way then.
        /// </summary>
        public bool Open { get; set; }

        /// <summary>
        /// One can look over it, and duck behind it.
        /// </summary>
        public bool Low { get; init; }

        public const double Passage = 0.56; // half of the opening of a door

        public Spot Way { get; private init; } = new(1, 0);

        /// <summary>
        /// How far a place is from it; negative inside.
        /// </summary>
        public double Distance(Spot at)
        {
            Spot away = at - At, way = Way;
            double along = Math.Abs(away.Dot(way)) - Deep, aside = Math.Abs(away.Cross(way));
            if (Open && Wide <= Passage + 0.02)
                return 9;
            aside = Open ? Math.Abs(aside - (Wide + Passage) / 2) - (Wide - Passage) / 2 : aside - Wide;
            return new Spot(Math.Max(along, 0), Math.Max(aside, 0)).Length + Math.Min(Math.Max(along, aside), 0);
        }
    }

    /// <summary>
    /// A gap between the books of a bookcase where something small can lie.
    /// </summary>
    /// <param name="Wall">The middle of its piece of wall.</param>
    /// <param name="Front">Where somebody stands to reach it.</param>
    public sealed record Nook(Spot Wall, Spot Front);

    /// <summary>
    /// What the game puts into a ground plan. It thinks in places (rooms and crossings) and the corridors between them.
    /// </summary>
    public sealed partial class Plan
    {
        /// <summary>
        /// The keys, each in the <see cref="Nooks"/> one reaches from there.
        /// </summary>
        public List<(Spot At, KeyColor Color)> Keys { get; } = new();
        public List<Nook> Nooks { get; } = new();
        public List<Block> Doors { get; } = new();
        public List<Block> Wardrobes { get; } = new();

        /// <summary>
        /// The bookcases that move, by the corridor they close.
        /// </summary>
        public Dictionary<int, Block> Shelves { get; } = new();

        private IEnumerable<Block> Blocks => Doors.Concat(Wardrobes).Concat(Shelves.Values).Concat(Secret != null ? new[] { Secret } : Array.Empty<Block>());

        public int Places => Rooms.Count + Crossings.Count;
        public Spot Place(int number) => number < Rooms.Count ? Rooms[number].Middle : Crossings[number - Rooms.Count];

        private int StartPlace => Enumerable.Range(0, Places).MinBy(p => (Place(p) - Start).Length);
        private int GoalPlace => Enumerable.Range(0, Places).MinBy(p => (Place(p) - Goal).Length);

        /// <summary>
        /// The length of the way from one place to all that can be reached, and the corridor one comes in by.
        /// </summary>
        /// <param name="closed">Corridors nobody gets through.</param>
        public Dictionary<int, (double Far, int By)> Steps(int from, IReadOnlySet<int>? closed = null)
        {
            var steps = new Dictionary<int, (double Far, int By)> { [from] = (0, -1) };
            var queue = new PriorityQueue<int, double>();
            queue.Enqueue(from, 0);
            while (queue.TryDequeue(out int place, out double far))
                if (far <= steps[place].Far)
                    foreach (int c in Leading[place])
                    {
                        if (closed?.Contains(c) == true)
                            continue;
                        var corridor = Corridors[c];
                        int next = corridor.From == place ? corridor.To : corridor.From;
                        double way = far + (Place(corridor.From) - Place(corridor.To)).Length;
                        if (!steps.TryGetValue(next, out var known) || way < known.Far)
                        {
                            steps[next] = (way, c);
                            queue.Enqueue(next, way);
                        }
                    }
            return steps;
        }

        /// <summary>
        /// The corridors with a door that is still locked, or the bookcase of the riddle.
        /// </summary>
        /// <param name="locked">False = as if no door was: only that bookcase.</param>
        public HashSet<int> Shut(bool locked = true) => Doors.Where(d => locked && !d.Open).Select(d => Enumerable.Range(0, Corridors.Count).First(c => Across(c)?.At == d.At)).Concat(Secret != null ? new[] { Riddle!.Corridor } : Array.Empty<int>()).ToHashSet();

        private ILookup<int, int>? leading;
        private ILookup<int, int> Leading => leading ??= Enumerable.Range(0, Corridors.Count)
            .SelectMany(c => new[] { (place: Corridors[c].From, c), (place: Corridors[c].To, c) }).ToLookup(p => p.place, p => p.c);

        private List<Block>? arches;

        /// <summary>
        /// Where a corridor opens into a room, at its narrowest there: an arch stands there, <see cref="Block.Wide"/> to each side open.
        /// </summary>
        public IReadOnlyList<Block> Arches
        {
            get
            {
                if (arches != null)
                    return arches;
                arches = new();
                for (int number = 0; number < Corridors.Count; number++)
                {
                    var (line, half) = (Corridors[number].Line, Corridors[number].Half);
                    bool Inside(int i) => Rooms.Any(r => r.Distance(line[i]) < 0.45);
                    for (int i = 1; i < line.Count; i++)
                    {
                        if (Inside(i) == Inside(i - 1))
                            continue;
                        int step = Inside(i) ? -1 : 1, from = Inside(i) ? i - 1 : i;
                        var best = Enumerable.Range(0, 6).Select(n => from + n * step).Where(n => n > 0 && n < line.Count - 1 && !Inside(n)).Select(n =>
                        {
                            var way = line[n + 1] - line[n - 1];
                            way *= 1 / way.Length;
                            Spot aside = new(-way.Z, way.X);
                            double Wall(int side)
                            {
                                double far = 0;
                                while (far < 2.5 && Bare(line[n].X + aside.X * side * far, line[n].Z + aside.Z * side * far) < 0)
                                    far += 0.02;
                                return far;
                            }
                            double right = Wall(1), left = Wall(-1);
                            return new Block { At = line[n] + aside * ((right - left) / 2), Turn = Math.Atan2(way.Z, way.X), Wide = (right + left) / 2, Deep = 0.16 };
                        }).Where(a => a.Wide is > 0.4 and < 1.5
                            // Not where a door or a bookcase may come, and no two into each other
                            && Enumerable.Range(0, Corridors.Count).All(c => Across(c) is not { } spot || (spot.At - a.At).Length > 0.72)
                            && Wardrobes.All(w => PillarsOf(a).All(p => w.Distance(p.At) > 0.35)) && arches.All(o => (a.At - o.At).Length > a.Wide + o.Wide + 0.4)).MinBy(a => a.Wide);
                        if (best != null)
                            arches.Add(best);
                    }
                }
                return arches;
            }
        }

        private static IEnumerable<Block> PillarsOf(Block arch) =>
            new[] { -1, 1 }.Select(side => new Block { At = arch.At + new Spot(-arch.Way.Z, arch.Way.X) * (side * (arch.Wide + 0.08)), Turn = arch.Turn, Wide = 0.16, Deep = 0.16 });

        /// <summary>
        /// What the arches stand on. Neither furniture nor anything on the walls comes near them.
        /// </summary>
        public IReadOnlyList<Block> Pillars => pillars ??= Arches.SelectMany(PillarsOf).ToList();
        private List<Block>? pillars;

        /// <summary>
        /// Where a bookcase stands or may come to stand one day: it would cut off whatever the wall behind it has.
        /// </summary>
        public IReadOnlyList<Block> ShelfPlaces => shelfPlaces ??= Enumerable.Range(0, Corridors.Count).Select(Across).Where(s => s is { Wide: < 0.85 }).Select(s => new Block { At = s!.At, Turn = s.Turn, Wide = s.Wide, Deep = 0.5 }).ToList();
        private List<Block>? shelfPlaces;

        private readonly Dictionary<int, Block?> across = new();

        /// <summary>
        /// The place where a door or a bookcase closes a corridor, straight across between two walls; null if there is none.
        /// </summary>
        public Block? Across(int number)
        {
            if (across.TryGetValue(number, out var known))
                return known;
            var (line, half) = (Corridors[number].Line, Corridors[number].Half);
            Spot from = Place(Corridors[number].From), to = Place(Corridors[number].To);
            foreach (int i in Enumerable.Range(1, Math.Max(0, line.Count - 2)).OrderBy(i => Math.Abs(i - line.Count / 2)))
            {
                var at = line[i];
                if (half[i] > 1.3 || (at - from).Length < 1.2 || (at - to).Length < 1.2 || Rooms.Any(r => r.Distance(at) < 0.7) || (at - Start).Length < 2 || (at - Goal).Length < 1.5 || OnStairs(at, 0.9))
                    continue;
                var way = line[i + 1] - line[i - 1];
                way *= 1 / way.Length;
                double wide = -Walls1(at);
                Spot aside = new(-way.Z, way.X);
                // Walls to both sides, and no junction right beside it
                if (Math.Abs(wide - half[i]) < 0.12 && new[] { -0.45, 0.45 }.All(a => Math.Abs(-Walls1(at + way * a) - wide) < 0.16)
                    && new[] { -1, 1 }.All(side => Walls1(at + aside * (side * (wide + 0.15))) > 0.02))
                    return across[number] = new Block { At = at, Turn = Math.Atan2(way.Z, way.X), Wide = wide + 0.12, Deep = 0.1 };
            }
            return across[number] = null;
            double Walls1(Spot at) => Bare(at.X, at.Z);
        }

        /// <summary>
        /// Locks the way to the goal, hides the key, locks the way to that key and so on; then wardrobes and bookcases that move.
        /// </summary>
        /// <returns>False if the plan has no good places for so many doors.</returns>
        internal bool Furnish(int keys, Random random)
        {
            int start = StartPlace;
            if (!Lock(GoalPlace, new HashSet<int>(), keys))
                return false;
            PutWardrobes(random);
            PutShelves(random);
            if (Shelves.Count == 0 || !PutNooks(random))
                return false;
            PutThings(random);
            return true;

            bool Lock(int target, IReadOnlySet<int> closed, int left)
            {
                if (left == 0)
                    return true;
                var steps = Steps(start, closed);
                var way = new List<int>();
                for (int at = target; steps[at].By is >= 0 and var by; at = Corridors[by].From == at ? Corridors[by].To : Corridors[by].From)
                    way.Add(by);
                foreach (int corridor in way.Select((c, i) => (c, wish: i * 0.6 + random.NextDouble() * way.Count)).OrderByDescending(c => c.wish).Select(c => c.c).ToList()) // rather with more behind it than one dead end
                {
                    if (Across(corridor) is not { } spot)
                        continue;
                    var now = closed.Append(corridor).ToHashSet();
                    var side = Steps(start, now);
                    if (side.ContainsKey(target) || side.Count < Places * 0.17 * left)
                        continue; // there is a way round it, or hardly anything left to search
                    foreach (int key in side.Keys.Where(p => p != start && side[p].Far > 6).OrderByDescending(p => Math.Min((Place(p) - spot.At).Length, Keys.Select(k => (Place(p) - k.At).Length).Append(side[p].Far).Min()) + random.NextDouble() * 9).Take(6).ToList())
                        if (Lock(key, now, left - 1))
                        {
                            var color = (KeyColor)(left - 1);
                            Keys.Add((Place(key), color));
                            Doors.Add(new Block { At = spot.At, Turn = spot.Turn, Wide = spot.Wide, Deep = spot.Deep, Color = color });
                            return true;
                        }
                }
                return false;
            }
        }

        private bool Occupied(Spot at, double near) => (at - Start).Length < near || (at - Goal).Length < near || Keys.Any(k => (k.At - at).Length < near) || Blocks.Any(b => (b.At - at).Length < near);

        /// <summary>
        /// Moves every key from the middle of its place into a bookcase that can be seen from there, and leaves gaps for the lighters in others.
        /// </summary>
        private bool PutNooks(Random random)
        {
            var all = (from wall in Walls from i in Enumerable.Range(0, wall.Count) let a = wall[i] let b = wall[(i + 1) % wall.Count] where (b - a).Length > 0.8
                       let middle = (a + b) * 0.5 let out1 = new Spot(a.Z - b.Z, b.X - a.X) * (1 / (b - a).Length)
                       let outwards = Bare(middle.X + out1.X * 0.2, middle.Z + out1.Z * 0.2) > 0 ? out1 * -1 : out1
                       let nook = new Nook(middle, middle + outwards * 0.42)
                       where Distance(nook.Front.X, nook.Front.Z) < -0.38 && !OnStairs(middle, 0.6) && !Blocks.Any(block => block.Distance(middle) < 0.6) && !Pillars.Any(p => p.Distance(middle) < (b - a).Length / 2 + 0.15) select nook).OrderBy(_ => random.Next()).ToList();
            for (int i = 0; i < Keys.Count; i++)
            {
                var (at, color) = Keys[i];
                if (all.FirstOrDefault(n => (n.Front - at).Length is > 0.9 and < 4 && Clear(at, n.Front) && Nooks.All(o => (o.Front - n.Front).Length > 1)) is not { } nook)
                    return false;
                Nooks.Add(nook);
                Keys[i] = (nook.Front, color);
            }
            foreach (var nook in all)
                if (Nooks.Count < Keys.Count + Corridors.Count / 4 + 4 && !Occupied(nook.Front, 1) && Nooks.All(n => (n.Front - nook.Front).Length > 3))
                    Nooks.Add(nook);
            return true;
        }

        /// <summary>
        /// Wardrobes stand against walls with enough space to get past them.
        /// </summary>
        private void PutWardrobes(Random random)
        {
            const double half = 0.45, deep = 0.22;
            int count = Math.Max(3, (int)(Wide * Deep / 170));
            var pieces = (from wall in Walls from i in Enumerable.Range(0, wall.Count) select (a: wall[i], b: wall[(i + 1) % wall.Count])).OrderBy(_ => random.Next());
            foreach (var (a, b) in pieces)
            {
                var along = b - a;
                if (along.Length < 0.55)
                    continue;
                along *= 1 / along.Length;
                var middle = (a + b) * 0.5;
                Spot outwards = new(-along.Z, along.X);
                if (Bare(middle.X + outwards.X * 0.2, middle.Z + outwards.Z * 0.2) > 0)
                    outwards *= -1;
                double Off(double aside, double ahead) => Bare(middle.X + along.X * aside + outwards.X * ahead, middle.Z + along.Z * aside + outwards.Z * ahead);
                if (new[] { -half, half }.Any(s => Off(s, -0.12) < 0.02 || Off(s, 0.12) > 0.02) // a wall behind all of it, nothing in front
                    || Off(0, 0.85) > -0.36 || new[] { -half, 0, half }.Any(s => Off(s, 1.45) > -0.05) || Occupied(middle, 2) || OnStairs(middle, 1) || Wardrobes.Any(w => (w.At - middle).Length < 6.5))
                    continue;
                var wardrobe = new Block { At = middle + outwards * (deep + 0.05), Turn = Math.Atan2(outwards.Z, outwards.X), Wide = half, Deep = deep };
                if (Parts(wardrobe.At, 2.4, wardrobe) > Parts(wardrobe.At, 2.4))
                    continue; // nobody would get past it
                Wardrobes.Add(wardrobe);
                if (Wardrobes.Count == count)
                    return;
            }
        }

        /// <summary>
        /// Into how many parts the space around a place falls for the player, with these in the way, too.
        /// </summary>
        private int Parts(Spot around, double reach, params Block[] blocks)
        {
            const double mesh = 0.14, shoulders = 0.4; // more than Way needs: it looks at fewer places
            int far = (int)(reach / mesh);
            var free = new HashSet<(int c, int r)>();
            for (int c = -far; c <= far; c++)
                for (int r = -far; r <= far; r++)
                    if (around + new Spot(c * mesh, r * mesh) is var at && Distance(at.X, at.Z) < -shoulders && blocks.All(b => b.Distance(at) >= shoulders))
                        free.Add((c, r));
            int parts = 0;
            while (free.Count > 0)
            {
                var open = new Queue<(int c, int r)>(new[] { free.First() });
                free.Remove(open.Peek());
                int size = 0;
                for (; open.TryDequeue(out var at); size++)
                    foreach (var next in new[] { (at.c + 1, at.r), (at.c - 1, at.r), (at.c, at.r + 1), (at.c, at.r - 1) })
                        if (free.Remove(next))
                            open.Enqueue(next);
                if (size > 5)
                    parts++;
            }
            return parts;
        }

        // ---- Bookcases that move ----

        /// <summary>
        /// Whether a bookcase may stand across this corridor: it is no wider than one, and everything can still be reached some other way.
        /// </summary>
        /// <param name="gone">Where one was taken away for it.</param>
        public bool ShelfFits(int corridor, int gone = -1) => ShelfStands(corridor)
            && Steps(StartPlace, Shelves.Keys.Where(c => c != gone).Append(corridor).ToHashSet()).Count == Places; // doors are the only way to what is behind them, so they stay that

        /// <summary>
        /// Whether there is room for one, whatever it closes.
        /// </summary>
        private bool ShelfStands(int corridor)
        {
            if (Secret != null && Riddle!.Corridor == corridor)
                return false;
            if (Shelves.ContainsKey(corridor) || Across(corridor) is not { Wide: < 0.85 } spot || Occupied(spot.At, 1.6) || Nooks.Any(n => (n.Front - spot.At).Length < 1.2))
                return false;
            var shelf = new Block { At = spot.At, Turn = spot.Turn, Wide = spot.Wide, Deep = 0.55 };
            return !Things.Any(t => t.Block is { } block && Rim(block).Any(p => shelf.Distance(p) < 0.05)); // it would come to stand in the middle of it
        }

        private void PutShelves(Random random)
        {
            int count = Math.Max(2, Corridors.Count / 28);
            foreach (int corridor in Enumerable.Range(0, Corridors.Count).OrderBy(_ => random.Next()))
                if (Shelves.Count < count && ShelfFits(corridor))
                    PutShelf(corridor);
        }

        private void PutShelf(int corridor)
        {
            var spot = Across(corridor)!;
            Shelves[corridor] = new Block { At = spot.At, Turn = spot.Turn, Wide = spot.Wide, Deep = 0.5 };
        }

        /// <returns>False if it does not fit there.</returns>
        public bool MoveShelf(int from, int to)
        {
            if (!Shelves.ContainsKey(from) || !ShelfFits(to, gone: from))
                return false;
            Shelves.Remove(from);
            PutShelf(to);
            return true;
        }

        /// <summary>
        /// All of them at once to where they stood when the maze was left.
        /// </summary>
        internal void StandShelves(IReadOnlyCollection<int> corridors)
        {
            var gone = Shelves.Keys.Except(corridors).ToList(); // first all away: one after the other they could cut something off
            foreach (int corridor in gone)
                Shelves.Remove(corridor);
            foreach (int corridor in corridors.Where(c => c >= 0 && c < Corridors.Count).Except(Shelves.Keys).Take(gone.Count).ToList())
                if (ShelfFits(corridor))
                    PutShelf(corridor);
        }

        /// <summary>
        /// The way to the goal, or if a door is in between, to the nearest key that can be fetched now, or else to the next book of the riddle.
        /// </summary>
        public List<Spot> WayOn(Spot from, Func<KeyColor, bool> held)
        {
            bool Through(Block block) => block.Color is { } color && held(color);
            var shared = Again(ref onFoot, held);
            shared.Locked = true;
            var way = Way(from, Target, Through, double.MaxValue, shared);
            return way.Count > 0 ? way : Keys.Where(k => !held(k.Color)).Select(k => Way(from, k.At, Through, double.MaxValue, shared)).Where(w => w.Count > 0).MinBy(w => w.Count)
                ?? (Secret != null && Riddle is { Solved: false } riddle ? Way(from, riddle.Books[riddle.Pulled].Nook.Front, Through, double.MaxValue, shared) : way);
        }

        /// <summary>
        /// Where the player has to go: to the goal, or later back to the start with it.
        /// </summary>
        public Spot Target => Homewards ? Start : Goal;
        public bool Homewards { get; set; }
    }
}
