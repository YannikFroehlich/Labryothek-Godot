using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public class KeptRunTests
    {
        private static Plan Maze(MapCode code)
        {
            var random = new Random(code.Seed);
            var plan = code.Tower ? PlanGenerator.GenerateTower(3, 20, 1, random) : PlanGenerator.Generate(36, random, null, 2);
            plan.Dress(code);
            return plan;
        }

        [TestMethod]
        public void AMazeStandsAsItWasLeft()
        {
            int moved = 0, solved = 0;
            foreach (var code in Enumerable.Range(1, 12).Select(i => new MapCode(i % 4 == 0, 1, i * 7)))
            {
                var plan = Maze(code);
                var random = new Random(code.Seed);
                int pulled = plan.Riddle == null ? 0 : code.Seed % 4;
                for (int i = 0; i < pulled; i++)
                    plan.Riddle!.Pull(plan.Riddle.Books[i].Sign);
                if (plan.Riddle?.Solved == true)
                {
                    plan.OpenSecret();
                    solved++;
                }
                for (int i = 0; i < 40; i++)
                    if (plan.MoveShelf(plan.Shelves.Keys.OrderBy(_ => random.Next()).First(), random.Next(plan.Corridors.Count)))
                        moved++;
                plan.Doors[0].Open = true;
                var left = new KeptRun
                {
                    Code = $"{code}", Keys = new[] { plan.Doors[0].Color!.Value }, Doors = new[] { 0 }, Shelves = plan.Shelves.Keys.ToList(), Pulled = pulled, Homewards = true,
                    At = plan.Start, Yaw = 1.5, Lighters = new[] { plan.Goal }, Run = new Run { Seconds = 83.25, Caught = 2, Ghosts = Haunting.Nightmare }
                };
                var read = KeptRun.Read(left.ToJson());
                Assert.IsNotNull(read, $"{code}");
                Assert.AreEqual(left.Run, read.Run);
                Assert.IsTrue(read.At == plan.Start && read.Yaw == 1.5 && read.Page == null && read.Lighters.Single() == plan.Goal && read.Maze == code, $"{code}");

                var again = Maze(code);
                read.ApplyTo(again);
                CollectionAssert.AreEquivalent(plan.Shelves.Keys, again.Shelves.Keys, $"{code}");
                Assert.IsTrue(again.Doors.Select(d => d.Open).SequenceEqual(plan.Doors.Select(d => d.Open)), $"{code}: doors");
                Assert.AreEqual(plan.Riddle?.Pulled, again.Riddle?.Pulled);
                Assert.AreEqual(plan.Secret == null, again.Secret == null);
                Assert.AreEqual(again.Start, again.Target);
            }
            Assert.IsTrue(moved > 20 && solved > 0, $"{moved} moves, {solved} riddles: nothing was tried");
        }

        [TestMethod]
        public void NothingToGoOnWithIsNoError()
        {
            string good = new KeptRun { Code = $"{new MapCode(false, 1, 3)}" }.ToJson();
            Assert.IsNotNull(KeptRun.Read(good));
            foreach (string? bad in new[] { null, "", "{", "[]", "null", "{}", "{\"Code\":\"0000-0000\"}", good.Replace("\"Doors\":[]", "\"Doors\":null"), good.Replace("\"Chapter\":-1", "\"Chapter\":77") })
                Assert.IsNull(KeptRun.Read(bad), bad);
            var plan = Maze(new MapCode(false, 1, 3)); // edited by hand
            new KeptRun { Doors = new[] { -1, 99, 0 }, Shelves = new[] { -5, 9999 }, Pulled = 50 }.ApplyTo(plan);
            Assert.IsTrue(plan.Doors.All(d => !d.Open), "a door without its key");
        }

        [TestMethod]
        public void TheGhostGoesOnFarFromThePlayer()
        {
            var plan = Maze(new MapCode(false, 1, 5));
            var map = new List<Cell>();
            for (int column = 0; column <= plan.Wide; column++)
                for (int row = 0; row <= plan.Deep; row++)
                {
                    bool At(Spot spot) => ((int)spot.X, (int)spot.Z) == (column, row);
                    bool rim = column == 0 || row == 0 || column >= (int)plan.Wide || row >= (int)plan.Deep;
                    map.Add(new Cell { X = column, Y = row, Type = At(plan.Start) ? CellType.Start : At(plan.Goal) ? CellType.End : !rim && plan.Distance(column + 0.5, row + 0.5) < 0.5 ? CellType.Path : CellType.Wall });
                }
            var ghost = Ghost.Create(new GameLogic(map), plan, new Random(1));
            var near = new Spot(ghost.X, ghost.Z);
            for (int i = 0; i < 20; i++)
            {
                ghost.Reset(near);
                Assert.IsTrue((new Spot(ghost.X, ghost.Z) - near).Length > 7, $"{ghost.X} {ghost.Z} beside {near}");
            }
        }
    }
}
