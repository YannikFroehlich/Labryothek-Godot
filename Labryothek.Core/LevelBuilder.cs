using System.Text.Json;

namespace Labryothek.Core
{
    public class LevelBuilder
    {
        int minimumSize = 1;
        int maximumSize = 30;

        Grid? grid; // null until SetSize, SetMaze or Load

        // Event deklarieren: bool = gültig/nicht gültig, string = Nachricht für UI
        public event Action<bool, string>? MazeValidityChanged;

        // Undo/redo: whole copies of the maze (at most 32x32 cells, so cheap), the newest last
        private const int MaxHistory = 100;
        private readonly List<List<Cell>> undoSteps = new List<List<Cell>>();
        private readonly List<List<Cell>> redoSteps = new List<List<Cell>>();

        public bool CanUndo => undoSteps.Count > 0;
        public bool CanRedo => redoSteps.Count > 0;

        /// <summary>
        /// Remembers the maze as it is now, so the next change can be undone. Call it once before a change
        /// (a whole drawn stroke counts as one change). A new change makes redo impossible.
        /// </summary>
        public void Checkpoint()
        {
            if (grid == null)
                return;
            undoSteps.Add(Copy(grid.Cells));
            if (undoSteps.Count > MaxHistory)
                undoSteps.RemoveAt(0);
            redoSteps.Clear();
        }

        /// <summary>
        /// Goes back to the maze before the last change. Returns false if there is nothing to undo.
        /// </summary>
        public bool Undo() => Step(undoSteps, redoSteps);

        /// <summary>
        /// Repeats the last undone change. Returns false if there is nothing to redo.
        /// </summary>
        public bool Redo() => Step(redoSteps, undoSteps);

        private bool Step(List<List<Cell>> from, List<List<Cell>> to)
        {
            if (from.Count == 0 || grid == null)
                return false;
            to.Add(Copy(grid.Cells));
            var cells = from[^1];
            from.RemoveAt(from.Count - 1);
            SetMaze(cells);
            return true;
        }

        private static List<Cell> Copy(IEnumerable<Cell> cells) =>
            cells.Select(c => c.Copy()).ToList();

        /// <summary>
        /// Checks if the size is not too big or too small
        /// Sets the size of the Grid.
        /// </summary>
        /// <param name="size"></param>
        /// <exception cref="ArgumentOutOfRangeException"></exception>
        public void SetSize(int size)
        {
            if (size <= minimumSize)
                throw new ArgumentOutOfRangeException(nameof(size), $"Size must be over {minimumSize}.");
            if (size > maximumSize)
                throw new ArgumentOutOfRangeException(nameof(size), $"Size must be under {maximumSize+1}.");

            grid = new Grid(size+2);
            foreach (var cell in grid.Cells)
                cell.Furniture = Furniture.None;
            CheckMazeValidity();
        }

        /// <summary>
        /// Checks if the size is a valid number and within the allowed range.
        /// </summary>
        /// <param name="input"></param>
        /// <returns></returns>
        public (bool isValid, string message) CheckSize(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return (true, ""); // leer = kein Fehler

            if (!int.TryParse(input, out int size))
                return (false, "Please enter a valid number.");

            if (size <= minimumSize)
                return (false, $"Size must be over {minimumSize}.");

            if (size > maximumSize)
                return (false, $"Size must be under {maximumSize+1}.");

            return (true, "");
        }

