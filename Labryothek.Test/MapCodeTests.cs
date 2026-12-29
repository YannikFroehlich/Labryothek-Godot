using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public class MapCodeTests
    {
        [TestMethod]
        public void ACodeGivesBackItsMaze()
        {
            var random = new Random(1);
            for (int i = 0; i < 600; i++)
            {
                var code = MapCode.New(i % 2 == 0, i % 3, random);
                Assert.AreEqual(code, MapCode.Read(code.ToString(), out string problem));
                Assert.AreEqual("", problem);
                Assert.AreEqual(code, MapCode.Read($"  {code.ToString().ToLowerInvariant().Replace("-", " ").Replace('0', 'o').Replace('1', 'l')} ", out _), "as somebody types it");
            }
            Assert.AreEqual(new MapCode(true, 2, MapCode.Seeds - 1), MapCode.Read(new MapCode(true, 2, MapCode.Seeds - 1).ToString(), out _));
        }

        [TestMethod]
        public void TheObservatoryHasCodesOfItsOwn()
        {
            var high = new MapCode(false, 1, 4711, High: true);
            Assert.AreEqual(high, MapCode.Read(high.ToString(), out _));
            Assert.AreEqual(Realm.Observatory, high.Realm);
            Assert.AreNotEqual(high.ToString(), (high with { High = false }).ToString());
            Assert.AreEqual("6G00-4K7W", new MapCode(false, 1, 4711).ToString(), "the others stay as they were in version 1.11");
            int above = Enumerable.Range(0, 1000).Count(d => MapCode.Daily(new DateOnly(2027, 1, 1).AddDays(d), 1).High);
            Assert.IsTrue(above is > 200 and < 300, $"{above} of 1000 days");
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("ABCD")]
        [DataRow("ABCD-EFGH-1")]
        [DataRow("ABCD-EFG!")]
        [DataRow("ÄÖÜß-1234")]
        public void SomethingElseIsNoCode(string text)
        {
            Assert.IsNull(MapCode.Read(text, out string problem));
            Assert.AreEqual("This is not a map code", problem);
        }

        [TestMethod]
        public void MostTypingErrorsAreFound()
        {
            string code = new MapCode(false, 1, 123456789).ToString();
            int missed = 0, all = 0;
            foreach (int at in new[] { 1, 2, 3, 5, 6, 7, 8 })
                foreach (char other in "0123456789ABCDEFGHJKMNPQRSTVWXYZ".Where(c => c != code[at]))
                    (all, missed) = (all + 1, missed + (MapCode.Read(code[..at] + other + code[(at + 1)..], out _) != null ? 1 : 0));
            Assert.IsTrue(missed < all * 0.08, $"{missed} of {all}");
        }

        [TestMethod]
        public void EveryDayHasItsOwnMazes()
        {
            var day = new DateOnly(2026, 12, 24);
            Assert.AreEqual(MapCode.Daily(day, 1), MapCode.Daily(day, 1));
            Assert.AreEqual(3000, Enumerable.Range(0, 1000).SelectMany(d => Enumerable.Range(0, 3).Select(k => MapCode.Daily(day.AddDays(d), k).Seed)).Distinct().Count());
        }

        /// <summary>
        /// If this fails after a change to the generators, codes and daily mazes give other mazes than before: count up <see cref="MapCode.Version"/>
        /// and put the new numbers here.
        /// </summary>
        [TestMethod]
        [DataRow(false, "v3 26x26 3 34 3 39 1561.9 23.9 9.3 18.9")]
        [DataRow(true, "v3 44x44 10 69 11 124 10316.3 17.9 29.5 1.9")]
        public void TheSameCodeStillMeansTheSameMaze(bool tower, string expected)
        {
            var plan = tower ? PlanGenerator.GenerateTower(3, 20, 1, new Random(2026)) : PlanGenerator.Generate(26, new Random(2026), keys: 1);
            string found = FormattableString.Invariant($"v{MapCode.Version} {plan.Wide}x{plan.Deep} {plan.Rooms.Count} {plan.Corridors.Count} {plan.Wardrobes.Count} {plan.Things.Count} {plan.Things.Sum(t => t.At.X + 2 * t.At.Z):0.0} {plan.Start.X:0.0} {plan.Goal.Z:0.0} {plan.Keys.Sum(k => k.At.X):0.0}");
            Assert.AreEqual(expected, found);
        }
    }
}
