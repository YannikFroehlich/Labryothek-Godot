namespace Labryothek.Core
{
    /// <summary>
    /// Bookcases that fill a cell of a corridor and move while nobody looks: one way closes, another one opens. Some walls of a maze are
    /// such bookcases from the beginning. A move never cuts anything off: whatever could be reached without passing a door still can be, and
    /// no way leads round a door.
    /// </summary>
    public class ShiftingShelves
    {
        private static readonly (int dx, int dy)[] Ways = { (1, 0), (0, 1) };

        private readonly GameLogic game;
        private readonly Dictionary<(int x, int y), Cell> cells;
        private readonly List<Cell> standing = new();
        private readonly HashSet<Cell> hollow; // where they stood at first: a passage nobody knows of

        /// <summary>
        /// The cells they stand in now. For the rules these are walls.
        /// </summary>
        public IReadOnlyList<Cell> Standing => standing;

        /// <param name="count">How many, if there is room for them.</param>
        public ShiftingShelves(GameLogic game, int count, Random random)
        {
            this.game = game;
            cells = game.Map.ToDictionary(c => (c.X, c.Y));
            foreach (var wall in game.Map.Where(c => c.Type == CellType.Wall).OrderBy(_ => random.Next()).ToList())
            {
                if (standing.Count == count)
                    break;
                if (Passage(wall) is not { } way)
                    continue;
                var (one, other) = (cells[(wall.X - way.dx, wall.Y - way.dy)], cells[(wall.X + way.dx, wall.Y + way.dy)]);
                if (!Reached(one).Contains(other)) // it would lead round a door
                    continue;
                (wall.Level, wall.Floor) = (one.Level, one.Floor);
                standing.Add(wall);
            }
            hollow = standing.ToHashSet();
        }

        /// <summary>
        /// Which way a corridor leads through this cell, or would if it were open: (1, 0) or (0, 1). Null = no plain straight corridor.
        /// </summary>
        public (int dx, int dy)? Passage(Cell cell)
        {
            foreach (var (dx, dy) in Ways)
                if (Beside(cell, dx, dy) is { } one && Beside(cell, -dx, -dy) is { } other && one.Level == other.Level && one.Floor == other.Floor
                    && Solid(cell.X + dy, cell.Y + dx) && Solid(cell.X - dy, cell.Y - dx))
                    return (dx, dy);
            return null;

            Cell? Beside(Cell from, int dx, int dy) => cells.TryGetValue((from.X + dx, from.Y + dy), out var next) && game.IsFloor(next)
                && next.Type != CellType.Door && next.Stairs == null && !game.HallCells.ContainsKey((next.X, next.Y))
                && !(game.HidingSpots.TryGetValue((next.X, next.Y), out var side) && side == (-dx, -dy)) ? next : null; // a wardrobe in the way
            bool Solid(int x, int y) => cells.TryGetValue((x, y), out var side) && side.Type == CellType.Wall && !standing.Contains(side);
        }

        /// <summary>
        /// Whether a bookcase could stand here, as far as the place itself is concerned.
        /// </summary>
        public bool Fits(Cell cell) => cell.Type == CellType.Path && cell.Stairs == null && game.IsFloor(cell) && game.TopOf(cell) == cell.Level + 1
            && !game.HidingSpots.ContainsKey((cell.X, cell.Y)) && !game.HallCells.ContainsKey((cell.X, cell.Y)) && Passage(cell) != null
            && !hollow.Any(h => Math.Abs(h.X - cell.X) + Math.Abs(h.Y - cell.Y) == 1); // one would see its side

        /// <summary>
        /// Moves a bookcase from one cell to another, if everything stays within reach.
        /// </summary>
        /// <returns>True if it moved.</returns>
        public bool Move(Cell from, Cell to)
        {
            if (!standing.Contains(from) || !Fits(to) || Passage(from) is not { } way)
                return false;
            var beside = cells[(from.X + way.dx, from.Y + way.dy)];
            var before = Reached(beside);
            if (!before.Contains(to))
                return false;
            (from.Type, to.Type) = (CellType.Path, CellType.Wall);
            if (beside == to || Reached(beside).Count != before.Count) // one more, one less
            {
                (from.Type, to.Type) = (CellType.Wall, CellType.Path);
                return false;
            }
            standing.Remove(from);
            standing.Add(to);
            return true;
        }

        /// <summary>
        /// Everything one gets to from here without passing a door, and the doors themselves.
        /// </summary>
        private HashSet<Cell> Reached(Cell from)
        {
            var reached = new HashSet<Cell> { from };
            var queue = new Queue<Cell>(reached);
            while (queue.TryDequeue(out var cell))
                foreach (var (dx, dy) in Ways.Concat(Ways.Select(w => (-w.dx, -w.dy))))
                    if (cell.Type != CellType.Door && cells.TryGetValue((cell.X + dx, cell.Y + dy), out var next) && cell.Joins(next) && game.IsFloor(next) && reached.Add(next))
                        queue.Enqueue(next);
            return reached;
        }
    }
}