        /// <summary>
        /// Checks if the grid is initialized and if the coordinates are within the grid bounds
        /// Sets the type of a specific cell in the grid.
        /// </summary>
        /// <param name="x"></param>
        /// <param name="y"></param>
        /// <param name="typ"></param>
        /// <exception cref="InvalidOperationException"></exception>
        /// <exception cref="ArgumentOutOfRangeException"></exception>
        /// <param name="color">For keys and doors: which ones belong together. Ignored for other types.</param>
        /// <param name="furniture">What stands on a path cell; it has to fit (<see cref="Halls.WhyNot"/>). Ignored for other types.</param>
        /// <param name="facing">Where the player looks first at a start (<see cref="Cell.Facing"/>). Ignored for other types.</param>
        /// <param name="level">How high the floor lies, in levels. Null = as before. Ignored for walls.</param>
        public void SetCell(int x, int y, CellType typ, KeyColor color = KeyColor.Gold, Furniture furniture = Furniture.None, int? facing = null, int? level = null)
        {
            if (grid == null)
                throw new InvalidOperationException("Grid is not initialized. Set size first.");

            var cell = grid.Cells.FirstOrDefault(c => c.X == x && c.Y == y);
            if (cell == null)
                throw new ArgumentOutOfRangeException("Coordinates are outside the grid.");

            // Randzellen immer Wall
            if (x == 0 || y == 0 || x == grid.Cells.Max(c => c.X) || y == grid.Cells.Max(c => c.Y))
            {
                cell.Type = CellType.Wall;
                return;
            }

            // Only one target: placing it again moves it
            if (typ == CellType.End)
                foreach (var oldTarget in grid.Cells.Where(c => c.Type == CellType.End && c != cell))
                    oldTarget.Type = CellType.Path;

            // A thing in the place of another thing: below it is still the same
            if (cell.Plain || (typ == CellType.Wall || (typ == CellType.Path && furniture == Furniture.None)))
                cell.Before = cell.Copy();

            cell.Type = typ;
            cell.KeyColor = typ is CellType.Key or CellType.Door ? color : KeyColor.Gold;
            cell.Furniture = typ == CellType.Path ? furniture : Furniture.None;
            cell.Facing = typ == CellType.Start ? facing : null;
            cell.Level = cell.Floor = typ == CellType.Wall ? 0 : level ?? cell.Level;
            cell.Stairs = null;
            ClearMisfits();
            CheckMazeValidity();
        }

        /// <summary>
        /// Stairs from one level to the next, on the three cells from (x, y) on. Where they begin and end the way is opened, if there is a wall.
        /// </summary>
        /// <param name="way">Up: 0 = up on the map, then clockwise.</param>
        public void SetStairs(int x, int y, int way, int level)
        {
            if (WhyNoStairs(GetMaze().Cells, x, y, way, level) is { } reason)
                throw new InvalidOperationException(reason);
            var cells = grid!.Cells.ToDictionary(c => (c.X, c.Y));
            var (dx, dy) = Ways[way];
            foreach (var (part, high) in new[] { (-1, level), (Cell.StairCells, level + 1) })
                if (cells[(x + part * dx, y + part * dy)] is { Type: CellType.Wall } end && !Outer(end))
                    SetCell(end.X, end.Y, CellType.Path, level: high);
            for (int part = 0; part < Cell.StairCells; part++)
                SetCell(x + part * dx, y + part * dy, CellType.Path, level: level);
            for (int part = 0; part < Cell.StairCells; part++)
                cells[(x + part * dx, y + part * dy)].Stairs = (way, part);
            ClearMisfits();
            CheckMazeValidity();
        }

        /// <summary>
        /// Why stairs cannot begin there, or null if they can.
        /// </summary>
        public static string? WhyNoStairs(List<Cell> map, int x, int y, int way, int level)
        {
            if (level >= Cell.MaxLevel)
                return "This is the highest floor. Stairs lead up from the floor you have chosen.";
            var (dx, dy) = Ways[way];
            int size = map.Max(c => c.X) + 1;
            return Enumerable.Range(0, Cell.StairCells + 1).All(i => x + i * dx > 0 && y + i * dy > 0 && x + i * dx < size - 1 && y + i * dy < size - 1) ? null
                : "Stairs take three cells and one more to arrive on. Turn them or begin farther away from the edge.";
        }

        private static readonly (int dx, int dy)[] Ways = { (0, -1), (1, 0), (0, 1), (-1, 0) };

        private bool Outer(Cell cell) => cell.X == 0 || cell.Y == 0 || cell.X == grid!.Cells.Max(c => c.X) || cell.Y == grid.Cells.Max(c => c.Y);

        /// <summary>
        /// All cells of the stairs this one belongs to, or only the cell itself.
        /// </summary>
        public List<Cell> StairsAt(int x, int y)
        {
            var cells = GetMaze().Cells.ToDictionary(c => (c.X, c.Y));
            var cell = cells[(x, y)];
            if (cell.Stairs is not { } stairs)
                return new List<Cell> { cell };
            var (dx, dy) = Ways[stairs.Way];
            return Enumerable.Range(0, Cell.StairCells).Select(part => cells.GetValueOrDefault((x + (part - stairs.Part) * dx, y + (part - stairs.Part) * dy)))
                .Where(c => c?.Stairs is { } other && other.Way == stairs.Way && c.Level == cell.Level).ToList()!;
        }

