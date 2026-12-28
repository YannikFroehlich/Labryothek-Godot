using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public class PlanTests
    {
        [TestMethod]
        public void ARoomMayHaveNoFreeWall() => Assert.IsTrue(PlanGenerator.Generate(46, new Random(6), "warren", 3).Rooms.Count >= 3); // it used to throw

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

        [TestMethod]
        public void WhatASearchRemembersIsForgottenWhenSomethingMoves()
        {
            foreach (int seed in new[] { 3, 4 })
            {
                var plan = PlanGenerator.Generate(40, new Random(seed), PlanGenerator.Styles[seed], 3);
                var random = new Random(seed);
                for (int i = 0; i < 24; i++)
                {
                    if (i % 3 == 2)
                        plan.MoveShelf(plan.Shelves.Keys.First(), random.Next(plan.Corridors.Count));
                    if (i % 8 == 7)
                        plan.Doors[i / 8].Open = true;
                    bool Held(KeyColor color) => plan.Doors.Any(d => d.Color == color && d.Open);
                    bool Through(Block block) => block.Color is { } color && Held(color);
                    Spot from = plan.Place(random.Next(plan.Places)), to = plan.Place(random.Next(plan.Places));
                    CollectionAssert.AreEqual(plan.Way(from, to), plan.WayOfGhost(from, to), $"seed {seed}, {i}: the ghost's way");
                    var fresh = plan.Way(from, plan.Goal, Through);
                    if (fresh.Count == 0)
                        fresh = plan.Keys.Where(k => !Held(k.Color)).Select(k => plan.Way(from, k.At, Through)).Where(w => w.Count > 0).MinBy(w => w.Count) ?? fresh;
                    CollectionAssert.AreEqual(fresh, plan.WayOn(from, Held), $"seed {seed}, {i}: the player's way");
                }
            }
        }

        [TestMethod]
        [DynamicData(nameof(StylesAndSizes))]
        public void NothingStandsInAnythingElse(string style, int size)
        {
            for (int seed = 11; seed <= 12; seed++)
            {
                var plan = PlanGenerator.Generate(size, new Random(seed), style, size / 10 - 1);
                string which = $"{style} {size} seed {seed}";
                for (int i = 0; i < 12; i++)
                    plan.MoveShelf(plan.Shelves.Keys.First(), (seed * 31 + i * 17) % plan.Corridors.Count);
                var things = plan.Things.Where(t => t.Block != null).ToList();
                TestContext.WriteLine($"{which}: {plan.Arches.Count} arches, {string.Join(", ", things.GroupBy(t => t.Kind).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}"))}");
                static IEnumerable<Spot> Rim(Block b) => from a in new[] { -1, -0.5, 0, 0.5, 1 } from c in new[] { -1, 0, 1 } select b.At + b.Way * (c * b.Deep) + new Spot(-b.Way.Z, b.Way.X) * (a * b.Wide);
                foreach (var thing in things)
                {
                    foreach (var (what, block) in things.Where(o => o != thing).Select(o => (o.Kind, Block: o.Block!)).Concat(plan.Pillars.Select(p => (Kind: "pillar", Block: p))).Concat(plan.Shelves.Values.Select(s => (Kind: "bookcase", Block: s))).Concat(plan.Doors.Select(d => (Kind: "door", Block: d))).Concat(plan.Wardrobes.Select(w => (Kind: "wardrobe", Block: w))))
                        Assert.IsTrue(Rim(thing.Block!).All(p => block.Distance(p) > -0.015), $"{which}: {thing.Kind} in a {what} at {thing.At}");
                    Assert.IsTrue(Rim(thing.Block!).All(p => plan.Bare(p.X, p.Z) < 0.02), $"{which}: {thing.Kind} in a wall at {thing.At}");
                }
                foreach (var plant in things)
                    Assert.IsFalse(things.Any(o => o != plant && Plan.Hides(plant, o)), $"{which}: the {plant.Kind} at {plant.At} hides something");
                foreach (var table in things.Where(t => t.Kind == "roundtable"))
                    Assert.IsTrue(Enumerable.Range(0, 4).Select(i => table.Turn + i * Math.PI / 2).Count(a => new[] { 0.74, 0.82, 0.9, 1 }.Any(far => plan.Distance(table.At.X + Math.Cos(a) * far, table.At.Z + Math.Sin(a) * far) < -0.3)) >= 2, $"{which}: nobody gets under the table at {table.At}");
                foreach (var wardrobe in plan.Wardrobes)
                    Assert.IsTrue(wardrobe.At + wardrobe.Way * 0.51 is var front && plan.Distance(front.X, front.Z) < -0.28, $"{which}: no room before the wardrobe at {wardrobe.At}, {plan.Distance(front.X, front.Z):0.00}");
                foreach (var nook in plan.Nooks)
                    Assert.IsTrue(plan.Pillars.All(p => p.Distance(nook.Wall) > 0.3), $"{which}: a pillar before a nook");
                foreach (var room in plan.Rooms)
                    Assert.IsTrue(things.Where(t => room.Distance(t.At) < 0 && (t.Kind is "palm" or "fern" or "bigleaf" or "shrub" or "snakeplant" or "ficus" or "ivystand" or "lily" or "dragontree" or "withered")).GroupBy(t => t.Kind).All(g => g.Count() <= 4), $"{which}: too many of one plant");
            }
        }

        public TestContext TestContext { get; set; } = null!;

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
        public void LockedDoorsAndWallsStopTheGhost()
        {
            var plan = PlanGenerator.Generate(26, new Random(2), "star", 1); // with enough room for it on the player's side
            var map = new List<Cell> { new() { X = 1, Y = 1, Type = CellType.Start }, new() { X = 2, Y = 1, Type = CellType.End } };
            map.AddRange(Enumerable.Range(0, 16).Select(i => (x: i % 4, y: i / 4)).Where(c => c.y != 1 || c.x is 0 or 3).Select(c => new Cell { X = c.x, Y = c.y, Type = CellType.Wall }));
            var game = new GameLogic(map);
            var ghost = Ghost.Create(game, plan, new Random(1));
            Assert.IsTrue((ghost.HomeSpot - plan.Start).Length > 5);
            for (int i = 0; i < 20000; i++) // more than five minutes
            {
                ghost.Update(1 / 60.0, -50, -50, false);
                Assert.IsTrue(plan.Distance(ghost.X, ghost.Z) < -0.15, $"in a wall or door at {ghost.X:0.0} {ghost.Z:0.0}: {plan.Distance(ghost.X, ghost.Z):0.00}");
                if (i % 60 == 0)
                    Assert.IsTrue(plan.Way(plan.Start, new(ghost.X, ghost.Z)).Count > 0, "on the other side of a locked door");
            }
            Assert.IsTrue(ghost.Hear(ghost.X + 0.5, ghost.Z, 5));

            // It catches whoever stands in the open, wherever that is
            var victim = plan.Keys[0].At;
            bool caught = false;
            for (int i = 0; i < 60 * 600 && !caught; i++)
                caught = ghost.Update(1 / 60.0, victim.X, victim.Z, false);
            Assert.IsTrue(caught, "never caught anybody");

            for (int seed = 0; seed < 40; seed++)
                Assert.IsTrue(plan.Way(plan.Start, Ghost.Create(game, plan, new Random(seed)).HomeSpot).Count > 0, "starts behind a locked door");

            var door = plan.Doors[0];
            Assert.IsFalse(plan.Clear(door.At - door.Way, door.At + door.Way));
            door.Open = true;
            Assert.IsTrue(plan.Clear(door.At - door.Way * 0.5, door.At + door.Way * 0.5));
        }

        /// <summary>
        /// Somebody walks straight to the key, and is caught again and again. In these mazes the start lies in a small part before a locked door:
        /// the ghost was in there with them and had them after one second, every time.
        /// </summary>
        [TestMethod]
        [DataRow(60)]
        [DataRow(84)]
        [DataRow(96)]
        [DataRow(148)]
        public void NobodyIsCaughtRightAtTheStart(int seed)
        {
            var plan = PlanGenerator.Generate(26, new Random(seed), keys: 1);
            var ghost = Ghost.Create(StoryTests.Any(), plan, new Random(seed));
            var way = plan.WayOn(plan.Start, _ => false);
            for (int life = 1; life <= 20; life++, ghost.Reset())
                for (int i = 0; i < 100; i++) // five seconds
                {
                    var at = way[Math.Min(way.Count - 1, i / 2)]; // there is one every fifth of a cell
                    if (i % 6 == 0)
                        ghost.Hear(at.X, at.Z, Ghost.WalkNoise);
                    Assert.IsFalse(ghost.Update(0.05, at.X, at.Z, false), $"caught after {i * 0.05:0.0} s in life {life}");
                }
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
