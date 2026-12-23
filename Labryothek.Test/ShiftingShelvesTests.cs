using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public class ShiftingShelvesTests
    {
        private static readonly (int dx, int dy)[] Directions = { (0, -1), (1, 0), (0, 1), (-1, 0) };

        /// <summary>
        /// Everything within reach of the start without passing a door, and those doors.
        /// </summary>
        private static HashSet<Cell> Reached(GameLogic game, Cell start)
        {
            var cells = game.Map.ToDictionary(c => (c.X, c.Y));
            var reached = new HashSet<Cell> { start };
            var queue = new Queue<Cell>(reached);
            while (queue.TryDequeue(out var cell))
                foreach (var (dx, dy) in Directions)
                    if (cell.Type != CellType.Door && cells.TryGetValue((cell.X + dx, cell.Y + dy), out var next) && cell.Joins(next) && game.IsFloor(next) && reached.Add(next))
                        queue.Enqueue(next);
            return reached;
        }

        [TestMethod]
        public void HoweverOftenTheyMove_NothingIsCutOffAndNoDoorIsPassed()
        {
            foreach (int seed in Enumerable.Range(1, 8))
            {
                var random = new Random(seed);
                var map = seed % 4 == 0 ? Tower.Generate(3, 4, 1, random) : MazeGenerator.Generate(21, random, locks: 2, halls: 1);
                var game = new GameLogic(map, furnished: true);
                var start = map.First(c => c.Type == CellType.Start);
                var shelves = new ShiftingShelves(game, 4, random);
                Assert.AreEqual(4, shelves.Standing.Count, $"seed {seed}");
                var special = map.Where(c => c.Type is not (CellType.Path or CellType.Wall)).ToHashSet();
                var before = Reached(game, start);
                int moved = 0;
                for (int i = 0; i < 300; i++)
                {
                    var places = map.Where(shelves.Fits).ToList();
                    var (from, to) = (shelves.Standing[random.Next(4)], places[random.Next(places.Count)]);
                    if (!shelves.Move(from, to))
                        continue;
                    moved++;
                    Assert.IsTrue(from.Type == CellType.Path && to.Type == CellType.Wall && shelves.Standing.Contains(to));
                    Assert.IsTrue(GameLogic.AllStartsReachGoal(map), $"seed {seed}");
                    var now = Reached(game, start);
                    Assert.IsTrue(special.Where(before.Contains).ToHashSet().SetEquals(special.Where(now.Contains)), $"seed {seed}: keys or doors");
                    Assert.IsTrue(before.All(c => now.Contains(c) || c.Type == CellType.Wall || shelves.Standing.Contains(c)), $"seed {seed}: cut off");
                }
                Assert.IsTrue(moved > 10, $"seed {seed}: {moved} moves");
            }
        }
    }
}