        /// <summary>
        /// What was in a cell before what is there now. Without a memory of it (a loaded or generated maze): the floor below a thing, or a wall instead of the floor.
        /// </summary>
        public Cell Previous(int x, int y)
        {
            var cells = grid!.Cells;
            var cell = cells.First(c => (c.X, c.Y) == (x, y));
            var before = cell.Before;
            while (before != null && (Same(before, cell) || before.Stairs != null || (before.Furniture is { } piece && Halls.WhyNot(cells, x, y, piece) != null)
                                      || (before.Type == CellType.End && cells.Any(c => c.Type == CellType.End))))
                before = before.Before;
            return before ?? new Cell { X = x, Y = y, Type = cell.Plain ? CellType.Wall : CellType.Path, Level = cell.Level, Furniture = Furniture.None, Before = cell.Plain && cell.Type == CellType.Path ? cell.Copy() : null };
        }

        /// <summary>
        /// Brings back <see cref="Previous"/>; for stairs in all their cells.
        /// </summary>
        public void Restore(int x, int y)
        {
            foreach (var (cell, before) in StairsAt(x, y).Select(c => (c, Previous(c.X, c.Y))).ToList()) // all of them before the first change
            {
                SetCell(cell.X, cell.Y, before.Type, before.KeyColor, before.Furniture ?? Furniture.None, before.Facing, before.Level);
                cell.Before = before.Before;
            }
        }

        private static bool Same(Cell a, Cell b) => (a.Type, a.KeyColor, a.Furniture, a.Facing, a.Level, a.Stairs) == (b.Type, b.KeyColor, b.Furniture, b.Facing, b.Level, b.Stairs);

        /// <summary>
        /// Takes away what lost its room or its wall by a change beside it.
        /// </summary>
        private void ClearMisfits()
        {
            // Stairs with a part missing are only a floor
            foreach (var cell in grid!.Cells.Where(c => c.Stairs != null && (c.Type != CellType.Path || StairsAt(c.X, c.Y).Count < Cell.StairCells)).ToList())
                cell.Stairs = null;
            foreach (var cell in grid.Cells.Where(c => c.Stairs != null))
                cell.Furniture = Furniture.None;
            foreach (var cell in grid!.Cells.Where(c => c.Furniture is { } piece && piece != Furniture.None))
                if (cell.Type != CellType.Path || Halls.WhyNot(grid.Cells, cell.X, cell.Y, cell.Furniture!.Value) != null)
                    cell.Furniture = Furniture.None;
            SetTops();
        }

        /// <summary>
        /// A hall is as high as it has to be to look into it from every floor around it.
        /// </summary>
        private void SetTops()
        {
            foreach (var cell in grid!.Cells)
                cell.Top = 0;
            if (grid.Cells.All(c => c.Level == 0))
                return;
            var cells = grid.Cells.ToDictionary(c => (c.X, c.Y));
            var left = Halls.Find(grid.Cells).cells.Keys.ToHashSet();
            while (left.Count > 0)
            {
                var hall = new List<Cell> { cells[left.First()] };
                left.Remove((hall[0].X, hall[0].Y));
                int highest = 0;
                for (int i = 0; i < hall.Count; i++)
                    foreach (var (dx, dy) in Ways)
                    {
                        var next = cells[(hall[i].X + dx, hall[i].Y + dy)]; // the outer ring is wall
                        if (next.Level == hall[0].Level && next.Stairs == null && left.Remove((next.X, next.Y)))
                            hall.Add(next);
                        else if (next.Type != CellType.Wall)
                            highest = Math.Max(highest, next.Level + (next.Stairs != null ? 1 : 0));
                    }
                if (highest + 1 > hall[0].Level + 2)
                    hall.ForEach(c => c.Top = highest + 1);
            }
        }

        /// <summary>
        /// The current maze.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown if there is none yet (no SetSize, SetMaze or Load).</exception>
        public Grid GetMaze() => grid ?? throw new InvalidOperationException("Grid is not initialized. Set size first.");

