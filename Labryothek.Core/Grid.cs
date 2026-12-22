namespace Labryothek.Core
{
    public class Grid
    {
        List<Cell> cells = new List<Cell>();
        private int size;

        public List<Cell> Cells => cells;

        public Grid(int size)
        {
            this.size = size;
            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    cells.Add(new Cell() { X = x, Y = y, Type = CellType.Wall });
                }
            }
        }
    }
}
