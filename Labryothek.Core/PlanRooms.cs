namespace Labryothek.Core
{
    /// <summary>
    /// What a room is for; it decides what stands in there.
    /// </summary>
    public enum RoomTheme { Reading, Fireside, Archive, Garden, Study, Statues }

    /// <summary>
    /// A piece of furniture or a plant.
    /// </summary>
    /// <param name="Kind">One of the pieces of Sculpting/furniture.py, or "carpet" or "ring" (of candles, under the ceiling).</param>
    /// <param name="Turn">Which way its front looks: (cos, sin).</param>
    /// <param name="Size">Of a carpet or ring.</param>
    /// <param name="Block">What of it is in the way; null = nothing.</param>
    public sealed record Thing(string Kind, Spot At, double Turn, Block? Block, double Size = 1);

    public sealed partial class Plan
    {
        // Half as wide and half as deep as each piece is, and whether one can look over it
        private static readonly Dictionary<string, (double Wide, double Deep, bool Low)> Sizes = new()
        {
            ["armchair"] = (0.23, 0.23, true), ["sofa"] = (0.44, 0.24, true), ["desk"] = (0.42, 0.21, true), ["chair"] = (0.14, 0.16, true), ["roundtable"] = (0.4, 0.4, true),
            ["globe"] = (0.24, 0.24, true), ["ladder"] = (0.17, 0.21, true), ["lectern"] = (0.17, 0.14, true), ["clock"] = (0.16, 0.1, false), ["cabinet"] = (0.29, 0.17, false),
            ["chest"] = (0.27, 0.16, true), ["fireplace"] = (0.58, 0.22, false), ["column"] = (0.23, 0.23, false), ["bust"] = (0.13, 0.13, true), ["candelabrum"] = (0.12, 0.12, true),
            ["palm"] = (0.16, 0.16, true), ["fern"] = (0.13, 0.13, true), ["bigleaf"] = (0.15, 0.15, true), ["shrub"] = (0.15, 0.15, true), ["snakeplant"] = (0.13, 0.13, true), ["ficus"] = (0.15, 0.15, true),
            ["ivystand"] = (0.15, 0.15, true), ["lily"] = (0.13, 0.13, true), ["dragontree"] = (0.14, 0.14, true), ["withered"] = (0.14, 0.14, true)
        };

        // How far leaves reach out over the pot: they may touch a wall, but not grow through it
        private static readonly Dictionary<string, double> Leaves = new()
        {
            ["palm"] = 0.44, ["fern"] = 0.27, ["bigleaf"] = 0.38, ["shrub"] = 0.17, ["snakeplant"] = 0.14, ["ficus"] = 0.23, ["ivystand"] = 0.19, ["lily"] = 0.24, ["dragontree"] = 0.3, ["withered"] = 0.25
        };

        public List<Thing> Things { get; } = new();
        public Dictionary<Room, RoomTheme> Themes { get; } = new();

        private static readonly string[] Plants = Leaves.Keys.ToArray();
        private const double Tile = 2;
        private readonly Dictionary<(int, int), List<Block>> tiles = new(); // the blocks of the things, by where they are near

        private void Put(Thing thing)
        {
            Things.Add(thing);
            if (thing.Block is not { } block)
                return;
            double reach = Math.Max(block.Wide, block.Deep) * 1.42 + 1;
            for (int c = (int)Math.Floor((block.At.X - reach) / Tile); c <= (block.At.X + reach) / Tile; c++)
                for (int r = (int)Math.Floor((block.At.Z - reach) / Tile); r <= (block.At.Z + reach) / Tile; r++)
                    (tiles.TryGetValue((c, r), out var near) ? near : tiles[(c, r)] = new()).Add(block);
        }

        private List<Block>? ThingsNear(double x, double z) => tiles.GetValueOrDefault(((int)Math.Floor(x / Tile), (int)Math.Floor(z / Tile)));

        private static Thing Piece(string kind, Spot at, double turn)
        {
            var (wide, deep, low) = Sizes[kind];
            return new(kind, at, turn, new Block { At = at, Turn = turn, Wide = wide, Deep = deep, Low = low });
        }

        /// <summary>
        /// Furnishes the rooms, each after its theme, and puts something here and there along the wider corridors.
        /// </summary>
        private void PutThings(Random random)
        {
            double Any(double from, double to) => from + (to - from) * random.NextDouble();
            var deck = new Queue<string>();
            string Plant() // none comes twice before all of them were there
            {
                if (deck.Count == 0)
                    foreach (var kind in Plants.OrderBy(_ => random.Next()))
                        deck.Enqueue(kind);
                return deck.Dequeue();
            }
            static double Angle(Spot way) => Math.Atan2(way.Z, way.X);

            // Places along the walls, with the way out of the wall
            var walls = new List<(Spot At, Spot Out, Room? Room)>();
            foreach (var wall in Walls)
                for (int i = 0; i < wall.Count; i++)
                {
                    Spot a = wall[i], along = wall[(i + 1) % wall.Count] - a;
                    if (along.Length < 0.2)
                        continue;
                    Spot outwards = new Spot(-along.Z, along.X) * (1 / along.Length), middle = a + along * 0.5;
                    if (Bare(middle.X + outwards.X * 0.2, middle.Z + outwards.Z * 0.2) > 0)
                        outwards *= -1;
                    int parts = Math.Max(1, (int)(along.Length / 0.35));
                    for (int part = 0; part < parts; part++)
                        if (a + along * ((part + 0.5) / parts) is var at)
                            walls.Add((at, outwards, Rooms.FirstOrDefault(r => r.Distance(at) < 0.12)));
                }

            var themes = Enum.GetValues<RoomTheme>().OrderBy(_ => random.Next()).ToList();
            int number = 0;
            foreach (var room in Rooms.OrderByDescending(r => r.Reach))
            {
                var theme = Themes[room] = themes[number++ % themes.Count];
                var places = walls.Where(w => w.Room == room).OrderBy(_ => random.Next()).ToList();
                double small = Math.Min(room.Wide, room.Deep);
                bool free = !Occupied(room.Middle, 1.1);

                // Where one comes in; what matters most in the room stands far from there, and is seen first
                var doors = Arches.Select(a => a.At).Where(a => room.Distance(a) < 1.4).DefaultIfEmpty(room.Middle).ToList();
                var far = places.OrderByDescending(p => doors.Min(d => (d - p.At).Length)).ToList();
                double first = Any(0, 2 * Math.PI);
                var round = places.OrderBy(p => (Angle(p.At - room.Middle) - first + 4 * Math.PI) % (2 * Math.PI)).ToList(); // one after the other along the walls
                var corners = places.OrderBy(p => places.Any(q => (q.At - p.At).Length < 0.6 && q.Out.Dot(p.Out) < 0.5) ? 0 : 1).ToList();

                // Something along the walls: as many of them as find a place that far from the last one
                int Along(IEnumerable<(Spot At, Spot Out, Room? Room)> order, Func<string> kind, int count, double apart)
                {
                    var stand = new List<Spot>();
                    foreach (var (at, outwards, _) in order)
                        if (stand.Count < count && stand.All(s => (s - at).Length > apart) && AtWall(kind(), at, outwards) is { } thing && Fit(room, thing))
                            stand.Add(at);
                    return stand.Count;
                }
                // Beside something that stands at a wall, at the same wall
                Thing? Beside(Thing thing, string kind, int side, double gap)
                {
                    Spot way = thing.Block!.Way, aside = new Spot(-way.Z, way.X) * side, at = thing.At + aside * (thing.Block.Wide + Sizes[kind].Wide + gap) - way * thing.Block.Deep;
                    var (wall, outwards, _) = places.MinBy(p => (p.At - at).Length);
                    return (wall - at).Length < 0.32 ? AtWall(kind, wall, outwards) : null;
                }
                // The same to both sides, or nothing
                void Flank(Thing thing, string kind, double gap)
                {
                    if (Beside(thing, kind, -1, gap) is { } one && Beside(thing, kind, 1, gap) is { } other)
                        Fit(room, one, other);
                }
                // An armchair with light to read by
                void Corner(int count)
                {
                    foreach (var (at, outwards, _) in corners)
                        if (count == 0)
                            return;
                        else if (AtWall("armchair", at, outwards) is { } chair && new[] { -1, 1 }.Select(s => Beside(chair, "candelabrum", s, 0.05)).FirstOrDefault(b => b != null) is { } light && Fit(room, chair, light))
                            count--;
                }
                // To both sides of where one comes in
                void Entrances(Func<string> kinds)
                {
                    foreach (var arch in Arches.Where(a => places.Any() && room.Distance(a.At) < 1.4)) // a room may have no free wall at all
                    {
                        string kind = kinds();
                        Spot into = arch.Way * (arch.Way.Dot(room.Middle - arch.At) > 0 ? 1 : -1), aside = new(-into.Z, into.X);
                        var pair = new[] { -1, 1 }.Select(s => arch.At + into * 0.75 + aside * (s * (arch.Wide + 0.6))).Select(p => places.MinBy(w => (w.At - p).Length) is var near && (near.At - p).Length < 0.6 ? AtWall(kind, near.At, near.Out) : null).ToList();
                        if (pair.All(p => p != null))
                            Fit(room, pair.Select(p => p!).ToArray());
                    }
                }
                // At most so large that no corner of it lies in a wall
                void Carpet(Spot at, double turn, double size)
                {
                    for (; size > 1.1; size -= 0.2)
                        if (Enumerable.Range(0, 8).All(i => at + new Spot(Math.Cos(turn + i * Math.PI / 4), Math.Sin(turn + i * Math.PI / 4)) * (size * (i % 2 == 0 ? 0.5 : 0.707)) is var p && Bare(p.X, p.Z) < -0.02))
                        {
                            Put(new("carpet", at, turn, null, size));
                            return;
                        }
                }

                if (room.Tall && small > 2.4 && room.Shape is RoomShape.Round or RoomShape.Oval or RoomShape.Cut)
                {
                    int count = small > 3.4 ? 8 : 6;
                    for (int i = 0; i < count; i++)
                        if (room.Turn + Math.PI * (2 * i + 1) / count is var a && new Spot(Math.Cos(a) * (room.Wide - 0.85), Math.Sin(a) * (room.Deep - 0.85)) is var off
                            && (room.Shape == RoomShape.Round ? off : new Spot(off.X * Math.Cos(room.Turn) - off.Z * Math.Sin(room.Turn), off.X * Math.Sin(room.Turn) + off.Z * Math.Cos(room.Turn))) is var place)
                            Fit(room, Piece("column", room.Middle + place, room.Turn));
                }
                if (room.Tall || small > 1.9)
                    Put(new("ring", room.Middle, room.Turn, null, room.Tall && small > 2.2 ? 0.8 : 0.35));

                switch (theme)
                {
                    case RoomTheme.Reading:
                        Carpet(room.Middle, room.Turn, 3.6);
                        var tables = small > 2.6 ? Enumerable.Range(0, 3).Select(i => room.Turn + i * 2.094).Select(a => room.Middle + new Spot(Math.Cos(a), Math.Sin(a)) * (small * 0.42)) : free ? new[] { room.Middle } : Array.Empty<Spot>();
                        foreach (var table in tables)
                        {
                            double turn = Any(0, 6);
                            // Two of the four gaps between its legs stay open: one hides under it
                            var stand = new[] { 0, random.Next(1, 3) }.Select(i => turn + i * Math.PI / 2).Select(a => Piece("chair", table + new Spot(Math.Cos(a), Math.Sin(a)) * Any(0.68, 0.74), a + Math.PI + Any(-0.2, 0.2)))
                                .Prepend(Piece("roundtable", table, turn)).ToArray();
                            if (!Fit(room, stand))
                                Fit(room, stand[0]);
                        }
                        Along(far, () => "ladder", small > 2 ? 2 : 1, 2);
                        Corner(small > 2 ? 2 : 1);
                        Along(far, () => "globe", 1, 2);
                        Entrances(Plant);
                        break;

                    case RoomTheme.Fireside:
                        foreach (var (at, outwards, _) in far)
                            if (AtWall("fireplace", at, outwards) is { } fire && Fit(room, fire))
                            {
                                double turn = Angle(outwards);
                                Spot aside = new(-outwards.Z, outwards.X), seat = fire.At + outwards * 1.6;
                                Carpet(fire.At + outwards * 1.15, turn, 1.9);
                                Flank(fire, random.Next(2) == 0 ? "candelabrum" : "bust", 0.12);
                                if (!Fit(room, Piece(small > 1.9 ? "sofa" : "armchair", seat, turn + Math.PI)))
                                    Fit(room, Piece("armchair", fire.At + outwards * 1.25, turn + Math.PI));
                                foreach (int side in new[] { -1, 1 })
                                    Fit(room, Piece("armchair", fire.At + outwards * 1 + aside * (0.88 * side), Angle(aside * -side) - side * 0.35));
                                Along(places.OrderBy(p => (p.At - fire.At).Length), () => "chest", 1, 1); // for the wood
                                Along(places.OrderBy(p => p.Out.Dot(outwards)), () => "clock", 1, 2); // across from it
                                break;
                            }
                        Along(corners, Plant, 2, 1.5);
                        break;

                    case RoomTheme.Archive:
                        Along(round, () => "cabinet", 3 + (int)(room.Reach * 1.5), 0.66);
                        Along(round, () => "ladder", 2, 1.5);
                        Along(corners, () => "chest", 2, 1.2);
                        if (free)
                            Fit(room, Piece("desk", room.Middle, room.Turn), Piece("chair", room.Middle + new Spot(Math.Cos(room.Turn), Math.Sin(room.Turn)) * 0.39, room.Turn + Math.PI + Any(-0.4, 0.4)));
                        break;

                    case RoomTheme.Garden:
                        var beds = Plants.Concat(new[] { "ficus", "shrub", "bigleaf", "dragontree", "withered" }.OrderBy(_ => random.Next()).Take(4)).OrderBy(_ => random.Next()).ToList(); // few come twice
                        int next = 0;
                        string Bed() => beds[next++ % beds.Count];
                        if (free && small > 1.8)
                            Fit(room, new[] { "palm", "lily", "snakeplant", "fern" }.Select((kind, i) => Piece(kind, room.Middle + (i == 0 ? default : new Spot(Math.Cos(i * 2.094), Math.Sin(i * 2.094)) * 0.46), Any(0, 6))).ToArray());
                        foreach (var (at, outwards, _) in far) // the one statue of the garden, between two of a kind
                            if (AtWall("bust", at, outwards) is { } statue && Fit(room, statue))
                            {
                                Flank(statue, "ivystand", 0.2);
                                break;
                            }
                        Corner(1);
                        Along(places, Bed, 4 + (int)(room.Reach * 2.2), 0.8);
                        break;

                    case RoomTheme.Study:
                        foreach (var (at, outwards, _) in far) // whoever sits there sees who comes in
                        {
                            double turn = Angle(outwards);
                            if (!Fit(room, Piece("desk", at + outwards * 1.06, turn + Math.PI), Piece("chair", at + outwards * 0.67, turn + Any(-0.3, 0.3))))
                                continue;
                            Carpet(at + outwards * 1.2, turn, 1.9);
                            Spot aside = new(-outwards.Z, outwards.X);
                            foreach (int side in new[] { -1, 1 })
                                Along(places.OrderBy(p => (p.At - at - aside * (0.75 * side)).Length).Take(3), () => side < 0 ? "cabinet" : "globe", 1, 1);
                            break;
                        }
                        Along(far.AsEnumerable().Reverse(), () => "clock", 1, 2);
                        Corner(1);
                        Along(places, () => "lectern", 1, 2);
                        Along(corners, Plant, 1, 2);
                        break;

                    case RoomTheme.Statues: // a gallery: all the same way apart, all look to the middle
                        if (free)
                            Fit(room, Piece("lectern", room.Middle, room.Turn));
                        Carpet(room.Middle, room.Turn, 2.4);
                        Along(round, () => "bust", Math.Min(6, 2 + (int)room.Reach), 1.25);
                        Entrances(() => "candelabrum");
                        break;
                }
            }

            // Along the corridors: a statue where one looks at it from afar, else something somebody could have put there
            var still = Enumerable.Range(0, Corridors.Count).Select(Across).Where(a => a is { Wide: < 0.85 }).Select(a => a!.At).ToList(); // bookcases move there
            double Sight(Spot at, Spot outwards)
            {
                double seen = 0.3;
                while (seen < 6 && at + outwards * seen is var p && Bare(p.X, p.Z) < -0.15)
                    seen += 0.2;
                return seen;
            }
            int left = Corridors.Count / 3, statues = Math.Min(4, Corridors.Count / 14 + 1);
            var last = new List<Spot>();
            var halls = walls.Where(w => w.Room == null && Bare(w.At.X + w.Out.X * 0.8, w.At.Z + w.Out.Z * 0.8) < -0.42 && still.All(s => (s - w.At).Length > 1.5)).Select(w => (w.At, w.Out, Seen: Sight(w.At, w.Out), Order: random.Next())).ToList();
            foreach (var (at, outwards, seen, _) in halls.OrderByDescending(w => w.Seen))
                if (statues > 0 && seen > 3 && last.All(l => (l - at).Length > 7) && AtWall("bust", at, outwards) is { } statue && Fit(null, statue))
                {
                    last.Add(at);
                    statues--;
                }
            var kinds = new Queue<string>();
            foreach (var (at, outwards, _, _) in halls.OrderBy(w => w.Order))
            {
                if (left == 0)
                    break;
                if (last.Any(l => (l - at).Length < 3))
                    continue;
                if (kinds.Count == 0)
                    foreach (var one in new[] { "clock", "armchair", "chest", "plant", "plant", "candelabrum" }.OrderBy(_ => random.Next()))
                        kinds.Enqueue(one);
                string kind = kinds.Peek() == "plant" ? Plant() : kinds.Peek();
                if (AtWall(kind, at, outwards) is not { } thing || !Fit(null, thing))
                    continue;
                kinds.Dequeue();
                last.Add(at);
                left--;
            }
            ClearWays();
        }

        /// <summary>
        /// Every corridor can be walked from end to end; furniture that is in the way after all is taken out again. So it does not matter
        /// which of them a bookcase closes later.
        /// </summary>
        private void ClearWays()
        {
            var furniture = Things.Where(t => t.Block != null).Select(t => t.Block!).ToHashSet();
            foreach (var corridor in Corridors)
            {
                Spot from = Place(corridor.From), to = Place(corridor.To);
                double most = corridor.Line.Zip(corridor.Line.Skip(1), (a, b) => (b - a).Length).Sum() * 1.6 + 2;
                if (!furniture.Any(f => corridor.Line.Any(l => (l - f.At).Length < 1.6)) || Way(from, to, b => !furniture.Contains(b) && !Wardrobes.Contains(b), most).Count > 0)
                    continue;
                var way = Way(from, to, b => !Wardrobes.Contains(b), most);
                var gone = furniture.Where(f => way.Any(w => f.Distance(w) < 0.36)).ToHashSet();
                furniture.ExceptWith(gone);
                var left = Things.Where(t => t.Block == null || !gone.Contains(t.Block)).ToList();
                Things.Clear();
                tiles.Clear();
                left.ForEach(Put);
            }
        }

        /// <summary>
        /// Stands a piece with its back to the wall, as close as the wall lets it.
        /// </summary>
        private Thing? AtWall(string kind, Spot wall, Spot outwards)
        {
            double leaves = Leaves.GetValueOrDefault(kind);
            for (double gap = Math.Max(0.04, leaves - Sizes[kind].Deep); gap < 0.36; gap += 0.05)
                if (Piece(kind, wall + outwards * (Sizes[kind].Deep + gap), Math.Atan2(outwards.Z, outwards.X)) is var thing && Rim(thing.Block!).All(p => Bare(p.X, p.Z) < -0.02) && Bare(thing.At.X, thing.At.Z) < -0.9 * leaves)
                    return thing;
            return null;
        }

        private static IEnumerable<Spot> Rim(Block block)
        {
            Spot way = block.Way, aside = new(-way.Z, way.X);
            return from a in new[] { -1, -0.5, 0, 0.5, 1 } from b in new[] { -1, 0, 1 } select block.At + aside * (a * block.Wide) + way * (b * block.Deep);
        }

        // What one wants to look at from the front
        private static readonly HashSet<string> Shown = new() { "clock", "cabinet", "bust", "lectern", "fireplace", "globe" };

        /// <summary>
        /// Whether the leaves of a plant grow into another piece or stand before it.
        /// </summary>
        public static bool Hides(Thing plant, Thing other)
        {
            if (!Leaves.TryGetValue(plant.Kind, out double leaves) || other.Block is not { } block || Leaves.ContainsKey(other.Kind))
                return false;
            if (block.Distance(plant.At) < leaves * 0.9)
                return true;
            Spot off = plant.At - block.At;
            double before = off.Dot(block.Way), aside = Math.Abs(off.Dot(new Spot(-block.Way.Z, block.Way.X)));
            return Shown.Contains(other.Kind) && before > 0 && before < block.Deep + 1.1 && aside < block.Wide + leaves * 0.8;
        }

        /// <summary>
        /// Puts pieces that belong together, if there is space for all of them and everybody still gets past.
        /// </summary>
        private bool Fit(Room? room, params Thing[] things)
        {
            for (int i = 0; i < things.Length; i++)
                for (int j = 0; j < i; j++)
                    if (Rim(things[i].Block!).Any(p => things[j].Block!.Distance(p) < -0.01) || Rim(things[j].Block!).Any(p => things[i].Block!.Distance(p) < -0.01))
                        return false;
            foreach (var block in things.Select(t => t.Block!))
            {
                double size = Math.Max(block.Wide, block.Deep);
                if (OnStairs(block.At, 0.7 + size) || (block.At - Start).Length < 1.1 + size || (block.At - Goal).Length < 0.9 + size || Keys.Any(k => (k.At - block.At).Length < 0.75 + size) || Nooks.Any(n => (n.Front - block.At).Length < 0.4 + size)
                    || Doors.Concat(Shelves.Values).Any(d => (d.At - block.At).Length < 1.3) || Pillars.Any(p => p.Distance(block.At) < size + 0.05)
                    || things.Any(t => t.Block == block && Things.Concat(things).Any(o => Hides(t, o) || Hides(o, t)))
                    || Wardrobes.Any(w => (w.At + w.Way * 0.55 - block.At).Length < 0.55 + size) || !Rim(block).All(p => Distance(p.X, p.Z) < -0.02) || ThingsNear(block.At.X, block.At.Z)?.Any(t => Rim(t).Any(p => block.Distance(p) < 0.02)) == true)
                    return false;
            }
            var (around, reach) = room != null ? (room.Middle, room.Reach + 1) : (things[0].At, 2.4);
            var blocks = things.Select(t => t.Block!).ToArray();
            if (Parts(around, reach, blocks) > Parts(around, reach))
                return false;
            // One hides under a table: at least two of the four gaps between its legs stay open
            bool Open(Spot at) => Distance(at.X, at.Z) < -0.31 && blocks.All(b => b.Distance(at) > 0.31);
            if (Things.Concat(things).Where(t => t.Kind == "roundtable" && blocks.Any(b => (b.At - t.At).Length < 2))
                .Any(t => Enumerable.Range(0, 4).Select(i => t.Turn + i * Math.PI / 2).Count(a => new[] { 0.74, 0.82, 0.9, 1 }.Any(far => Open(t.At + new Spot(Math.Cos(a), Math.Sin(a)) * far))) < 2))
                return false;
            foreach (var thing in things)
                Put(thing);
            return true;
        }
    }
}