        /// <summary>
        /// Checks if the maze has at least one start point and exactly one end point.
        /// </summary>
        public void CheckMazeValidity()
        {
            if (grid == null)
                return;

            int startCount = grid.Cells.Count(c => c.Type == CellType.Start);
            int endCount = grid.Cells.Count(c => c.Type == CellType.End);

            string message = "";

            if (startCount == 0 && endCount == 0)
                message = "Maze must have a start and a target point.";
            else if (startCount == 0)
                message = "Maze must have a start point.";
            else if (endCount == 0)
                message = "Maze must have a target point.";
            else if (endCount > 1)
                message = "Maze cant have more than one target point";
            else if (!GameLogic.AllStartsReachGoal(grid.Cells))
                message = grid.Cells.Any(c => c.Type == CellType.Door)
                    ? "Target point must be reachable from every start point. A door only opens with a key of its colour found before it."
                    : "Target point must be reachable from every start point." + (grid.Cells.Any(c => c.Level > 0) ? " Only stairs lead to another floor." : "");

            MazeValidityChanged?.Invoke(message == "", message);
        }


        /// <summary>
        /// Saves the current grid state to the specified file.
        /// </summary>
        /// <param name="fileInfo">The file to which the grid state will be saved. The file path must be valid and writable.</param>
        /// <exception cref="InvalidOperationException">Thrown if the grid is not initialized.</exception>
        public void Save(FileInfo fileInfo)
        {
            if (grid == null)
                throw new InvalidOperationException("Grid is not initialized.");

            var options = new JsonSerializerOptions { WriteIndented = true };
            string json = JsonSerializer.Serialize(grid.Cells, options);
            File.WriteAllText(fileInfo.FullName, json);
        }

        /// <summary>
        /// Checks if the file exists and contains valid JSON data.
        /// If valid, loads the grid state from the specified file.
        /// </summary>
        /// <param name="fileInfo"></param>
        /// <exception cref="FileNotFoundException"></exception>
        /// <exception cref="InvalidDataException"></exception>
        public void Load(FileInfo fileInfo)
        {
            if (!fileInfo.Exists)
                throw new FileNotFoundException("File not found.", fileInfo.FullName);

            var cells = JsonSerializer.Deserialize<List<Cell>>(File.ReadAllText(fileInfo.FullName));
            SetMaze(cells ?? new List<Cell>());
        }

        /// <summary>
        /// Replaces the grid with the given cells, e.g. a generated maze. The outer ring always becomes wall.
        /// </summary>
        /// <param name="cells">Cells of a square map, outer wall included.</param>
        /// <exception cref="InvalidDataException">Thrown if there are no cells or the size is out of range.</exception>
        public void SetMaze(List<Cell> cells)
        {
            if (cells == null || !cells.Any() || cells.Any(c => c == null))
                throw new InvalidDataException("JSON file is invalid.");

            int size = Math.Max(cells.Max(c => c.X), cells.Max(c => c.Y)) + 1;
            if (size < minimumSize + 3 || size > maximumSize + 2 || cells.Any(c => c.X < 0 || c.Y < 0))
                throw new InvalidDataException("Map size is out of range.");

            grid = new Grid(size);

            foreach (var cell in cells)
            {
                var target = grid.Cells.FirstOrDefault(c => c.X == cell.X && c.Y == cell.Y);
                var outerwall = cell.X == 0 || cell.Y == 0 || cell.X == size - 1 || cell.Y == size - 1;
                if (target != null)
                    if (outerwall)
                        target.Type = CellType.Wall;
                    else
                    {
                        target.Type = cell.Type;
                        target.KeyColor = cell.KeyColor;
                        target.Furniture = cell.Furniture;
                        target.Facing = cell.Facing;
                        target.Before = cell.Before;
                        if (cell.Type != CellType.Wall)
                            (target.Level, target.Floor, target.Stairs, target.Top) = (cell.Level, cell.Floor, cell.Stairs, cell.Top);
                    }
            }

            // What the game would put into this maze by itself is written down, so it can be changed
            if (grid.Cells.All(c => c.Furniture == null))
            {
                var game = GameLogic.Unchecked(grid.Cells);
                foreach (var cell in grid.Cells.Where(c => c.Type == CellType.Path))
                    cell.Furniture = game.Furniture.TryGetValue((cell.X, cell.Y), out var piece) ? piece
                        : !game.HidingSpots.TryGetValue((cell.X, cell.Y), out var side) ? null
                        : side switch { (0, -1) => Furniture.WardrobeUp, (1, 0) => Furniture.WardrobeRight, (0, 1) => Furniture.WardrobeDown, _ => Furniture.WardrobeLeft };
            }
            foreach (var cell in grid.Cells)
                cell.Furniture ??= Furniture.None;
            ClearMisfits();
            CheckMazeValidity();
        }
    }
}
