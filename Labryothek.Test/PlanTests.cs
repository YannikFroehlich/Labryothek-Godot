using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public class PlanTests
    {
        [TestMethod]
        public void EveryPlaceOfEveryStyleCanBeReached()
        {
            foreach (string style in PlanGenerator.Styles)
                foreach (int size in new[] { 26, 36, 46 })
                    for (int seed = 1; seed <= 4; seed++)
                    {
                        var plan = PlanGenerator.Generate(size, new Random(seed), style);
                        string which = $"{style} {size} seed {seed}";
                        Assert.IsTrue(plan.Rooms.Count >= 3, $"{which}: {plan.Rooms.Count} rooms");
                        Assert.IsTrue((plan.Goal - plan.Start).Length > 4, $"{which}: goal beside the start");
                        var way = plan.Way(plan.Start, plan.Goal);
                        Assert.IsTrue(way.Count > 0 && way.All(s => plan.Distance(s.X, s.Z) < -0.25), $"{which}: the way goes through a wall");
                        var reached = Reached(plan);
                        foreach (var place in plan.Rooms.Select(r => r.Middle).Concat(plan.Crossings))
                            Assert.IsTrue(reached.Any(s => (s - place).Length < 0.4), $"{which}: no way to {place}");
                    }
        }

        /// <summary>
        /// Everywhere somebody as wide as the player gets from the start.
        /// </summary>
        private static List<Spot> Reached(Plan plan)
        {
            const double mesh = 0.25;
            var start = ((int)Math.Round(plan.Start.X / mesh), (int)Math.Round(plan.Start.Z / mesh));
            var open = new Queue<(int c, int r)>(new[] { start });
            var seen = new HashSet<(int c, int r)>(open);
            while (open.TryDequeue(out var at))
                foreach (var next in new[] { (at.c + 1, at.r), (at.c - 1, at.r), (at.c, at.r + 1), (at.c, at.r - 1) })
                    if (plan.Distance(next.Item1 * mesh, next.Item2 * mesh) < -0.3 && seen.Add(next))
                        open.Enqueue(next);
            return seen.Select(s => new Spot(s.c * mesh, s.r * mesh)).ToList();
        }

        [TestMethod]
        public void WallsAreClosedAndStandWhereThePlanSaysSo()
        {
            var plan = PlanGenerator.Generate(36, new Random(5), "snail");
            foreach (var wall in plan.Walls)
                for (int i = 0; i < wall.Count; i++)
                {
                    Spot a = wall[i], b = wall[(i + 1) % wall.Count], middle = (a + b) * 0.5;
                    Assert.IsTrue((b - a).Length < 1.4, "a piece too long for a bookcase");
                    Assert.AreEqual(0, plan.Distance(middle.X, middle.Z), 0.09);
                }
            Assert.IsFalse(plan.Clear(plan.Start, plan.Goal));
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
