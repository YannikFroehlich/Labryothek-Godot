namespace Labryothek.Core
{
    /// <summary>
    /// Creates mazes that go up several floors. The floors wind around an open reading hall like a spiral staircase: each lies one level
    /// higher than the one before and beside it, never above it, so a tower is still a flat map in which every cell has a height.
    /// From every floor a gallery with a railing looks down into the hall.
    /// </summary>
    /// <remarks>A floor is drawn as if it lay at the top left and then turned by a quarter for each level. It is <c>deep</c> corridors deep and
    /// <c>deep + 3</c> long; the last three run along the hall:
    /// <code>
    /// H H L s . .|D F s s s U     H = its own room, L = the loft above it (one level higher), s = stairs
    /// H H L s . . .               D = door, F = foot of the stairs to the next floor, U = where they arrive
    /// . . . g g g                 g = gallery; below it the reading hall
    /// </code></remarks>
    public static class Tower
    {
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

                bool last = floor == floors - 1;
                int room = random.Next(deep - 2);
                var corridors = (from j in Enumerable.Range(0, deep) from i in Enumerable.Range(0, long_)
                                 where !(floor > 0 && (i, j) == (0, deep - 1)) // the stairs from below end here
                                    && !(!last && (i, j) == (long_ - 1, 0))    // and here begin those to the next floor
                                    && !(j < 2 && i == room + 2) && (i, j) != (room + 3, 1) // the loft and its stairs
                                 select (x: i, y: j)).ToHashSet();
                foreach (var (x, y) in Carve(corridors, loops, random))
                    Open(x, y, floor);
                for (int y = 1; y <= 3; y++)
                {
                    for (int x = 2 * room + 1; x <= 2 * room + 3; x++)
                        Open(x, y, floor);
                    Open(2 * room + 4, y, floor + 1);
                    Open(2 * room + 5, y, floor + 1);
                }
                Stairs(2 * room + 8, 3, 3, floor);

                if (floor == 0) // two ways into the reading hall
                    foreach (int x in new[] { hall, hall + 4 })
                        Open(x, hall - 1, 0);
                else
                    for (int x = hall; x < hall + 5; x++)
                    {
                        Open(x, hall - 1, floor);
                        Open(x, hall - 2, floor);
                    }

                if (floor > 0)
                    entry[floor] = At(1, 2 * deep - 3);
                var end = last ? At(2 * room + 5, 1) : At(2 * long_ - 2, 1); // the goal up in the last loft, or the door
                if (!last)
                {
                    Open(2 * long_ - 2, 1, floor);
                    Open(2 * long_ - 1, 1, floor);
                    Stairs(2 * long_, 1, 1, floor);
                }

                // The start and the keys lie off the way, on the crossings and in dead ends of this floor
                var cells = map.Cast<Cell>().Where(c => c.Floor == floor && c.Type == CellType.Path && c.Top == 0).ToList();
                var quiet = cells.Where(c => c.X % 2 == 1 && c.Y % 2 == 1 && c.Stairs == null && c != end && c != entry[floor] && !InRoom(cells, c)).ToList();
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
            return (from y in Enumerable.Range(0, size) from x in Enumerable.Range(0, size) select map[x, y]).ToList();
        }

        /// <summary>
        /// Width and height of the map, in cells.
        /// </summary>
        public static int SizeOf(int deep) => 2 * (2 * deep + 3) + 1;

        private static bool InRoom(List<Cell> cells, Cell cell) =>
            cells.Count(c => c.Level == cell.Level && c.Stairs == null && Math.Abs(c.X - cell.X) <= 1 && Math.Abs(c.Y - cell.Y) <= 1) >= 4; // a room or a gallery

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
