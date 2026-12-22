namespace Labryothek.Core
{
    /// <summary>
    /// What stands in the middle of a hall and gives it its character. Nobody walks through it.
    /// </summary>
    public enum Furniture
    {
        Table, // to hide under
        Altar,
        Books  // a heap of them
    }

    /// <summary>
    /// Halls are not marked in a map: wherever at least 3 x 3 cells are open, there is one (also in mazes drawn by hand).
    /// </summary>
    public static class Halls
    {
        private static readonly Furniture[] Order = { Furniture.Table, Furniture.Altar, Furniture.Books, Furniture.Table };

        /// <summary>
        /// The furniture, one piece per 3 x 3 cells, and all cells of the halls with the kind of furniture in them.
        /// </summary>
        /// <remarks>A piece has open cells all around it that it shares with no wall and no other piece, so it never cuts off a way.</remarks>
        public static (Dictionary<(int x, int y), Furniture> pieces, Dictionary<(int x, int y), Furniture> cells) Find(List<Cell> map)
        {
            var open = map.Where(c => c.Type != CellType.Wall).Select(c => (c.X, c.Y)).ToHashSet();
            var pieces = new Dictionary<(int x, int y), Furniture>();
            var cells = new Dictionary<(int x, int y), Furniture>();
            int halls = 0;
            foreach (var cell in map.OrderBy(c => c.Y).ThenBy(c => c.X))
            {
                var around = Around((cell.X, cell.Y)).ToList();
                if (!around.All(open.Contains))
                    continue;

                // Pieces close to each other stand in the same hall and are alike
                var near = pieces.Where(p => Apart(p.Key, (cell.X, cell.Y)) <= 2).ToList();
                var kind = near.Count > 0 ? near[0].Value : Order[halls % Order.Length];
                if (cell.Type == CellType.Path && near.All(p => Apart(p.Key, (cell.X, cell.Y)) == 2))
                {
                    if (near.Count == 0)
                        halls++;
                    pieces[(cell.X, cell.Y)] = kind;
                }
                foreach (var one in around)
                    cells.TryAdd(one, kind);
            }
            return (pieces, cells);
        }

        private static int Apart((int x, int y) a, (int x, int y) b) => Math.Max(Math.Abs(a.x - b.x), Math.Abs(a.y - b.y));

        private static IEnumerable<(int x, int y)> Around((int x, int y) cell) =>
            from dy in new[] { -1, 0, 1 } from dx in new[] { -1, 0, 1 } select (cell.x + dx, cell.y + dy);
    }
}
