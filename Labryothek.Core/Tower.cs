namespace Labryothek.Core
{
    /// <summary>
    /// Creates mazes that go up several floors. The floors wind around an open reading hall like a spiral staircase: each lies one level
    /// higher than the one before and beside it, never above it, so a tower is still a flat map in which every cell has a height.
    /// From every floor a gallery with a railing looks down into the hall.
    /// </summary>
    /// <remarks>A floor is drawn as if it lay at the top left and then turned by a quarter for each level. It is <c>deep</c> corridors deep and
    /// <c>deep + 3</c> long; the last three run along the hall. No two floors of a tower are of the same <see cref="Kind"/>. One with a loft:
    /// <code>
    /// H H L s . .|. . .           H = its own room, L = the loft above it (one level higher), s = stairs
    /// H H L . . .|D F s s s U     D = door, F = foot of the stairs to the next floor, U = where they arrive
    /// . . . g g g                 g = gallery; below it the reading hall
    /// </code></remarks>
    public static class Tower
    {
        private enum Kind
        {
            Loft,   // a room with a loft above it
            Raised, // a room one level higher, with stairs on both sides
            Hall,   // a large room
            Winding // only corridors, with more loops: without a room there is no other way around the ghost
        }

        private enum Gallery
        {
            Wide,   // two cells deep, open
            Arcade, // a narrow one behind pillars
            Loggia  // a short one
        }

        /// <param name="floors">2 to 4.</param>
        /// <param name="deep">3 to 8, see the remarks of the class.</param>
        /// <param name="locks">How many of the stairs are behind a locked door, from the top down. The key lies on the floor below it.</param>
        public static List<Cell> Generate(int floors, int deep, int locks, Random? random = null, double loops = 0.12)
        {
            if (floors < 2 || floors > 4)
                throw new ArgumentOutOfRangeException(nameof(floors), floors, "A tower has 2 to 4 floors.");
            if (deep < 3 || deep > 8)
                throw new ArgumentOutOfRangeException(nameof(deep), deep, "A floor is 3 to 8 corridors deep.");
            random ??= Random.Shared;
            int size = SizeOf(deep), long_ = deep + 3, hall = 2 * deep + 1; // the hall begins there and is 5 cells wide
            var map = new Cell[size, size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    map[x, y] = new Cell { X = x, Y = y, Type = CellType.Wall };

            for (int y = hall; y < hall + 5; y++)
                for (int x = hall; x < hall + 5; x++)
                    (map[x, y].Type, map[x, y].Top) = (CellType.Path, floors);

            var entry = new Cell[floors]; // where the stairs arrive
            int arrival = 0; // the column of corridors they arrive in

            // The goal lies one level above the highest floor, so that one has a raised place
            bool narrow = deep == 3; // no way around a raised room and to the next stairs
            var top = random.Next(2) == 0 && !(narrow && floors == 4) ? Kind.Loft : Kind.Raised;
            var kinds = Enum.GetValues<Kind>().Where(k => k != top && !(narrow && k == Kind.Raised)).OrderBy(_ => random.Next()).Take(floors - 1).Append(top).ToArray();
            var galleries = Enum.GetValues<Gallery>().OrderBy(_ => random.Next()).ToArray();
            for (int floor = 0; floor < floors; floor++)
            {
                Cell At(int x, int y)
                {
                    for (int turn = 0; turn < floor; turn++)
                        (x, y) = (size - 1 - y, x);
                    return map[x, y];
                }
                Cell Open(int x, int y, int level)
                {
                    var cell = At(x, y);
                    (cell.Type, cell.Level, cell.Floor) = (CellType.Path, level, floor);
                    return cell;
                }
                void Stairs(int x, int y, int way, int level) // from the cell before x
                {
                    for (int part = 0; part < Cell.StairCells; part++)
                        Open(x + (way == 1 ? part : -part), y, level).Stairs = ((way + floor) % 4, part);
                }

                // Draw places for the room and the stairs until every crossing can be reached
                bool last = floor == floors - 1;
                HashSet<(int x, int y)> corridors;
                Kind kind;
                int column, row, wide, high, exit;
                bool flip, turn1, turn2;
                for (int attempt = 0; ; attempt++)
                {
                    kind = attempt < 1000 ? kinds[floor] : last ? Kind.Loft : Kind.Winding; // never needed so far
                    (flip, turn1, turn2) = (random.Next(2) == 0, random.Next(2) == 0, random.Next(2) == 0);
                    exit = narrow ? 0 : random.Next(deep - 1); // further in, the stairs would cut a narrow floor in two
                    wide = kind == Kind.Hall ? random.Next(3, 5) : 4;
                    high = kind == Kind.Hall ? random.Next(2, Math.Min(deep, 4)) : 2;
                    column = random.Next(long_ - wide + 1);
                    row = random.Next(deep - high);
                    corridors = (from j in Enumerable.Range(0, deep) from i in Enumerable.Range(0, long_)
                                 where !(floor > 0 && (i, j) == (arrival, deep - 1)) // the stairs from below end here
                                    && !(!last && (i, j) == (long_ - 1, exit))       // and here begin those to the next floor
                                 select (x: i, y: j)).ToHashSet();
                    (int x, int y) In(int i, int j) => (flip ? column + wide - 1 - i : column + i, row + j);
                    var needed = new List<(int x, int y)>(); // must stay a part of the maze
                    if (floor > 0)
                        needed.Add((arrival, deep - 2));
                    if (!last)
                        needed.Add((long_ - 2, exit));
                    var taken = new List<(int x, int y)>();
                    if (kind == Kind.Hall)
                        needed.AddRange(from i in Enumerable.Range(0, wide) from j in Enumerable.Range(0, high) select In(i, j));
                    if (kind == Kind.Loft)
                    {
                        needed.AddRange(new[] { In(0, 0), In(0, 1), In(1, 0), In(1, 1), In(4, turn1 ? 0 : 1) });
                        taken.AddRange(new[] { In(2, 0), In(2, 1), In(3, turn1 ? 0 : 1) });
                    }
                    if (kind == Kind.Raised)
                    {
                        needed.AddRange(new[] { In(-1, turn1 ? 0 : 1), In(4, turn2 ? 0 : 1) });
                        taken.AddRange(new[] { In(0, turn1 ? 0 : 1), In(1, 0), In(1, 1), In(2, 0), In(2, 1), In(3, turn2 ? 0 : 1) });
                    }
                    if (taken.All(corridors.Remove) && needed.All(corridors.Contains) && Connected(corridors))
                        break;
                }

                foreach (var (x, y) in Carve(corridors, kind == Kind.Winding ? 2 * loops : loops, random))
                    Open(x, y, floor);
                int Across(int k) => flip ? 2 * (column + wide) - 1 - k : 2 * column + 1 + k; // the cells of the room, from its own left side
                void Room(int from, int to, int level)
                {
                    for (int k = from; k <= to; k++)
                        for (int y = 2 * row + 1; y < 2 * (row + high); y++)
                            Open(Across(k), y, level);
                }
                Cell? goal = null;
                if (kind == Kind.Hall)
                    Room(0, 2 * wide - 2, floor);
                if (kind == Kind.Loft)
                {
                    Room(0, 2, floor);
                    Room(3, 4, floor + 1);
                    Stairs(Across(7), 2 * row + (turn1 ? 1 : 3), flip ? 1 : 3, floor);
                    goal = At(Across(4), 2 * row + (turn1 ? 3 : 1));
                }
                if (kind == Kind.Raised)
                {
                    Room(2, 4, floor + 1);
                    Stairs(Across(-1), 2 * row + (turn1 ? 1 : 3), flip ? 3 : 1, floor);
                    Stairs(Across(7), 2 * row + (turn2 ? 1 : 3), flip ? 1 : 3, floor);
                    goal = At(Across(3), 2 * row + 2);
                }

                if (floor == 0) // two ways into the reading hall
                    foreach (int i in Enumerable.Range(0, 3).OrderBy(_ => random.Next()).Take(2))
                        Open(hall + 2 * i, hall - 1, 0);
                else
                {
                    var gallery = galleries[floor - 1];
                    int aside = gallery == Gallery.Loggia ? 1 : 0;
                    for (int x = hall + aside; x < hall + 5 - aside; x++)
                    {
                        Open(x, hall - 1, floor);
                        Open(x, hall - 2, floor);
                    }
                    if (gallery == Gallery.Arcade)
                        foreach (int x in new[] { hall + 1, hall + 3 })
                            (At(x, hall - 2).Type, At(x, hall - 2).Level, At(x, hall - 2).Floor) = (CellType.Wall, 0, 0);
                }

                if (floor > 0)
                    entry[floor] = At(2 * arrival + 1, 2 * deep - 3);
                var end = last ? goal! : At(2 * long_ - 2, 2 * exit + 1); // the goal in the highest place, or the door
                if (!last)
                {
                    Open(2 * long_ - 2, 2 * exit + 1, floor);
                    Open(2 * long_ - 1, 2 * exit + 1, floor);
                    Stairs(2 * long_, 2 * exit + 1, 1, floor);
                    arrival = exit;
                }

                // The start and the keys lie off the way, on the crossings, in dead ends and on the raised places of this floor
                var cells = map.Cast<Cell>().Where(c => c.Floor == floor && c.Type == CellType.Path && c.Top == 0).ToList();
                var quiet = cells.Where(c => c.X % 2 == 1 && c.Y % 2 == 1 && c.Stairs == null && c != end && c != entry[floor] && (c.Level > floor || !InRoom(cells, c))).ToList();
                var toEnd = Distances(map, end);
                if (floor == 0)
                {
                    int far = quiet.Max(c => toEnd.GetValueOrDefault(c));
                    var starts = quiet.Where(c => toEnd.GetValueOrDefault(c) >= 0.6 * far && c.Level == 0).ToList();
                    entry[0] = starts[random.Next(starts.Count)];
                    entry[0].Type = CellType.Start;
                    quiet.Remove(entry[0]);
                }
                if (last)
                    end.Type = CellType.End;
                else if (floor >= floors - 1 - locks)
                {
                    var color = (KeyColor)(floor - Math.Max(0, floors - 1 - locks));
                    (end.Type, end.KeyColor) = (CellType.Door, color);
                    var fromEntry = Distances(map, entry[floor]);
                    // Not beyond the door: these stairs lead away from the floor
                    var spots = quiet.Where(c => Math.Abs(c.X - end.X) + Math.Abs(c.Y - end.Y) > 1).ToDictionary(c => c, c => fromEntry.GetValueOrDefault(c) + toEnd.GetValueOrDefault(c));
                    var good = spots.Where(s => s.Value >= 0.75 * spots.Values.Max()).Select(s => s.Key).ToList();
                    var key = good[random.Next(good.Count)];
                    (key.Type, key.KeyColor) = (CellType.Key, color);
                }
            }
            if (random.Next(2) == 0) // the other way round
                foreach (var cell in map)
                {
                    cell.X = size - 1 - cell.X;
                    if (cell.Stairs is { Way: 1 or 3 } stairs)
                        cell.Stairs = (4 - stairs.Way, stairs.Part);
                }
            return map.Cast<Cell>().OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
        }

        /// <summary>
        /// Width and height of the map, in cells.
        /// </summary>
        public static int SizeOf(int deep) => 2 * (2 * deep + 3) + 1;

        private static bool InRoom(List<Cell> cells, Cell cell) =>
            cells.Count(c => c.Level == cell.Level && c.Stairs == null && Math.Abs(c.X - cell.X) <= 1 && Math.Abs(c.Y - cell.Y) <= 1) >= 4; // a room or a gallery

        private static bool Connected(HashSet<(int x, int y)> crossings)
        {
            var reached = new List<(int x, int y)> { crossings.First() };
            var left = crossings.Skip(1).ToHashSet();
            for (int i = 0; i < reached.Count; i++)
                reached.AddRange(new[] { (reached[i].x, reached[i].y - 1), (reached[i].x + 1, reached[i].y), (reached[i].x, reached[i].y + 1), (reached[i].x - 1, reached[i].y) }.Where(left.Remove).ToList());
            return left.Count == 0;
        }

        /// <summary>
        /// A maze through these corridor crossings, with some loops, as the cells that are open.
        /// </summary>
        private static List<(int x, int y)> Carve(HashSet<(int x, int y)> crossings, double loops, Random random)
        {
            var steps = new[] { (x: 0, y: -1), (x: 1, y: 0), (x: 0, y: 1), (x: -1, y: 0) };
            var open = new HashSet<(int x, int y)>();
            void Join((int x, int y) a, (int x, int y) b) => open.Add((a.x + b.x + 1, a.y + b.y + 1));
            var first = crossings.First();
            var seen = new HashSet<(int x, int y)> { first };
            var path = new Stack<(int x, int y)>(seen);
            while (path.TryPeek(out var at))
            {
                var next = steps.Select(s => (x: at.x + s.x, y: at.y + s.y)).Where(n => crossings.Contains(n) && !seen.Contains(n)).ToList();
                if (next.Count == 0)
                {
                    path.Pop();
                    continue;
                }
                var to = next[random.Next(next.Count)];
                Join(at, to);
                seen.Add(to);
                path.Push(to);
            }
            foreach (var at in crossings)
            {
                open.Add((2 * at.x + 1, 2 * at.y + 1));
                foreach (var to in new[] { (at.x + 1, at.y), (at.x, at.y + 1) })
                    if (crossings.Contains(to) && random.NextDouble() < loops)
                        Join(at, to);
            }
            return open.ToList();
        }

        private static Dictionary<Cell, int> Distances(Cell[,] map, Cell from)
        {
            var steps = new Dictionary<Cell, int> { [from] = 0 };
            var queue = new Queue<Cell>(steps.Keys);
            while (queue.TryDequeue(out var cell))
                foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
                    if (map[cell.X + dx, cell.Y + dy] is { } next && cell.Joins(next) && steps.TryAdd(next, steps[cell] + 1))
                        queue.Enqueue(next);
            return steps;
        }
    }
}
