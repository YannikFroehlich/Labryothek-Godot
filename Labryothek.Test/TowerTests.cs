using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public sealed class TowerTests
    {
        [TestMethod]
        [DataRow(3, 3, 1)]
        [DataRow(4, 3, 2)]
        [DataRow(4, 4, 3)]
        [DataRow(4, 5, 3)]
        [DataRow(4, 8, 0)]
        public void Generate_GivesPlayableTower(int floors, int deep, int locks)
        {
            for (int seed = 0; seed < 40; seed++)
            {
                var map = Tower.Generate(floors, deep, locks, new Random(seed));
                var cells = map.ToDictionary(c => (c.X, c.Y));
                var game = new GameLogic(map, furnished: true); // reaches the goal with all its keys, or it throws
                Assert.AreEqual(floors, map.Single(c => c.Type == CellType.End).Level, "the goal is in the highest loft");
                Assert.AreEqual(locks, map.Count(c => c.Type == CellType.Door));
                CollectionAssert.AreEquivalent(map.Where(c => c.Type == CellType.Door).Select(c => (c.KeyColor, c.Floor)).ToList(),
                    map.Where(c => c.Type == CellType.Key).Select(c => (c.KeyColor, c.Floor)).ToList(), "each key on the floor of its door");

                // Everything open can be walked to, and only stairs lead up
                var seen = new HashSet<Cell> { map.Single(c => c.Type == CellType.Start) };
                var queue = new Queue<Cell>(seen);
                while (queue.TryDequeue(out var cell))
                    foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
                    {
                        var next = cells[(cell.X + dx, cell.Y + dy)];
                        if (!cell.Joins(next))
                            continue;
                        Assert.IsTrue(next.Joins(cell));
                        Assert.IsTrue(cell.Level == next.Level || cell.Stairs != null || next.Stairs != null);
                        double x = cell.X + 0.5 + dx * 0.5, z = cell.Y + 0.5 + dy * 0.5;
                        Assert.AreEqual(cell.FloorAt(x, z), next.FloorAt(x, z), 1e-9, "no step between two cells");
                        if (seen.Add(next))
                            queue.Enqueue(next);
                    }
                Assert.AreEqual(map.Count(c => c.Type != CellType.Wall), seen.Count);
                Assert.IsTrue(game.HallCells.Keys.All(c => cells[c].Stairs == null));
                Assert.IsTrue(game.Furniture.Keys.Count(c => cells[c].Top > 0) == 1 && game.Furniture.ContainsKey((map.Max(c => c.X) / 2, map.Max(c => c.Y) / 2)), "one table in the middle of the reading hall");
            }
        }

        [TestMethod]
        [DataRow(3, 3, 8)]
        [DataRow(4, 3, 6)]
        [DataRow(4, 4, 12)]
        [DataRow(4, 5, 12)]
        public void Floors_AreAllDifferent(int floors, int deep, int orders)
        {
            var towers = new HashSet<string>();
            for (int seed = 0; seed < 300; seed++)
            {
                var map = Tower.Generate(floors, deep, 1, new Random(seed));
                var halls = Halls.Find(map).cells;
                // How many raised cells it has and whether there is a room on its own level: different for each kind of floor
                var plans = Enumerable.Range(0, floors).Select(f => map.Where(c => c.Floor == f && c.Top == 0 && c.Type != CellType.Wall && c.Stairs == null).ToList())
                    .Select(cells => (cells.Count(c => c.Level > c.Floor), cells.Any(c => c.Level == c.Floor && halls.ContainsKey((c.X, c.Y))))).ToList();
                Assert.AreEqual(floors, plans.Distinct().Count(), $"seed {seed}: {string.Join(" ", plans)}");
                towers.Add(string.Join(" ", plans));
            }
            Assert.AreEqual(orders, towers.Count, "every order of the floors comes up");
        }

        [TestMethod]
        public void Couches_StandOnRaisedPlacesInNobodysWay()
        {
            int couches = 0, towers = 0;
            for (int seed = 0; seed < 100; seed++, towers++)
            {
                var map = Tower.Generate(4, 4, 2, new Random(seed));
                var game = new GameLogic(map, furnished: true);
                var cells = map.ToDictionary(c => (c.X, c.Y));
                foreach (var ((x, y), piece) in game.Furniture.Where(f => ((Furniture?)f.Value).CouchSide() != null))
                {
                    couches++;
                    var side = ((Furniture?)piece).CouchSide()!.Value;
                    Assert.IsTrue(cells[(x, y)].Level > cells[(x, y)].Floor && cells[(x + side.dx, y + side.dy)].Type == CellType.Wall);
                }
                // Around all the furniture one still gets everywhere
                var seen = new HashSet<Cell> { map.Single(c => c.Type == CellType.Start) };
                var queue = new Queue<Cell>(seen);
                while (queue.TryDequeue(out var cell))
                    foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
                        if (cells[(cell.X + dx, cell.Y + dy)] is var next && cell.Joins(next) && game.IsFloor(next) && seen.Add(next))
                            queue.Enqueue(next);
                Assert.AreEqual(map.Count(game.IsFloor), seen.Count, $"seed {seed}");
            }
            Assert.IsTrue(couches > towers / 2 && couches < 2 * towers, $"{couches} couches in {towers} towers: some, not everywhere");
        }

        [TestMethod]
        public void Doors_CutOffTheStairs()
        {
            var map = Tower.Generate(4, 4, 3, new Random(1));
            foreach (var door in map.Where(c => c.Type == CellType.Door).ToList())
            {
                foreach (var key in map.Where(c => c.Type == CellType.Key && c.KeyColor == door.KeyColor).ToList())
                    key.Type = CellType.Path;
                Assert.IsFalse(GameLogic.AllStartsReachGoal(map));
                door.Type = CellType.Path;
            }
            Assert.IsTrue(GameLogic.AllStartsReachGoal(map));
        }

        [TestMethod]
        public void Sight_GoesOverRailingsButNotThroughFloors()
        {
            var map = Tower.Generate(4, 3, 0, new Random(2));
            var cells = map.ToDictionary(c => (c.X, c.Y));
            var game = new GameLogic(map, furnished: true);
            Cell down = cells[(9, 9)], up = map.First(c => c.Level == 1 && c.Floor == 1 && Math.Abs(c.X - 9) == 3 && c.Y == 9 && c.Type != CellType.Wall);
            Assert.IsTrue(GameLogic.ClearLine(game, cells, (down.X + 0.5, 0.9, down.Y + 0.5), (up.X + 0.5, 2.9, up.Y + 0.5)));
            Assert.IsFalse(GameLogic.ClearLine(game, cells, (down.X + 0.5, 0.9, down.Y + 0.5), (up.X + 0.5, 0.9, up.Y + 0.5)), "below the floor");
            Assert.IsFalse(down.Joins(up));
        }

        [TestMethod]
        public void Ghost_ClimbsTheStairs()
        {
            var game = new GameLogic(Tower.Generate(4, 3, 0, new Random(3)), furnished: true);
            var ghost = Ghost.Create(game, new Random(3))!;
            var levels = new HashSet<int>();
            for (int i = 0; i < 40000; i++)
            {
                double before = ghost.Y;
                ghost.Update(0.05, -9, -9, false);
                Assert.IsTrue(Math.Abs(ghost.Y - before) < 0.2, "it never jumps to another level");
                levels.Add((int)(ghost.Y / 2));
            }
            Assert.IsTrue(levels.Count >= 4, $"it only was on {levels.Count} levels");
        }
    }
}
