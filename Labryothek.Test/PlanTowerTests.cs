using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public class PlanTowerTests
    {
        public static IEnumerable<object[]> Towers => from kind in new[] { (3, 20, 1), (4, 22, 2), (4, 24, 3) } from seed in Enumerable.Range(1, 6) select new object[] { kind.Item1, kind.Item2, kind.Item3, seed };

        public TestContext TestContext { get; set; } = null!;

        [TestMethod]
        [DynamicData(nameof(Towers))]
        public void EveryFloorCanBeReachedByItsStairs(int floors, int size, int keys, int seed)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var plan = PlanGenerator.GenerateTower(floors, size, keys, new Random(seed));
            TestContext.WriteLine($"{plan.Wide} x {plan.Deep}, {plan.Rooms.Count} rooms, {plan.Corridors.Count} corridors, {watch.ElapsedMilliseconds} ms");
            Assert.AreEqual(floors, plan.Storeys.Count);
            Assert.AreEqual(floors - 1, plan.Flights.Count);
            Assert.AreEqual(keys, plan.Keys.Count);
            Assert.AreEqual(keys, plan.Doors.Count);
            Assert.IsTrue(plan.Wardrobes.Count >= 2 && plan.Shelves.Count >= 1);
            Assert.AreEqual(0, plan.LevelAt(plan.Start.X, plan.Start.Z), "the start lies at the bottom");
            Assert.AreEqual(floors - 1, plan.LevelAt(plan.Goal.X, plan.Goal.Z), "the goal lies at the top");
            foreach (var storey in plan.Storeys)
                Assert.IsTrue(plan.Rooms.Count(r => plan.LevelAt(r.Middle.X, r.Middle.Z) == storey.Level) >= 2, $"hardly a room on floor {storey.Level}");

            // All keys can be fetched one after the other, and then the way leads up every flight of stairs
            var held = new HashSet<KeyColor>();
            for (var way = plan.WayOn(plan.Start, held.Contains); (way[^1] - plan.Goal).Length > 1; way = plan.WayOn(plan.Start, held.Contains))
            {
                var key = plan.Keys.Single(k => !held.Contains(k.Color) && (k.At - way[^1]).Length < 0.1);
                held.Add(key.Color);
                foreach (var door in plan.Doors.Where(d => d.Color == key.Color))
                    door.Open = true;
            }
            Assert.AreEqual(keys, held.Count, "a door that is on no way");
            double last = 0;
            foreach (var at in plan.WayOn(plan.Start, held.Contains))
            {
                double high = plan.FloorAt(at.X, at.Z);
                Assert.IsTrue(high >= last - 0.2 && high - last < 0.25, $"a step from {last:0.00} to {high:0.00} at {at}");
                last = high;
            }
            Assert.AreEqual((floors - 1) * Cell.LevelHeight, last, 0.01);
        }

        [TestMethod]
        [DynamicData(nameof(Towers))]
        public void StairsLieBetweenTwoStraightWallsAndAreFree(int floors, int size, int keys, int seed)
        {
            var plan = PlanGenerator.GenerateTower(floors, size, keys, new Random(seed + 100));
            foreach (var flight in plan.Flights)
            {
                Spot way = flight.Way, aside = new(-way.Z, way.X);
                for (double along = -Flight.Long / 2; along <= Flight.Long / 2; along += 0.1)
                {
                    var at = flight.At + way * along;
                    Assert.AreEqual(-flight.Wide, plan.Distance(at.X, at.Z), Plan.Step / 2, $"something in the way at {at}");
                    foreach (int side in new[] { -1, 1 })
                        Assert.IsTrue(plan.Bare(at.X + aside.X * side * (flight.Wide + 0.1), at.Z + aside.Z * side * (flight.Wide + 0.1)) > 0, $"no wall beside the stairs at {at}");
                }
                Assert.IsTrue(plan.Wardrobes.Concat(plan.Doors).Concat(plan.Shelves.Values).Concat(plan.Things.Select(t => t.Block ?? new Block { At = t.At })).All(b => !flight.Has(b.At, 0.3)));
                Assert.IsTrue(plan.Nooks.All(n => !flight.Has(n.Wall, 0.1)));
            }
            // Nobody walks from floor to floor but on the stairs
            for (double x = 0; x < plan.Wide; x += 0.25)
                for (double z = 0; z < plan.Deep; z += 0.25)
                    if (plan.Bare(x, z) < 0 && plan.Storeys.All(s => x < s.Corner.X || z < s.Corner.Z || x > s.Corner.X + s.Size || z > s.Corner.Z + s.Size))
                        Assert.IsNotNull(plan.FlightAt(x, z), $"a way through the gap at {x} {z}");
        }

        [TestMethod]
        public void TheGhostClimbsStairs()
        {
            var plan = PlanGenerator.GenerateTower(3, 20, 1, new Random(4));
            var map = new List<Cell> { new() { X = 1, Y = 1, Type = CellType.Start }, new() { X = 2, Y = 1, Type = CellType.End } };
            map.AddRange(Enumerable.Range(0, 16).Select(i => (x: i % 4, y: i / 4)).Where(c => c.y != 1 || c.x is 0 or 3).Select(c => new Cell { X = c.x, Y = c.y, Type = CellType.Wall }));
            var ghost = Ghost.Create(new GameLogic(map), plan, new Random(1));
            plan.Doors.ForEach(d => d.Open = true); // locked ones stop it
            var levels = new HashSet<int>();
            for (int i = 0; i < 60 * 900; i++)
            {
                double before = ghost.Y;
                ghost.Update(1 / 60.0, -50, -50, false);
                Assert.IsTrue(Math.Abs(ghost.Y - before) < 0.1, "it jumps from floor to floor");
                levels.Add(plan.LevelAt(ghost.X, ghost.Z));
            }
            Assert.AreEqual(3, levels.Count);
        }
    }
}
