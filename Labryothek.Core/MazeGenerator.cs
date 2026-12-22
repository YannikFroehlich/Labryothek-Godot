namespace Labryothek.Core
{
    /// <summary>
    /// Creates new random mazes in the same format as the map files.
    /// </summary>
    public static class MazeGenerator
    {
        private static readonly (int dx, int dy)[] Steps = { (0, -2), (2, 0), (0, 2), (-2, 0) };

        /// <summary>
        /// Carves a maze with a randomized depth-first search, so every cell can be reached, then opens a few extra
        /// walls so there are loops and more than one way to the goal. The start is where carving began, the goal is
        /// the cell farthest away from it.
        /// </summary>
        /// <param name="size">Width and height in cells, outer wall included. Even sizes are made one smaller,
        /// because the corridors lie on odd coordinates (the shipped maps are 11, 21 and 31).</param>
        /// <param name="random">Random source, e.g. with a seed for a reproducible maze. Default: <see cref="Random.Shared"/>.</param>
        /// <param name="loops">Share (0..1) of the remaining inner walls between two corridors that get opened.
        /// 0 gives a "perfect" maze with exactly one way between any two cells.</param>
        /// <param name="locks">How many key colours (0-3). The first locks the goal: doors on every way into it,
        /// and its key somewhere off the way, so the player has to make a detour to fetch it. Each further colour
        /// locks the previous key the same way, so the keys have to be found in turn.</param>
        /// <param name="halls">How many larger rooms of 3 x 3 to 5 x 3 cells (fewer if there is no room for them). Goal, keys and doors
        /// stay out of them. The middle is furnished by a game that wants it, see <see cref="Halls"/>.</param>
        /// <exception cref="ArgumentOutOfRangeException">Thrown if <paramref name="size"/> is smaller than 5 or larger than 63.</exception>
        public static List<Cell> Generate(int size, Random? random = null, double loops = 0.1, int locks = 0, int halls = 0)
        {
            if (size < 5 || size > 63)
                throw new ArgumentOutOfRangeException(nameof(size), size, "Maze size must be between 5 and 63.");
            if (size % 2 == 0)
                size--;
            random ??= Random.Shared;

            var open = new bool[size, size];
            var start = (x: 1 + 2 * random.Next(size / 2), y: 1 + 2 * random.Next(size / 2));
            open[start.x, start.y] = true;

            // Walk to a random unvisited neighbour two cells away and open the wall in between; back up at dead ends
            var path = new Stack<(int x, int y)>();
            path.Push(start);
            while (path.Count > 0)
            {
                var (x, y) = path.Peek();
                var next = Steps
                    .Select(s => (x: x + s.dx, y: y + s.dy))
                    .Where(n => n.x > 0 && n.y > 0 && n.x < size - 1 && n.y < size - 1 && !open[n.x, n.y])
                    .ToList();

                if (next.Count == 0)
                {
                    path.Pop();
                    continue;
                }

                var (nx, ny) = next[random.Next(next.Count)];
                open[(x + nx) / 2, (y + ny) / 2] = true;
                open[nx, ny] = true;
                path.Push((nx, ny));
            }

            var (furniture, inHall) = Carve(open, start, halls, random);

            // Loops: a wall between two corridor cells (one coordinate odd, the other even) may be knocked through
            for (int y = 1; y < size - 1; y++)
                for (int x = 1; x < size - 1; x++)
                {
                    bool between = x % 2 == 0 && y % 2 == 1 || x % 2 == 1 && y % 2 == 0;
                    if (between && !open[x, y] && random.NextDouble() < loops)
                        open[x, y] = true;
                }

            var goal = Distances(open, start, furniture).Keys.Last(c => !inHall.Contains(c)); // after the loops: the farthest by the shortest way
            var (doors, keys) = Lock(open, start, goal, Math.Clamp(locks, 0, Enum.GetValues<KeyColor>().Length), furniture, inHall);

            var map = new List<Cell>(size * size);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    map.Add(new Cell
                    {
                        X = x,
                        Y = y,
                        Type = (x, y) == start ? CellType.Start
                             : (x, y) == goal ? CellType.End
                             : keys.ContainsKey((x, y)) ? CellType.Key
                             : doors.ContainsKey((x, y)) ? CellType.Door
                             : open[x, y] ? CellType.Path
                             : CellType.Wall,
                        KeyColor = keys.TryGetValue((x, y), out var keyColor) ? keyColor
                                 : doors.TryGetValue((x, y), out var doorColor) ? doorColor
                                 : KeyColor.Gold
                    });
            return map;
        }

        /// <summary>
        /// A fitting number of halls for a maze of this size: 1, 3 and 6 for 11, 21 and 31 cells.
        /// </summary>
        public static int HallsFor(int size) => Math.Max(1, size * size / 145);

        /// <summary>
        /// Clears halls whose corners lie on corridors, so every way that led there still does. They keep apart from each other
        /// and from the start.
        /// </summary>
        /// <returns>The cells the furniture will stand on, and all cells in or right beside a hall.</returns>
        private static (HashSet<(int x, int y)> furniture, HashSet<(int x, int y)> inHall) Carve(bool[,] open, (int x, int y) start, int halls, Random random)
        {
            var furniture = new HashSet<(int x, int y)>();
            var inHall = new HashSet<(int x, int y)>();
            int size = open.GetLength(0);
            for (int tries = 0; halls > 0 && tries < 300; tries++)
            {
                var (wide, high) = random.Next(6) switch { 0 => (5, 3), 1 => (3, 5), _ => (3, 3) };
                if (size < 15)
                    (wide, high) = (3, 3);
                int left = 1 + 2 * random.Next(size / 2), top = 1 + 2 * random.Next(size / 2);
                if (left + wide >= size || top + high >= size)
                    continue;
                var area = (from y in Enumerable.Range(top - 1, high + 2) from x in Enumerable.Range(left - 1, wide + 2) select (x, y)).ToList();
                if (area.Contains(start) || area.Any(inHall.Contains))
                    continue;

                inHall.UnionWith(area);
                for (int y = top; y < top + high; y++)
                    for (int x = left; x < left + wide; x++)
                    {
                        open[x, y] = true;
                        if (x % 2 == 0 && y % 2 == 0)
                            furniture.Add((x, y));
                    }
                halls--;
            }
            return (furniture, inHall);
        }

        /// <summary>
        /// Locks the goal behind doors of the first colour, that colour's key behind doors of the next one, and so on.
        /// Each key goes where the way start -> key -> what it unlocks is longest, among the cells reachable from the
        /// start without passing a door. Stops early if there is no room (tiny mazes) or a key lies next to the start.
        /// </summary>
        private static (Dictionary<(int x, int y), KeyColor> doors, Dictionary<(int x, int y), KeyColor> keys) Lock(
            bool[,] open, (int x, int y) start, (int x, int y) goal, int locks, HashSet<(int x, int y)> furniture, HashSet<(int x, int y)> inHall)
        {
            var doors = new Dictionary<(int x, int y), KeyColor>();
            var keys = new Dictionary<(int x, int y), KeyColor>();
            var target = goal;

            for (int i = 0; i < locks; i++)
            {
                var color = (KeyColor)i;
                var around = Steps.Select(s => (x: target.x + s.dx / 2, y: target.y + s.dy / 2))
                                  .Where(n => open[n.x, n.y] && !doors.ContainsKey(n))
                                  .ToList();
                if (around.Count == 0 || around.Contains(start))
                    break; // nothing to close, or the start itself would be locked in

                foreach (var cell in around)
                    doors[cell] = color;

                var fromStart = Distances(open, start, doors.Keys.Concat(furniture).ToHashSet());
                var fromTarget = Distances(open, target, furniture);
                var spots = fromStart.Keys.Where(c => c != start && !inHall.Contains(c)).ToList();
                if (spots.Count == 0)
                {
                    foreach (var cell in around)
                        doors.Remove(cell); // no room left for this key
                    break;
                }

                target = spots.MaxBy(c => fromStart[c] + fromTarget[c]);
                keys[target] = color;
            }
            return (doors, keys);
        }

        /// <summary>
        /// Breadth-first search over the open cells except <paramref name="closed"/>: the number of steps to each
        /// cell reached, in the order reached (the last one is one of the farthest).
        /// </summary>
        private static Dictionary<(int x, int y), int> Distances(bool[,] open, (int x, int y) from, HashSet<(int x, int y)> closed)
        {
            var steps = new Dictionary<(int x, int y), int> { [from] = 0 };
            var queue = new Queue<(int x, int y)>();
            queue.Enqueue(from);

            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                foreach (var (dx, dy) in Steps)
                {
                    var n = (x: cell.x + dx / 2, y: cell.y + dy / 2); // single steps
                    if (open[n.x, n.y] && !closed.Contains(n) && steps.TryAdd(n, steps[cell] + 1))
                        queue.Enqueue(n);
                }
            }
            return steps;
        }
    }
}
