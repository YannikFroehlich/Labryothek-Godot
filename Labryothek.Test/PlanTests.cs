using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public class PlanTests
    {
        public static IEnumerable<object[]> StylesAndSizes => from style in PlanGenerator.Styles from size in new[] { 46, 36, 26 } select new object[] { style, size };

        [TestMethod]
        [DynamicData(nameof(StylesAndSizes))] // each a test of its own, so they run side by side
        public void EveryPlaceOfEveryStyleCanBeReached(string style, int size)
        {
            for (int seed = 1; seed <= (size > 40 ? 2 : 4); seed++)
            {
                var plan = PlanGenerator.Generate(size, new Random(seed), style, size / 10 - 1);
                string which = $"{style} {size} seed {seed}";
                Assert.IsTrue(plan.Rooms.Count >= 3, $"{which}: {plan.Rooms.Count} rooms");
                Assert.IsTrue((plan.Goal - plan.Start).Length > 4, $"{which}: goal beside the start");
                Assert.AreEqual(size / 10 - 1, plan.Keys.Count, which);
                Assert.IsTrue(plan.Wardrobes.Count >= 2 && plan.Shelves.Count >= 1, $"{which}: {plan.Wardrobes.Count} wardrobes, {plan.Shelves.Count} shelves");
                for (int i = 0; i < 12; i++) // the bookcases move, and nothing may be cut off
                    plan.MoveShelf(plan.Shelves.Keys.First(), (seed * 31 + i * 17) % plan.Corridors.Count);
                var held = new HashSet<KeyColor>();
                while (true)
                {
                    var reached = Reached(plan);
                    bool At(Spot place) => Around(place).Any(reached.Contains); // a wardrobe may stand close to a crossing, a table in the middle of a room
                    if (held.Count == plan.Keys.Count)
                    {
                        foreach (var place in Enumerable.Range(0, plan.Places).Select(plan.Place).Concat(plan.Wardrobes.Select(w => w.At + w.Way * 0.6)))
                            Assert.IsTrue(At(place), $"{which}: no way to {place}");
                        break;
                    }
                    Assert.IsFalse(At(plan.Goal), $"{which}: the goal is not locked");
                    var way = plan.WayOn(plan.Start, held.Contains);
                    var next = plan.Keys.Where(k => !held.Contains(k.Color) && way.Count > 0 && (way[^1] - k.At).Length < 0.1).ToList();
                    Assert.IsTrue(next.Count == 1 && At(next[0].At), $"{which}: stuck with {held.Count} keys");
                    held.Add(next[0].Color);
                    foreach (var door in plan.Doors.Where(d => d.Color == next[0].Color))
                        door.Open = true;
                }
            }
        }

        /// <summary>
        /// Everywhere somebody as wide as the player gets from the start.
        /// </summary>
        private static HashSet<(int c, int r)> Reached(Plan plan)
        {
            var start = ((int)Math.Round(plan.Start.X / mesh), (int)Math.Round(plan.Start.Z / mesh));
            var open = new Queue<(int c, int r)>(new[] { start });
            var seen = new HashSet<(int c, int r)>(open);
            while (open.TryDequeue(out var at))
                foreach (var next in new[] { (at.c + 1, at.r), (at.c - 1, at.r), (at.c, at.r + 1), (at.c, at.r - 1) })
                    if (plan.Distance(next.Item1 * mesh, next.Item2 * mesh) < -0.3 && seen.Add(next))
                        open.Enqueue(next);
            return seen;
        }

        private const double mesh = 0.125;

        private static IEnumerable<(int, int)> Around(Spot place) =>
            from c in Enumerable.Range(-9, 19) from r in Enumerable.Range(-9, 19) select ((int)Math.Round(place.X / mesh) + c, (int)Math.Round(place.Z / mesh) + r);

        [TestMethod]
        public void WallsAreClosedAndStandWhereThePlanSaysSo()
        {
            var plan = PlanGenerator.Generate(36, new Random(5), "snail");
            foreach (var wall in plan.Walls)
                for (int i = 0; i < wall.Count; i++)
                {
                    Spot a = wall[i], b = wall[(i + 1) % wall.Count], middle = (a + b) * 0.5;
                    Assert.IsTrue((b - a).Length < 1.4, "a piece too long for a bookcase");
                    Assert.AreEqual(0, plan.Bare(middle.X, middle.Z), 0.09);
                }
            Assert.IsFalse(plan.Clear(plan.Start, plan.Goal));
        }

        [TestMethod]
        public void TheGhostGoesThroughDoorsButNeitherSeesThroughThemNorEntersWalls()
        {
            var plan = PlanGenerator.Generate(26, new Random(3), "star", 1);
            var map = new List<Cell> { new() { X = 1, Y = 1, Type = CellType.Start }, new() { X = 2, Y = 1, Type = CellType.End } };
            map.AddRange(Enumerable.Range(0, 16).Select(i => (x: i % 4, y: i / 4)).Where(c => c.y != 1 || c.x is 0 or 3).Select(c => new Cell { X = c.x, Y = c.y, Type = CellType.Wall }));
            var game = new GameLogic(map);
            var ghost = Ghost.Create(game, plan, new Random(1));
            Assert.IsTrue((ghost.HomeSpot - plan.Start).Length > 5);
            for (int i = 0; i < 20000; i++) // more than five minutes
            {
                ghost.Update(1 / 60.0, -50, -50, false);
                Assert.IsTrue(plan.Distance(ghost.X, ghost.Z, b => b.Color != null) < -0.15, $"in a wall at {ghost.X:0.0} {ghost.Z:0.0}: {plan.Distance(ghost.X, ghost.Z, b => b.Color != null):0.00}");
            }
            Assert.IsTrue(ghost.Hear(ghost.X + 0.5, ghost.Z, 5));

            // It catches whoever stands in the open, wherever that is
            var victim = plan.Keys[0].At;
            bool caught = false;
            for (int i = 0; i < 60 * 600 && !caught; i++)
                caught = ghost.Update(1 / 60.0, victim.X, victim.Z, false);
            Assert.IsTrue(caught, "never caught anybody");

            var door = plan.Doors[0];
            Assert.IsFalse(plan.Clear(door.At - door.Way, door.At + door.Way));
            door.Open = true;
            Assert.IsTrue(plan.Clear(door.At - door.Way * 0.5, door.At + door.Way * 0.5));
        }

        [TestMethod]
        public void TheSameSeedGivesTheSamePlan()
        {
            Plan a = PlanGenerator.Generate(26, new Random(9)), b = PlanGenerator.Generate(26, new Random(9));
            Assert.AreEqual(a.Style, b.Style);
            CollectionAssert.AreEqual(a.Walls.SelectMany(w => w).ToList(), b.Walls.SelectMany(w => w).ToList());
        }
    }
}
