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

        public Cell Copy() => new Cell { X = X, Y = Y, Type = Type, KeyColor = KeyColor };
    }
}
