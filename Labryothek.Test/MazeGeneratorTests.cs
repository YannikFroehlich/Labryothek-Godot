using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public sealed class MazeGeneratorTests
    {
        [TestMethod]
        [DataRow(11)]
        [DataRow(21)]
        [DataRow(31)]
        public void Generate_GivesPlayableMap(int size)
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var map = MazeGenerator.Generate(size, new Random(seed));

                Assert.AreEqual(size * size, map.Count);
                Assert.AreEqual(1, map.Count(c => c.Type == CellType.Start));
                Assert.AreEqual(1, map.Count(c => c.Type == CellType.End));
                Assert.IsTrue(map.Where(c => c.X == 0 || c.Y == 0 || c.X == size - 1 || c.Y == size - 1)
                                 .All(c => c.Type == CellType.Wall), "outer wall must be closed");
                Assert.IsTrue(GameLogic.AllStartsReachGoal(map));
                _ = new GameLogic(map); // the game's own validation accepts it
            }
        }

        [TestMethod]
        public void Generate_EvenSizeBecomesOdd_AndSeedsDiffer()
        {
            Assert.AreEqual(11 * 11, MazeGenerator.Generate(12, new Random(1)).Count);

            string Layout(int seed) => string.Concat(MazeGenerator.Generate(21, new Random(seed)).Select(c => (int)c.Type));
            Assert.AreNotEqual(Layout(1), Layout(2));
            Assert.AreEqual(Layout(3), Layout(3));
        }

        [TestMethod]
        public void Generate_LoopsOpenExtraWalls()
        {
            int Open(double loops) => MazeGenerator.Generate(21, new Random(5), loops).Count(c => c.Type != CellType.Wall);

            Assert.AreEqual(2 * 10 * 10 - 1, Open(0)); // perfect maze: 100 corridor cells joined by 99 openings
            Assert.IsTrue(Open(0.3) > Open(0));
            Assert.IsTrue(GameLogic.AllStartsReachGoal(MazeGenerator.Generate(21, new Random(5), 0.3)));
        }

        [TestMethod]
        [DataRow(11, 1)]
        [DataRow(21, 2)]
        [DataRow(31, 3)]
        public void Generate_Locks_KeysAreNeededInTurn(int size, int locks)
        {
            int complete = 0;
            for (int seed = 0; seed < 20; seed++)
            {
                var map = MazeGenerator.Generate(size, new Random(seed), locks: locks);
                var goal = map.Single(c => c.Type == CellType.End);
                var intoGoal = map.Where(c => Math.Abs(c.X - goal.X) + Math.Abs(c.Y - goal.Y) == 1 && c.Type != CellType.Wall).ToList();
                var keys = map.Where(c => c.Type == CellType.Key).Select(c => c.KeyColor).OrderBy(c => c).ToList();

                // One key per colour, starting with gold; the generator may stop early when there is no room
                Assert.IsTrue(keys.Count >= 1 && keys.Count <= locks);
                CollectionAssert.AreEqual(Enumerable.Range(0, keys.Count).Select(i => (KeyColor)i).ToList(), keys);
                Assert.IsTrue(keys.All(color => map.Any(c => c.Type == CellType.Door && c.KeyColor == color)), "every key has its doors");
                Assert.IsTrue(intoGoal.Count > 0 && intoGoal.All(c => c.Type == CellType.Door && c.KeyColor == KeyColor.Gold),
                              "every way into the goal is a gold door");
                Assert.IsTrue(GameLogic.AllStartsReachGoal(map));

                var hint = new GameLogic(map).GetPathToGoal()!;
                Assert.AreEqual(CellType.Key, hint[^1].Type, "the hint fetches a key first");
                Assert.AreEqual(keys[^1], hint[^1].KeyColor, "the last colour locks all the others");
                if (keys.Count == locks)
                    complete++;
            }
            Assert.IsTrue(complete >= 15, $"only {complete} of 20 mazes got all {locks} locks");
        }

        [TestMethod]
        [DataRow(11, 1, 1)]
        [DataRow(21, 2, 3)]
        [DataRow(31, 3, 6)]
        public void Generate_Halls_AreFurnishedAndKeepAllWays(int size, int locks, int halls)
        {
            Assert.AreEqual(halls, MazeGenerator.HallsFor(size));
            int found = 0;
            for (int seed = 0; seed < 30; seed++)
            {
                var map = MazeGenerator.Generate(size, new Random(seed), locks: locks, halls: halls);
                var game = new GameLogic(map, furnished: true);
                found += game.Furniture.Count;
                Assert.IsTrue(game.HallCells.Count >= 9 * game.Furniture.Count, "one piece per hall");
                Assert.IsTrue(map.Where(c => game.HallCells.ContainsKey((c.X, c.Y))).All(c => c.Type == CellType.Path), "goal, keys and doors are elsewhere");
                Assert.IsTrue(map.Any(c => c.Type == CellType.Door));
                Assert.IsNotNull(game.GetPathToGoal());

                // Everything can still be reached around the furniture
                var floor = map.Where(game.IsFloor).Select(c => (c.X, c.Y)).ToHashSet();
                var open = new Queue<(int X, int Y)>(new[] { floor.First() });
                floor.Remove(open.Peek());
                while (open.TryDequeue(out var c))
                    foreach (var n in new[] { (c.X + 1, c.Y), (c.X - 1, c.Y), (c.X, c.Y + 1), (c.X, c.Y - 1) })
                        if (floor.Remove(n))
                            open.Enqueue(n);
                Assert.AreEqual(0, floor.Count, "cut off");
            }
            Assert.IsTrue(found >= 30 * halls * 0.9, $"only {found} pieces of furniture in 30 mazes");
        }

        [TestMethod]
        public void Generate_RejectsUnusableSizes()
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => MazeGenerator.Generate(4));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => MazeGenerator.Generate(64));
        }
    }
}
