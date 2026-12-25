using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public class DraftTests
    {
        // A round room with the start, a corridor with a door, a square room with the goal; the key hangs in a room to the side
        private static Draft Simple(bool key = true)
        {
            var draft = new Draft { Size = 30 };
            draft.Nodes.Add(new() { X = 6, Z = 8, Shape = RoomShape.Round, Wide = 2.4, Deep = 2.4 });
            draft.Nodes.Add(new() { X = 23, Z = 8, Shape = RoomShape.Square, Wide = 2.5, Deep = 2 });
            draft.Nodes.Add(new() { X = 6, Z = 22, Shape = RoomShape.Oval, Wide = 3, Deep = 2, Key = key ? KeyColor.Blue : null });
            draft.AddWay(0, 1);
            draft.AddWay(0, 2);
            draft.Ways[0].Door = KeyColor.Blue;
            (draft.Start, draft.Goal) = (0, 1);
            return draft;
        }

        [TestMethod]
        public void ADrawingBecomesAMaze()
        {
            var plan = Draft.Read(Simple().ToJson())!.Build(out string problem);
            Assert.AreEqual("", problem);
            Assert.AreEqual((1, 1, 3), (plan!.Doors.Count, plan.Keys.Count, plan.Rooms.Count));
            Assert.IsTrue(plan.Way(plan.Start, plan.Goal).Count == 0 && plan.Way(plan.Start, plan.Goal, b => b.Color != null).Count > 0);
            Assert.IsTrue(plan.Things.Count > 3);
        }

        [TestMethod]
        public void SaysWhatIsWrong()
        {
            void Expect(string problem, Action<Draft> spoil, bool key = true)
            {
                var draft = Simple(key);
                spoil(draft);
                Assert.IsNull(draft.Build(out string found));
                Assert.AreEqual(problem, found);
            }
            Expect("The start is missing", d => d.Start = -1);
            Expect("The golden book is missing", d => d.RemoveNode(1));
            Expect("A door has no key", _ => { }, key: false);
            Expect("The golden book is too close to the start", d => d.Goal = 0);
            Expect("The golden book cannot be reached", d => d.Ways.RemoveAt(0));
            Expect("The golden book cannot be reached", d => d.Ways[1].Door = KeyColor.Blue); // the key lies behind its own door
            Expect("Something is too close to the edge", d => d.Nodes[0].X = 2.1);
        }

        [TestMethod]
        public void CorridorsThatMeetGetACrossing()
        {
            var draft = Simple();
            draft.Nodes.Add(new() { X = 14, Z = 3 });
            draft.Nodes.Add(new() { X = 14, Z = 20 });
            draft.AddWay(3, 4);
            Assert.AreEqual((6, 5), (draft.Nodes.Count, draft.Ways.Count)); // both are divided at a new crossing
            Assert.AreEqual(new Spot(14, 8), draft.Nodes[5].At);
            Assert.AreEqual(5, draft.NodeAt(new(14.2, 8.1)));
            Assert.IsNotNull(draft.Build(out string problem), problem);
            draft.RemoveNode(0);
            Assert.AreEqual((-1, 0), (draft.Start, draft.Goal));
            Assert.IsTrue(draft.Ways.All(w => w.From < 5 && w.To < 5));
        }

        [TestMethod]
        [DataRow("[]")]
        [DataRow("{ broken")]
        [DataRow("{\"Size\": 1e9}")]
        [DataRow("{\"Nodes\": [{\"X\": 5, \"Z\": 5}], \"Ways\": [{\"From\": 0, \"To\": 7}]}")]
        [DataRow("{\"Nodes\": [null]}")]
        [DataRow("{\"Nodes\": null}")]
        public void OtherFilesAreRefused(string json) => Assert.IsNull(Draft.Read(json));

        [TestMethod]
        [DataRow(1)]
        [DataRow(2)]
        [DataRow(3)]
        [DataRow(4)]
        public void AGeneratedMazeCanBeBuiltOn(int seed)
        {
            var draft = Draft.Read(Draft.From(PlanGenerator.Generate(26, new Random(seed), keys: 1)).ToJson());
            Assert.IsNotNull(draft);
            Assert.IsNotNull(draft.Build(out string problem), problem);
        }
    }

    [TestClass]
    public class DeedsTests
    {
        [TestMethod]
        public void EveryDeedHasItsOwnNameAndIsEarnedOnce()
        {
            Assert.AreEqual(Deeds.All.Length, Deeds.All.Select(d => d.Id).Distinct().Count());
            var run = new Run { Difficulty = 1, Ghosts = Haunting.Ansgar, Seconds = 400, Hinted = true, Sprinted = true, Relit = true };
            var tally = new Tally(1, 400, 900, 0, 0, 3);
            CollectionAssert.AreEqual(new[] { "first", "unseen" }, Deeds.New(run, tally, _ => false).Select(d => d.Id).ToArray());
            Assert.AreEqual(0, Deeds.New(run with { Seen = true }, tally, id => id == "first").Count);
            CollectionAssert.AreEquivalent(new[] { "nightmare", "hard", "nohint" }, Deeds.New(run with { Seen = true, Difficulty = 2, Hinted = false, Ghosts = Haunting.Nightmare }, tally, id => id == "first").Select(d => d.Id).ToArray());
        }
    }
}
