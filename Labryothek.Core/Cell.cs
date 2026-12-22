using System.Text.Json.Serialization;

namespace Labryothek.Core
{
    public class Cell
    {
        private KeyColor keyColor;

        public CellType Type { get; set; }
        public int X { get; set; }
        public int Y { get; set; }

        /// <summary>
        /// Which doors a key opens, and which key a door needs. Only used by <see cref="CellType.Key"/> and
        /// <see cref="CellType.Door"/>; left out of the map file when it is the default (older maps have none).
        /// An unknown value from a file becomes <see cref="KeyColor.Gold"/>.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public KeyColor KeyColor
        {
            get => keyColor;
            set => keyColor = Enum.IsDefined(value) ? value : KeyColor.Gold;
        }

        private Furniture? furniture;

        /// <summary>
        /// What stands on a path cell. Null = nobody said so: if that is the case everywhere in a map (generated ones, older files), the
        /// game furnishes it by itself. As soon as one cell has a value, even <see cref="Core.Furniture.None"/>, only what the cells say stands there.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Furniture? Furniture
        {
            get => furniture;
            set => furniture = value is { } one && !Enum.IsDefined(one) ? Core.Furniture.None : value;
        }

        private int? facing;

        /// <summary>
        /// Where the player looks first at a start: 0 = up, then clockwise. Null = down the first open way.
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Facing
        {
            get => facing;
            set => facing = value is >= 0 and <= 3 ? value : null;
        }

        /// <summary>
        /// Only while a maze is drawn: what was here before (never changed afterwards, so copies share it). See <see cref="LevelBuilder.Restore"/>.
        /// </summary>
        [JsonIgnore]
        public Cell? Before { get; set; }

        // ---- Height: only in towers (see Tower), which are never saved ----

        /// <summary>
        /// How high a level is, in cells. A corridor is one level high.
        /// </summary>
        public const int LevelHeight = 2;
        public const int StairCells = 3; // from one level to the next

        /// <summary>
        /// The level the floor of this cell lies on; for stairs the one they begin on.
        /// </summary>
        [JsonIgnore]
        public int Level { get; set; }

        /// <summary>
        /// The level its ceiling lies on; 0 = as usual, see <see cref="GameLogic.TopOf"/>.
        /// </summary>
        [JsonIgnore]
        public int Top { get; set; }

        /// <summary>
        /// The floor of the tower it counts to, from 0. A loft is part of the floor below it.
        /// </summary>
        [JsonIgnore]
        public int Floor { get; set; }

        /// <summary>
        /// The way up (0 = up on the map, then clockwise) and which part of the stairs this is, from 0.
        /// </summary>
        [JsonIgnore]
        public (int Way, int Part)? Stairs { get; set; }

        /// <summary>
        /// How high the floor is at this place, in cells.
        /// </summary>
        public double FloorAt(double x, double z)
        {
            if (Stairs is not { } stairs)
                return Level * LevelHeight;
            double along = Math.Clamp(stairs.Way switch { 0 => Y + 1 - z, 1 => x - X, 2 => z - Y, _ => X + 1 - x }, 0, 1);
            return (Level + (stairs.Part + along) / StairCells) * LevelHeight;
        }

        /// <summary>
        /// Whether one can walk from this cell to the one beside it, as far as walls and heights are concerned.
        /// </summary>
        public bool Joins(Cell next)
        {
            int dx = next.X - X, dy = next.Y - Y;
            return Type != CellType.Wall && next.Type != CellType.Wall && EdgeTo(dx, dy) is { } edge && edge == next.EdgeTo(-dx, -dy);
        }

        internal bool Joins((int, int) next, Dictionary<(int, int), Cell> cells) => cells.TryGetValue(next, out var cell) && Joins(cell);

        /// <summary>
        /// The height of the floor at one edge, in parts of stairs; null at the sides of stairs.
        /// </summary>
        private int? EdgeTo(int dx, int dy)
        {
            if (Stairs is not { } stairs)
                return Level * StairCells;
            int way = (dx, dy) switch { (0, -1) => 0, (1, 0) => 1, (0, 1) => 2, _ => 3 };
            return way == stairs.Way ? Level * StairCells + stairs.Part + 1 : way == (stairs.Way + 2) % 4 ? Level * StairCells + stairs.Part : null;
        }

        /// <summary>
        /// Bare wall or floor.
        /// </summary>
        [JsonIgnore]
        public bool Plain => Type == CellType.Wall || (Type == CellType.Path && Furniture is null or Core.Furniture.None);

        public Cell Copy() => new Cell { X = X, Y = Y, Type = Type, KeyColor = KeyColor, Furniture = Furniture, Facing = Facing, Before = Before, Level = Level, Top = Top, Floor = Floor, Stairs = Stairs };
    }
}
