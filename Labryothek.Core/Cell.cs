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

        /// <summary>
        /// Bare wall or floor.
        /// </summary>
        [JsonIgnore]
        public bool Plain => Type == CellType.Wall || (Type == CellType.Path && Furniture is null or Core.Furniture.None);

        public Cell Copy() => new Cell { X = X, Y = Y, Type = Type, KeyColor = KeyColor, Furniture = Furniture, Facing = Facing, Before = Before };
    }
}
