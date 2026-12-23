namespace Labryothek.Core
{
    /// <summary>
    /// The small maze a new player learns the game in: a corridor to walk and run, a lighter, a key round the corner, its door, a wardrobe with the ghost
    /// at the other end of the corridor, a corner to look round and the golden book in a hall.
    /// </summary>
    public static class Tutorial
    {
        public static readonly (int x, int y) Lighter = (8, 1), GhostHome = (13, 9), GhostLooks = (13, 4), GhostLeaves = (9, 11);
        public const int BehindDoor = 12; // from this column on the player is through the door

        private static readonly string[] Rows =
        {
            "###############",
            "#S........#####",
            "#########.#####",
            "#######...D...#",
            "#######.#####.#",
            "####K...#####W#",
            "#############.#",
            "#############.#",
            "#############.#",
            "##.....######.#",
            "##.....######.#",
            "##..E.........#",
            "##.....########",
            "##.....########",
            "###############"
        };

        public static List<Cell> Map() => Rows.SelectMany((row, y) => row.Select((sign, x) => new Cell
        {
            X = x, Y = y, Facing = sign == 'S' ? 1 : null, Furniture = sign == 'W' ? Furniture.WardrobeRight : Furniture.None,
            Type = sign switch { '#' => CellType.Wall, 'S' => CellType.Start, 'E' => CellType.End, 'K' => CellType.Key, 'D' => CellType.Door, _ => CellType.Path }
        })).ToList();
    }
}
