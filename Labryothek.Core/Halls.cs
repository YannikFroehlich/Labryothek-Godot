namespace Labryothek.Core
{
    /// <summary>
    /// What stands in a hall and gives it its character (nobody walks through it), and wardrobes, which stand in the wall on one side of any cell.
    /// </summary>
    public enum Furniture
    {
        Table, // to hide under
        Altar,
        Books, // a heap of them
        None,  // free floor
        WardrobeUp, // the sides in the order of Directions
        WardrobeRight,
        WardrobeDown,
        WardrobeLeft,
        CouchUp, // a small one with a side table, against the wall on that side; only to look at
        CouchRight,
        CouchDown,
        CouchLeft
    }

    public static class FurnitureKinds
    {
        /// <summary>
        /// Stands in the middle of its cell, in everybody's way.
        /// </summary>
        public static bool Blocks(this Furniture? piece) => piece is Furniture.Table or Furniture.Altar or Furniture.Books;

        /// <summary>
        /// The side a wardrobe stands on, or null if it is none.
        /// </summary>
        public static (int dx, int dy)? WardrobeSide(this Furniture? piece) => piece switch
        {
            Furniture.WardrobeUp => (0, -1), Furniture.WardrobeRight => (1, 0), Furniture.WardrobeDown => (0, 1), Furniture.WardrobeLeft => (-1, 0), _ => null
        };

        /// <summary>
        /// The same for a couch.
        /// </summary>
        public static (int dx, int dy)? CouchSide(this Furniture? piece) =>
            piece is >= Furniture.CouchUp and <= Furniture.CouchLeft ? (piece - Furniture.CouchUp + Furniture.WardrobeUp).WardrobeSide() : null;
    }

    /// <summary>
    /// Halls are not marked in a map: wherever at least 3 x 3 cells are open, there is one (also in mazes drawn by hand).
    /// </summary>
    public static class Halls
    {
        private static readonly Furniture[] Couches = { Furniture.CouchUp, Furniture.CouchRight, Furniture.CouchDown, Furniture.CouchLeft };
        private static readonly Furniture[] Order = { Furniture.Table, Furniture.Altar, Furniture.Books, Furniture.Table };

        /// <summary>
        /// The furniture and all cells of the halls with the kind of furniture in them. A hall has one piece in its middle and is free
        /// otherwise; only a long one has two different ones, as far apart as it goes.
        /// </summary>
        /// <remarks>A piece has open cells all around it that it shares with no wall and no other piece, so it never cuts off a way.</remarks>
        public static (Dictionary<(int x, int y), Furniture> pieces, Dictionary<(int x, int y), Furniture> cells) Find(List<Cell> map)
        {
            if (map.Any(c => c.Furniture != null))
                return ByHand(map);
            var levels = map.Where(c => c.Type != CellType.Wall && c.Stairs == null).ToDictionary(c => (c.X, c.Y), c => c.Level);
            var pieces = new Dictionary<(int x, int y), Furniture>();
            var cells = new Dictionary<(int x, int y), Furniture>();
            int halls = 0;
            // Free all around, on one level: no room goes over a railing
            var left = map.OrderBy(c => c.Y).ThenBy(c => c.X).Where(c => Around((c.X, c.Y)).All(at => levels.TryGetValue(at, out int level) && level == c.Level)).ToList();
            while (left.Count > 0)
            {
                var hall = new List<Cell> { left[0] };
                left.RemoveAt(0);
                for (int i = 0; i < hall.Count; i++) // what is this close to each other is one hall
                {
                    var near = left.Where(c => c.Level == hall[i].Level && Apart((c.X, c.Y), (hall[i].X, hall[i].Y)) <= 2).ToList();
                    hall.AddRange(near);
                    left.RemoveAll(near.Contains);
                }
                var free = hall.Where(c => c.Type == CellType.Path).ToList();
                var kind = hall[0].Top > 0 ? Furniture.Table : Order[halls % Order.Length]; // the reading hall of a tower always has a table
                if (free.Count > 0 && hall[0].Top == 0)
                    halls++;
                foreach (var cell in hall.SelectMany(c => Around((c.X, c.Y))))
                    cells.TryAdd(cell, kind);

                int wide = hall.Max(c => c.X) - hall.Min(c => c.X), high = hall.Max(c => c.Y) - hall.Min(c => c.Y);
                if (Math.Max(wide, high) >= 4 && Math.Min(wide, high) <= 2 && free.Count > 1) // 7 cells long
                {
                    var (one, other) = (free.MinBy(c => c.X + c.Y)!, free.MaxBy(c => c.X + c.Y)!);
                    pieces[(one.X, one.Y)] = kind;
                    if (Apart((one.X, one.Y), (other.X, other.Y)) >= 2)
                        pieces[(other.X, other.Y)] = kind == Furniture.Books ? Furniture.Table : Furniture.Books;
                }
                else if (free.Count > 0)
                {
                    double x = hall.Average(c => c.X), y = hall.Average(c => c.Y);
                    var middle = free.MinBy(c => Math.Abs(c.X - x) + Math.Abs(c.Y - y))!;
                    pieces[(middle.X, middle.Y)] = kind;
                }
            }

            // On most of the raised places somebody has made himself comfortable, in a corner
            foreach (var place in map.Where(c => c.Level > c.Floor && c.Type == CellType.Path && c.Stairs == null).GroupBy(c => c.Floor))
            {
                var corners = (from c in place from piece in Couches where WhyNot(map, c.X, c.Y, piece) == null orderby c.Y, c.X, piece select (c.X, c.Y, piece)).ToList();
                int dice = place.Sum(c => c.X * 31 + c.Y * 17); // the same every time
                if (corners.Count > 0 && dice % 4 != 0)
                    pieces[(corners[dice % corners.Count].X, corners[dice % corners.Count].Y)] = corners[dice % corners.Count].piece;
            }
            return (pieces, cells);
        }

        /// <summary>
        /// The pieces the map asks for. A hall is what it has in it: with an altar a stone chamber, else like its first piece, or just free.
        /// </summary>
        private static (Dictionary<(int x, int y), Furniture>, Dictionary<(int x, int y), Furniture>) ByHand(List<Cell> map)
        {
            var pieces = map.Where(c => c.Type == CellType.Path && (c.Furniture.Blocks() || c.Furniture.CouchSide() != null)).ToDictionary(c => (c.X, c.Y), c => c.Furniture!.Value);
            var levels = map.Where(c => c.Type != CellType.Wall && c.Stairs == null).ToDictionary(c => (c.X, c.Y), c => c.Level);
            var left = levels.Where(c => Around(c.Key).All(at => levels.TryGetValue(at, out int level) && level == c.Value)).SelectMany(c => Around(c.Key)).ToHashSet();
            var cells = new Dictionary<(int x, int y), Furniture>();
            while (left.Count > 0)
            {
                var hall = new List<(int x, int y)> { left.First() };
                left.Remove(hall[0]);
                for (int i = 0; i < hall.Count; i++)
                    hall.AddRange(Around(hall[i]).Where(at => levels.TryGetValue(at, out int level) && level == levels[hall[i]] && left.Remove(at)).ToList());
                var inside = hall.Where(c => pieces.TryGetValue(c, out var piece) && ((Furniture?)piece).Blocks()).OrderBy(c => c.y).ThenBy(c => c.x).Select(c => pieces[c]).ToList();
                var kind = inside.Contains(Furniture.Altar) ? Furniture.Altar : inside.Count > 0 ? inside[0] : Furniture.None;
                foreach (var cell in hall)
                    cells[cell] = kind;
            }
            return (pieces, cells);
        }

        /// <summary>
        /// Why a piece cannot stand there, or null if it can.
        /// </summary>
        public static string? WhyNot(List<Cell> map, int x, int y, Furniture piece)
        {
            var cells = map.ToDictionary(c => (c.X, c.Y));
            bool Open((int x, int y) at) => cells.TryGetValue(at, out var cell) && cell.Type != CellType.Wall;
            var here = cells[(x, y)];
            bool Flat((int x, int y) at) => Open(at) && cells[at].Stairs == null && (here.Type == CellType.Wall || cells[at].Level == here.Level); // a wall gets the level it needs
            if (((Furniture?)piece).WardrobeSide() is { } side)
                return Open((x + side.dx, y + side.dy)) ? "A wardrobe needs a wall on its side. Choose another side." : null;
            if (((Furniture?)piece).CouchSide() is { } back)
            {
                // Only a corner: whoever comes by walks past it
                bool corner = (from dx in new[] { -1, 1 } from dy in new[] { -1, 1 }
                               where Flat((x + dx, y)) && Flat((x, y + dy)) && Flat((x + dx, y + dy)) && !here.Joins((x - dx, y), cells) && !here.Joins((x, y - dy), cells) select 0).Any();
                return !Open((x + back.dx, y + back.dy)) && corner ? null : "A couch stands in the corner of a room, against a wall.";
            }
            if (!((Furniture?)piece).Blocks())
                return null;
            var around = Around((x, y)).Where(c => c != (x, y)).ToList();
            return !around.All(Flat) ? "This needs free floor all around it: a room of at least 3 x 3 cells."
                : around.Any(c => cells[c].Furniture.Blocks()) ? "Too close to the next piece: leave one cell free between them." : null;
        }

        private static int Apart((int x, int y) a, (int x, int y) b) => Math.Max(Math.Abs(a.x - b.x), Math.Abs(a.y - b.y));

        private static IEnumerable<(int x, int y)> Around((int x, int y) cell) =>
            from dy in new[] { -1, 0, 1 } from dx in new[] { -1, 0, 1 } select (cell.x + dx, cell.y + dy);
    }
}
