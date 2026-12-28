using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public class StoryTests
    {
        public static readonly (int Size, int Keys)[] Sizes = { (26, 1), (36, 2), (46, 3) }; // as in the game

        private static Plan Make(MapCode code)
        {
            var random = new Random(code.Seed);
            var plan = code.Tower ? PlanGenerator.GenerateTower(4, 22, 2, random) : PlanGenerator.Generate(Sizes[code.Difficulty].Size, random, keys: Sizes[code.Difficulty].Keys);
            plan.Dress(code);
            return plan;
        }

        /// <summary>
        /// Follows the hint to the end, using every key and pulling every book it leads to.
        /// </summary>
        private static void Finish(Plan plan, string which)
        {
            var held = new HashSet<KeyColor>();
            var at = plan.Start;
            for (int steps = 0; steps < 12; steps++)
            {
                var way = plan.WayOn(at, held.Contains);
                Assert.IsTrue(way.Count > 0, $"{which}: stuck with {held.Count} keys, {plan.Riddle?.Pulled} books");
                at = way[^1];
                if ((at - plan.Goal).Length < 0.7)
                {
                    Assert.IsTrue(plan.Secret == null, $"{which}: a way round the riddle");
                    return;
                }
                if (plan.Keys.FirstOrDefault(k => !held.Contains(k.Color) && (k.At - at).Length < 0.1) is { At: not { X: 0 } } key)
                {
                    held.Add(key.Color);
                    plan.Doors.Where(d => d.Color == key.Color).ToList().ForEach(d => d.Open = true);
                }
                else
                {
                    var riddle = plan.Riddle!;
                    Assert.IsTrue(riddle.Pull(riddle.Books.First(b => (b.Nook.Front - at).Length < 0.7).Sign), which);
                    if (riddle.Solved)
                        plan.OpenSecret();
                }
            }
            Assert.Fail($"{which}: goes round in circles");
        }

        public static IEnumerable<object[]> Numbers => Enumerable.Range(0, Story.Chapters.Length).Select(i => new object[] { i });

        [TestMethod]
        [DynamicData(nameof(Numbers))]
        public void EveryChapterCanBeFinished(int number)
        {
            var chapter = Story.Chapters[number];
            var plan = Make(chapter.Code);
            Assert.AreEqual(number == 3, plan.Creaks.Count > 5);
            Assert.AreEqual(chapter.Code is { Tower: false, Difficulty: > 0 }, plan.Riddle != null, "the text of the chapter counts on it");
            Finish(plan, chapter.Title);
            plan.Homewards = true;
            Assert.IsTrue((plan.WayOn(plan.Goal, _ => true)[^1] - plan.Start).Length < 0.7, "the way back");
        }

        [TestMethod]
        [DataRow(1, 0)]
        [DataRow(1, 3)]
        [DataRow(1, 6)]
        [DataRow(2, 0)]
        [DataRow(2, 3)]
        public void ARiddleStandsInTheOnlyWay(int difficulty, int first)
        {
            int with = 0;
            for (int seed = first; seed < first + 3; seed++)
            {
                var plan = Make(new MapCode(false, difficulty, seed * 1000 + 7));
                if (plan.Riddle is not { } riddle)
                    continue;
                with++;
                Assert.IsTrue(plan.Distance(riddle.Bookcase.At.X, riddle.Bookcase.At.Z) > 0);
                Assert.IsTrue(plan.Way(plan.Start, plan.Goal, b => b.Color != null).Count == 0 || plan.Keys.Any(k => plan.Way(plan.Start, k.At, b => b.Color != null).Count == 0), "nothing lies behind it");
                Assert.IsTrue(plan.Way(plan.Start, Ghost.Create(Any(), plan, new Random(seed)).HomeSpot).Count > 0, "the ghost starts behind it");
                for (int i = 0; i < 12; i++)
                    plan.MoveShelf(plan.Shelves.Keys.First(), (seed * 31 + i * 17) % plan.Corridors.Count);
                Finish(plan, $"{difficulty} seed {seed}");
            }
            Assert.IsTrue(with >= 1, "none of 3 mazes has one");
        }

        internal static GameLogic Any()
        {
            var map = new List<Cell> { new() { X = 1, Y = 1, Type = CellType.Start }, new() { X = 2, Y = 1, Type = CellType.End } };
            map.AddRange(Enumerable.Range(0, 12).Select(i => (x: i % 4, y: i / 4)).Where(c => c.y != 1 || c.x is 0 or 3).Select(c => new Cell { X = c.x, Y = c.y, Type = CellType.Wall }));
            return new GameLogic(map);
        }

        [TestMethod]
        public void AWrongBookPutsAllOfThemBack()
        {
            var nook = new Nook(default, default);
            var riddle = new Riddle { Bookcase = new Block(), Corridor = 0, Note = nook, Books = new[] { (nook, Sign.Star), (nook, Sign.Sun), (nook, Sign.Moon) } };
            Assert.IsTrue(riddle.Pull(Sign.Star));
            Assert.IsTrue(riddle.IsOut(Sign.Star));
            Assert.IsFalse(riddle.Pull(Sign.Moon));
            Assert.AreEqual(0, riddle.Pulled);
            Assert.IsTrue(riddle.Pull(Sign.Star) && riddle.Pull(Sign.Sun) && riddle.Pull(Sign.Moon) && riddle.Solved);
        }

        [TestMethod]
        public void ACodeKnowsItsPartOfTheHouse()
        {
            foreach (var realm in Enum.GetValues<Realm>())
                Assert.AreEqual(realm, MapCode.Read(MapCode.New(false, 1, new Random(4), realm).ToString(), out _)!.Value.Realm);
            Assert.AreEqual(Realm.Library, new MapCode(true, 1, 2).Realm);
        }

        [TestMethod]
        public void TheGhostHuntsWhoeverIsNearest()
        {
            var map = Enumerable.Range(0, 22 * 3).Select(i => (x: i % 22, y: i / 22)).Select(c => new Cell { X = c.x, Y = c.y, Type = c.y != 1 || c.x is 0 or 21 ? CellType.Wall : c.x == 1 ? CellType.Start : c.x == 20 ? CellType.End : CellType.Path }).ToList();
            var ghost = Ghost.At(new GameLogic(map), (12, 1), new Random(1));
            ghost.Hear(1.5, 1.5, 100);
            var players = new[] { new Ghost.Prey(6.5, 1.5), new Ghost.Prey(8.5, 1.5) };
            int caught = -1;
            for (int i = 0; i < 400 && caught < 0; i++)
                caught = ghost.Update(0.02, players);
            Assert.AreEqual(1, caught);
        }
    }
}
