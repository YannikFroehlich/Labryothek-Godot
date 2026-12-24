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
            ["armchair"] = (0.23, 0.23, true), ["sofa"] = (0.44, 0.23, true), ["desk"] = (0.42, 0.21, true), ["chair"] = (0.13, 0.14, true), ["roundtable"] = (0.29, 0.29, true),
            ["globe"] = (0.22, 0.22, true), ["ladder"] = (0.16, 0.2, true), ["lectern"] = (0.17, 0.14, true), ["clock"] = (0.16, 0.1, false), ["cabinet"] = (0.29, 0.16, false),
            ["chest"] = (0.27, 0.16, true), ["fireplace"] = (0.57, 0.21, false), ["column"] = (0.22, 0.22, false), ["bust"] = (0.13, 0.13, true), ["candelabrum"] = (0.1, 0.1, true),
            ["palm"] = (0.16, 0.16, true), ["fern"] = (0.13, 0.13, true), ["bigleaf"] = (0.15, 0.15, true), ["shrub"] = (0.13, 0.13, true)
        };

        public List<Thing> Things { get; } = new();
        public Dictionary<Room, RoomTheme> Themes { get; } = new();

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

        private IReadOnlyList<Block> ThingsNear(double x, double z) => tiles.TryGetValue(((int)Math.Floor(x / Tile), (int)Math.Floor(z / Tile)), out var near) ? near : Array.Empty<Block>();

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
            string One(params string[] kinds) => kinds[random.Next(kinds.Length)];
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

                // Something along the walls: as many of them as find a place that far from the last one
                void Along(string[] kinds, int count, double apart)
                {
                    var stand = new List<Spot>();
                    foreach (var (at, outwards, _) in places)
                    {
                        if (count == 0)
                            return;
                        if (stand.All(s => (s - at).Length > apart) && AtWall(One(kinds), at, outwards) is { } thing && Fit(room, thing))
                        {
                            stand.Add(at);
                            count--;
                        }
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
                        var tables = small > 2.6 ? Enumerable.Range(0, 3).Select(i => room.Turn + i * 2.094).Select(a => room.Middle + new Spot(Math.Cos(a), Math.Sin(a)) * (small * 0.4)) : free ? new[] { room.Middle } : Array.Empty<Spot>();
                        foreach (var table in tables)
                        {
                            double first = Any(0, 6);
                            Fit(room, Enumerable.Range(0, 3).Select(i => first + i * Any(1.9, 2.2)).Select(a => Piece("chair", table + new Spot(Math.Cos(a), Math.Sin(a)) * Any(0.42, 0.5), a + Math.PI + Any(-0.25, 0.25)))
                                .Prepend(Piece("roundtable", table, Any(0, 6))).ToArray());
                        }
                        Along(new[] { "armchair" }, 2, 1.6);
                        Along(new[] { "ladder" }, 1, 2);
                        Along(new[] { "globe", "candelabrum", "fern" }, 3, 1.2);
                        break;

                    case RoomTheme.Fireside:
                        foreach (var (at, outwards, _) in places)
                            if (AtWall("fireplace", at, outwards) is { } fire && Fit(room, fire))
                            {
                                double turn = Angle(outwards);
                                Spot aside = new(-outwards.Z, outwards.X), seat = fire.At + outwards * 1.55;
                                Carpet(fire.At + outwards * 1.1, turn, 1.9);
                                if (!Fit(room, Piece(small > 1.9 ? "sofa" : "armchair", seat, turn + Math.PI)))
                                    Fit(room, Piece("armchair", fire.At + outwards * 1.2, turn + Math.PI));
                                foreach (int side in new[] { -1, 1 })
                                    Fit(room, Piece("armchair", fire.At + outwards * 0.95 + aside * (0.85 * side), Angle(aside * -side) - side * 0.35));
                                break;
                            }
                        Along(new[] { "clock" }, 1, 2);
                        Along(new[] { "bigleaf", "candelabrum", "chest", "globe" }, 3, 1.1);
                        break;

                    case RoomTheme.Archive:
                        Along(new[] { "cabinet" }, 3 + (int)(room.Reach * 1.5), 0.72);
                        Along(new[] { "ladder", "chest" }, 3, 1.2);
                        if (free)
                            Fit(room, Piece("desk", room.Middle, room.Turn), Piece("chair", room.Middle + new Spot(Math.Cos(room.Turn), Math.Sin(room.Turn)) * 0.36, room.Turn + Math.PI + Any(-0.4, 0.4)));
                        break;

                    case RoomTheme.Garden:
                        if (free && small > 1.8)
                            Fit(room, new[] { "palm", "fern", "fern", "bigleaf" }.Select((kind, i) => Piece(kind, room.Middle + (i == 0 ? default : new Spot(Math.Cos(i * 2.094), Math.Sin(i * 2.094)) * 0.4), Any(0, 6))).ToArray());
                        Along(new[] { "palm", "bigleaf", "fern", "fern", "shrub" }, 5 + (int)(room.Reach * 3), 0.62);
                        Along(new[] { "bust", "armchair" }, 2, 1.5);
                        break;

                    case RoomTheme.Study:
                        foreach (var (at, outwards, _) in places)
                        {
                            double turn = Angle(outwards);
                            if (!Fit(room, Piece("desk", at + outwards * 1, turn + Math.PI), Piece("chair", at + outwards * 0.62, turn + Any(-0.3, 0.3))))
                                continue;
                            Carpet(at + outwards * 1.2, turn, 1.9);
                            break;
                        }
                        Along(new[] { "globe" }, 1, 2);
                        Along(new[] { "clock" }, 1, 2);
                        Along(new[] { "armchair", "lectern", "fern", "cabinet", "bust" }, 4, 1.1);
                        break;

                    case RoomTheme.Statues:
                        if (free)
                            Fit(room, Piece("lectern", room.Middle, room.Turn));
                        Carpet(room.Middle, room.Turn, 2.4);
                        Along(new[] { "bust" }, 3 + (int)(room.Reach * 1.2), 1.1);
                        Along(new[] { "shrub", "candelabrum" }, 4, 0.9);
                        break;
                }
            }

            int left = Corridors.Count / 3;
            var last = new List<Spot>();
            foreach (var (at, outwards, room) in walls.OrderBy(_ => random.Next()))
            {
                if (left == 0)
                    break;
                if (room != null || Bare(at.X + outwards.X * 0.8, at.Z + outwards.Z * 0.8) > -0.42 || last.Any(l => (l - at).Length < 3))
                    continue;
                if (AtWall(One("fern", "bust", "chest", "clock", "candelabrum", "shrub", "bigleaf", "armchair", "ladder"), at, outwards) is not { } thing || !Fit(null, thing))
                    continue;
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
            for (double gap = 0.04; gap < 0.3; gap += 0.05)
                if (Piece(kind, wall + outwards * (Sizes[kind].Deep + gap), Math.Atan2(outwards.Z, outwards.X)) is var thing && Rim(thing.Block!).All(p => Bare(p.X, p.Z) < -0.02))
                    return thing;
            return null;
        }

        private static IEnumerable<Spot> Rim(Block block)
        {
            Spot way = block.Way, aside = new(-way.Z, way.X);
            return from a in new[] { -1, -0.5, 0, 0.5, 1 } from b in new[] { -1, 0, 1 } select block.At + aside * (a * block.Wide) + way * (b * block.Deep);
        }

        /// <summary>
        /// Puts pieces that belong together, if there is space for all of them and everybody still gets past.
        /// </summary>
        private bool Fit(Room? room, params Thing[] things)
        {
            foreach (var block in things.Select(t => t.Block!))
            {
                double size = Math.Max(block.Wide, block.Deep);
                if ((block.At - Start).Length < 1.1 + size || (block.At - Goal).Length < 0.9 + size || Keys.Any(k => (k.At - block.At).Length < 0.75 + size) || Nooks.Any(n => (n.Front - block.At).Length < 0.4 + size)
                    || Doors.Concat(Shelves.Values).Any(d => (d.At - block.At).Length < 1.3)
                    || Wardrobes.Any(w => (w.At + w.Way * 0.55 - block.At).Length < 0.55 + size) || !Rim(block).All(p => Distance(p.X, p.Z) < -0.02))
                    return false;
            }
            var (around, reach) = room != null ? (room.Middle, room.Reach + 1) : (things[0].At, 2.4);
            var blocks = things.Select(t => t.Block!).ToArray();
            if (Parts(around, reach, blocks) > Parts(around, reach))
                return false;
            foreach (var thing in things)
                Put(thing);
            return true;
        }
    }
}
