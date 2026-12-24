namespace Labryothek.Core
{
    public class GameLogic
    {
        public List<Cell> Map { get; }
        public Player Player { get; private set; }

        /// <summary>
        /// The library ghost, if this game has one (set by the view that starts the game).
        /// </summary>
        public Ghost? Ghost { get; set; }

        // The key colours the player holds, one bit per colour. Key cells keep their type (the map is not changed,
        // so Play Again gets the keys back); the views hide the keys of a colour once it is held.
        private int heldKeys;

        /// <summary>
        /// True once the player stepped on a key of this colour: from then on every door of that colour is open.
        /// </summary>
        public bool HasKey(KeyColor color) => (heldKeys & Bit(color)) != 0;

        /// <summary>
        /// Raised once per colour, when the first key of that colour is picked up.
        /// </summary>
        public event Action<KeyColor>? KeyCollected;

        private static int Bit(KeyColor color) => 1 << (int)color;

        /// <summary>
        /// Initializes a new instance of the <see cref="GameLogic"/> class with the specified map.
        /// </summary>
        /// <param name="map">The map represented as a list of <see cref="Cell"/> objects. Cannot be <see langword="null"/>.</param>
        /// <param name="furnished">With furniture in the halls (<see cref="Halls"/>), which blocks the way; without it they are just empty.</param>
        /// <exception cref="ArgumentNullException">Thrown if <paramref name="map"/> is <see langword="null"/>.</exception>
        public GameLogic(List<Cell> map, bool furnished = false) : this(map, furnished, check: true) { }

        /// <summary>
        /// A furnished map that may still be unfinished, only to look at: there is no player in it.
        /// </summary>
        public static GameLogic Unchecked(List<Cell> map) => new(map, furnished: true, check: false);

        private GameLogic(List<Cell> map, bool furnished, bool check)
        {
            Map = map ?? throw new ArgumentNullException(nameof(map));
            Player = check ? SpawnPlayer() : null!;
            HidingSpots = FindHidingSpots(map);
            (Furniture, HallCells) = furnished ? Halls.Find(map) : (new(), new());
        }

        /// <summary>
        /// Puts the player back on a starting point (caught by the ghost). Keys stay found.
        /// </summary>
        public void Respawn()
        {
            Player = SpawnPlayer();
            PlayerHidden = false;
        }

        /// <summary>
        /// Cells with a wardrobe to hide in, and the side of the cell it stands on: where the map says so, or else in dead ends (a path cell
        /// with one open neighbour), about every second one, on the back wall.
        /// </summary>
        public IReadOnlyDictionary<(int x, int y), (int dx, int dy)> HidingSpots { get; }

        /// <summary>
        /// The furniture by the cell it stands on.
        /// </summary>
        public IReadOnlyDictionary<(int x, int y), Furniture> Furniture { get; }

        /// <summary>
        /// All cells of the halls, with the kind of furniture there.
        /// </summary>
        public IReadOnlyDictionary<(int x, int y), Furniture> HallCells { get; }

        /// <summary>
        /// Where the player looks first at a start (<see cref="Cell.Facing"/>): as the map says, or down the first open way.
        /// </summary>
        public int StartFacing(Cell start) => start.Facing
            ?? Math.Max(0, Array.FindIndex(Directions, d => Map.Any(c => (c.X, c.Y) == (start.X + d.dx, start.Y + d.dy) && start.Joins(c) && IsFloor(c) && IsPassable(c))));

        /// <summary>
        /// Neither a wall nor furniture.
        /// </summary>
        public bool IsFloor(Cell cell) => cell.Type != CellType.Wall && !Furniture.ContainsKey((cell.X, cell.Y));

        /// <summary>
        /// The level the ceiling of a cell lies on: one above the floor, two in halls and on stairs.
        /// </summary>
        public int TopOf(Cell cell) => cell.Top > 0 ? cell.Top : cell.Level + (cell.Stairs != null || HallCells.ContainsKey((cell.X, cell.Y)) ? 2 : 1);

        /// <summary>
        /// Whether a straight line from one point to another stays between the floors and the ceilings, and out of the cells that are in the way.
        /// </summary>
        /// <param name="inTheWay">Which cells are; walls always.</param>
        public static bool ClearLine(GameLogic game, IReadOnlyDictionary<(int, int), Cell> cells, (double x, double y, double z) from, (double x, double y, double z) to, Func<Cell, bool>? inTheWay = null)
        {
            const double slack = 0.05; // things lie on the floor
            double dx = to.x - from.x, dy = to.y - from.y, dz = to.z - from.z;
            int samples = (int)(Math.Sqrt(dx * dx + dz * dz) * 10);
            for (int i = 1; i < samples; i++)
            {
                double part = (double)i / samples, x = from.x + dx * part, y = from.y + dy * part, z = from.z + dz * part;
                if (!cells.TryGetValue(((int)Math.Floor(x), (int)Math.Floor(z)), out var cell) || cell.Type == CellType.Wall
                    || y < cell.FloorAt(x, z) - slack || y > game.TopOf(cell) * Cell.LevelHeight + slack || inTheWay?.Invoke(cell) == true)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// True while the player hides in a wardrobe or under a table: a ghost that is not hunting them does not see them there.
        /// </summary>
        public bool PlayerHidden { get; private set; }

        /// <summary>
        /// Hides the player if they stand in a cell with a wardrobe or beside a table.
        /// </summary>
        /// <returns>True if they are hidden now.</returns>
        /// <param name="atHand">The view knows that there is something to hide in (<see cref="Plan"/>).</param>
        public bool TryHide(bool atHand = false)
        {
            PlayerHidden = atHand || HidingSpots.ContainsKey((Player.X, Player.Y))
                || Directions.Any(d => Furniture.TryGetValue((Player.X + d.dx, Player.Y + d.dy), out var piece) && piece == Core.Furniture.Table);
            return PlayerHidden;
        }

        public void LeaveHiding() => PlayerHidden = false;

        private static Dictionary<(int x, int y), (int dx, int dy)> FindHidingSpots(List<Cell> map)
        {
            var open = map.Where(c => c.Type != CellType.Wall).Select(c => (c.X, c.Y)).ToHashSet();
            if (map.Any(c => c.Furniture != null))
                return map.Where(c => c.Type == CellType.Path && c.Furniture.WardrobeSide() is { } side && !open.Contains((c.X + side.dx, c.Y + side.dy)))
                          .ToDictionary(c => (c.X, c.Y), c => c.Furniture.WardrobeSide()!.Value);
            var deadEnds = map.Where(c => c.Type == CellType.Path && c.Stairs == null
                                          && Directions.Count(d => open.Contains((c.X + d.dx, c.Y + d.dy))) == 1)
                              .Select(c => (c.X, c.Y)).ToList();
            // Half of them, picked by position (the same every time); small mazes keep all
            var some = deadEnds.Where(d => (unchecked((uint)(d.X * 73856093 ^ d.Y * 19349663)) >> 4 & 1) == 0).ToList();
            return (deadEnds.Count <= 3 || some.Count == 0 ? deadEnds : some).ToDictionary(d => d, d =>
            {
                var (dx, dy) = Directions.First(way => open.Contains((d.X + way.dx, d.Y + way.dy)));
                return (-dx, -dy);
            });
        }

        /// <summary>
        /// Checks the map and places the player at a random starting point on it.
        /// </summary>
        /// <remarks>This method validates the map configuration before spawning the player. It ensures
        /// that: <list type="bullet"> <item>The map contains at least one starting point.</item> <item>The map contains
        /// exactly one target point.</item> <item>No starting point, target point, or path point is located on the
        /// outer wall of the map.</item> </list> If any of these conditions are violated, an <see
        /// cref="InvalidOperationException"/> is thrown.</remarks>
        /// <exception cref="InvalidOperationException">Thrown if the map configuration is invalid. The exception message contains details about the specific
        /// issues.</exception>
        private Player SpawnPlayer()
        {
            if (Map.Count == 0)
                throw new InvalidOperationException("- Map is empty");

            var startPoints = Map.Where(c => c.Type == CellType.Start).ToList();
            var endPoints = Map.Where(c => c.Type == CellType.End).ToList();
            int maxX = Map.Max(c => c.X);
            int maxY = Map.Max(c => c.Y);

            List<string> errors = new List<string>();

            if (startPoints.Count == 0)
                errors.Add("- Map contains no startpoint");
            if (endPoints.Count == 0)
                errors.Add("- Map contains no targetpoint");
            if (endPoints.Count > 1)
                errors.Add("- Map contains more than one targetpoint");
            if (Map.Any(c => c.Type != CellType.Wall && (c.X == 0 || c.Y == 0 || c.X == maxX || c.Y == maxY)))
                errors.Add("- Startpoint, targetpoint or path is located on the outer wall");
            if (errors.Count == 0 && !AllStartsReachGoal(Map))
                errors.Add("- Targetpoint cannot be reached from every startpoint");

            if (errors.Count > 0)
                throw new InvalidOperationException(string.Join(Environment.NewLine, errors));

            var start = startPoints[Random.Shared.Next(startPoints.Count)];
            return new Player(start.X, start.Y);
        }

        /// <summary>
        /// Attempts to move the player forward based on their current direction.
        /// </summary>
        /// <remarks>The method checks if the next position in the player's direction is valid and not
        /// obstructed by a wall.  If the move is valid, the player's position is updated. If the target cell is of type
        /// <see cref="CellType.End"/>,  the method returns <see langword="true"/>; otherwise, it returns <see
        /// langword="false"/>.</remarks>
        /// <returns><see langword="true"/> if the player successfully moves to a cell of type <see cref="CellType.End"/>; 
        /// otherwise, <see langword="false"/>.</returns>
        public bool TryMovePlayerForward()
        {
            var (newX, newY) = Player.GetNextPosition();
            var target = Map.FirstOrDefault(c => c.X == newX && c.Y == newY);

            if (target != null && IsPassable(target))
                return MovePlayerTo(newX, newY);

            return false;
        }

        /// <summary>
        /// Whether the player can enter the cell: no wall, no furniture, and no door unless the key of its colour was found (and used,
        /// see <see cref="UnlockByHand"/>).
        /// </summary>
        public bool IsPassable(Cell cell) =>
            IsFloor(cell) && IsOpen(cell, heldKeys) && (!UnlockByHand || cell.Type != CellType.Door || unlocked.Contains((cell.X, cell.Y)));

        /// <summary>
        /// With this, holding a key opens no door yet: each one has to be unlocked (<see cref="Unlock"/>).
        /// </summary>
        public bool UnlockByHand { get; init; }

        /// <summary>
        /// With this, walking over a key is not enough: it has to be taken (<see cref="TakeKey"/>).
        /// </summary>
        public bool TakeKeysByHand { get; init; }

        private readonly HashSet<(int x, int y)> unlocked = new();

        /// <summary>
        /// Unlocks one door, if the player holds its key.
        /// </summary>
        /// <returns>True if it is open now.</returns>
        public bool Unlock(Cell door)
        {
            if (door.Type != CellType.Door || !HasKey(door.KeyColor))
                return false;
            unlocked.Add((door.X, door.Y));
            return true;
        }

        private static bool IsOpen(Cell cell, int keys) =>
            cell.Type != CellType.Wall && !cell.Furniture.Blocks() && (cell.Type != CellType.Door || (keys & Bit(cell.KeyColor)) != 0);

        /// <summary>
        /// The keys held after stepping on the cell: a key lying there is picked up.
        /// </summary>
        private static int PickUp(Cell cell, int keys) => cell.Type == CellType.Key ? keys | Bit(cell.KeyColor) : keys;

        /// <summary>
        /// Puts the player on the cell (the caller checked that it may go there) and picks up a key lying there.
        /// </summary>
        /// <returns><see langword="true"/> if the cell is the goal.</returns>
        public bool MovePlayerTo(int x, int y)
        {
            Player.MoveTo(x, y);
            PlayerHidden = false;
            var cell = Map.FirstOrDefault(c => c.X == x && c.Y == y);

            if (cell?.Type == CellType.Key && !TakeKeysByHand)
                TakeKey(cell.KeyColor);
            return cell?.Type == CellType.End;
        }

        public void TakeKey(KeyColor color)
        {
            if (HasKey(color))
                return;
            heldKeys |= Bit(color);
            KeyCollected?.Invoke(color);
        }

        /// <summary>
        /// Berechnet den kürzesten Pfad vom Spieler zum Zielpunkt, fetching the keys it needs on the way. While a key
        /// is still to be fetched, the path only leads to that key (the next step of the way).
        /// </summary>
        /// <returns>Liste der Zellen, die den Pfad darstellen, oder null, wenn kein Pfad existiert.</returns>
        public List<Cell>? GetPathToGoal()
        {
            var start = Map.FirstOrDefault(c => c.X == Player.X && c.Y == Player.Y);
            var goal = Map.FirstOrDefault(c => c.Type == CellType.End);
            if (start == null || goal == null) return null;

            var parents = Explore(Map.Where(c => !Furniture.ContainsKey((c.X, c.Y))).ToList(), start, heldKeys);
            (Cell cell, int keys)? end = null;
            foreach (var state in parents.Keys)
                if (state.cell == goal)
                {
                    end = state; // the first one reached is the shortest way
                    break;
                }
            if (end == null) return null;

            var states = new List<(Cell cell, int keys)>();
            for (var state = end; state != null; state = parents[state.Value])
                states.Add(state.Value);
            states.Reverse(); // states[0] is where the player stands

            var path = new List<Cell>();
            foreach (var (cell, keys) in states.Skip(1))
            {
                path.Add(cell);
                if (keys != states[0].keys)
                    break; // a new key: the hint ends here, the rest follows once it is picked up
            }
            return path; // without the start cell
        }

        /// <summary>
        /// Prüft, ob das Ziel von jedem Startpunkt aus erreichbar ist, picking up keys on the way: a door only lets
        /// through who found a key of its colour before it.
        /// </summary>
        public static bool AllStartsReachGoal(List<Cell> map)
        {
            var goal = map.FirstOrDefault(c => c.Type == CellType.End);
            if (goal == null) return false;

            return map.Where(c => c.Type == CellType.Start)
                      .All(start => Explore(map, start, 0).Keys.Any(state => state.cell == goal));
        }

        private static readonly (int dx, int dy)[] Directions = { (0, -1), (1, 0), (0, 1), (-1, 0) }; // up, right, down, left

        /// <summary>
        /// Breitensuche ab <paramref name="from"/> (holding <paramref name="keys"/>) über alle Zellen, die man betreten
        /// kann. A state is a cell plus the keys held there, since a door may be closed on the way to a key and open
        /// on the way back. Liefert für jeden erreichbaren Zustand seinen Vorgänger (Start: null), in the order reached.
        /// </summary>
        /// <remarks>At most 8 key sets (3 colours) per cell, so still small for the largest maps.</remarks>
        private static Dictionary<(Cell cell, int keys), (Cell cell, int keys)?> Explore(List<Cell> map, Cell from, int keys)
        {
            var lookup = new Dictionary<(int, int), Cell>();
            foreach (var c in map)
                lookup.TryAdd((c.X, c.Y), c);

            var first = (from, PickUp(from, keys));
            var parents = new Dictionary<(Cell cell, int keys), (Cell cell, int keys)?> { [first] = null };
            var queue = new Queue<(Cell cell, int keys)>();
            queue.Enqueue(first);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var (dx, dy) in Directions)
                {
                    // Mark on enqueue, otherwise open areas enqueue every shortest path (exponential).
                    if (lookup.TryGetValue((current.cell.X + dx, current.cell.Y + dy), out var next)
                        && current.cell.Joins(next) && IsOpen(next, current.keys))
                    {
                        var state = (next, PickUp(next, current.keys));
                        if (parents.TryAdd(state, current))
                            queue.Enqueue(state);
                    }
                }
            }

            return parents;
        }
    }
}
