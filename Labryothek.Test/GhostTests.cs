using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public class GhostTests
    {
        // # wall, . path, S start, E goal, D gold door, K gold key
        private static GameLogic CreateGame(params string[] rows) => CreateGame(false, rows);

        private static GameLogic CreateGame(bool furnished, params string[] rows)
        {
            var map = new List<Cell>();
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    map.Add(new Cell
                    {
                        X = x,
                        Y = y,
                        Type = rows[y][x] switch
                        {
                            '#' => CellType.Wall,
                            'S' => CellType.Start,
                            'E' => CellType.End,
                            'D' => CellType.Door,
                            'K' => CellType.Key,
                            _ => CellType.Path
                        }
                    });
            return new GameLogic(map, furnished);
        }

        // A hall with a table in the middle (4, 2)
        private static readonly string[] Hall =
        {
            "##############",
            "###...########",
            "#S..........E#",
            "###...########",
            "##############"
        };

        [TestMethod]
        public void Furniture_StandsInTheWayOfEverybody()
        {
            Assert.AreEqual(0, CreateGame(Hall).Furniture.Count, "only in a game that wants it");
            var game = CreateGame(true, Hall);
            CollectionAssert.AreEquivalent(new[] { ((4, 2), Furniture.Table) }, game.Furniture.Select(f => (f.Key, f.Value)).ToArray());
            Assert.AreEqual(9, game.HallCells.Count);
            Assert.IsFalse(game.IsPassable(game.Map.Single(c => (c.X, c.Y) == (4, 2))));
            Assert.AreEqual(13, game.GetPathToGoal()!.Count, "two steps more: around it");

            var ghost = CreateGhost(game);
            ghost.Hear(1.5, 2.5, 100);
            for (int i = 0; i < 300; i++)
            {
                Run(ghost, 0.05, 50, 50);
                Assert.AreNotEqual((4, 2), ((int)ghost.X, (int)ghost.Z));
            }
        }

        [TestMethod]
        public void Table_HidesUnlessTheGhostSawIt()
        {
            var game = CreateGame(true, Hall);
            Assert.IsFalse(game.TryHide(), "too far from the table");
            game.MovePlayerTo(4, 1);
            Assert.IsTrue(game.TryHide());
            var ghost = CreateGhost(game);
            ghost.Hear(3.5, 2.5, 100);
            Assert.IsFalse(Run(ghost, 15, 4.5, 2.5), "it walks right past the table");

            game.LeaveHiding();
            ghost.Reset();
            ghost.Hear(6.5, 2.5, 100);
            Run(ghost, 3, 5.5, 2.5);
            Assert.AreEqual(GhostMood.Hunting, ghost.Mood);
            game.TryHide();
            Assert.IsTrue(Run(ghost, 10, 4.5, 2.5), "it saw where the player went");
        }

        [TestMethod]
        public void Table_HidesWhoCrouchesBehindIt()
        {
            var game = CreateGame(true, Hall);
            var ghost = CreateGhost(game);
            ghost.Hear(6.5, 2.5, 100);
            while (ghost.X > 6.6)
                Run(ghost, 0.05, 50, 50);
            Assert.IsTrue(ghost.Sees(3.2, 2.5, false), "over the table");
            Assert.IsFalse(ghost.Sees(3.2, 2.5, true));
        }

        // A long corridor: start on the left, the ghost appears on the far right
        private static readonly string[] Corridor =
        {
            "##############",
            "#S..........E#",
            "##############"
        };

        private static Ghost CreateGhost(GameLogic game)
        {
            var ghost = Ghost.Create(game, new Random(1));
            Assert.IsNotNull(ghost);
            return ghost;
        }

        /// <summary>
        /// Lets the ghost run for some seconds with the player standing still; true if it caught them.
        /// </summary>
        private static bool Run(Ghost ghost, double seconds, double playerX, double playerZ, bool sneaking = false)
        {
            for (double t = 0; t < seconds; t += 0.05)
                if (ghost.Update(0.05, playerX, playerZ, sneaking))
                    return true;
            return false;
        }

        [TestMethod]
        public void Create_StartsFarFromThePlayer()
        {
            var ghost = CreateGhost(CreateGame(Corridor));
            Assert.IsTrue(ghost.X >= 1 + 0.6 * 11, $"ghost at {ghost.X}");
            Assert.AreEqual(GhostMood.Wandering, ghost.Mood);
        }

        [TestMethod]
        public void Create_TinyMazeGetsNoGhost()
        {
            Assert.IsNull(Ghost.Create(CreateGame("#####", "#S.E#", "#####"), new Random(1)));
        }

        [TestMethod]
        public void Sees_OnlyInFrontAndNotThroughWalls()
        {
            var game = CreateGame(
                "##############",
                "#S...........#",
                "#.############",
                "#...........E#",
                "##############");
            var ghost = CreateGhost(game);
            // Turn it to face west along the corridor it is in, by letting it hear a noise to the west of it
            double row = Math.Floor(ghost.Z) + 0.5;
            ghost.Hear(1.5, row, 100);
            Run(ghost, 0.5, 50, 50); // player far away: it just turns and moves a bit

            Assert.IsTrue(ghost.Sees(ghost.X - 3, row, sneaking: false), "in front");
            Assert.IsFalse(ghost.Sees(ghost.X + 3, row, sneaking: false), "behind");
            Assert.IsTrue(ghost.Sees(ghost.X + 0.5, row, sneaking: false), "right next to it, even behind");
            double otherRow = row < 2 ? 3.5 : 1.5;
            Assert.IsFalse(ghost.Sees(ghost.X - 2, otherRow, sneaking: false), "through the wall between the corridors");
        }

        [TestMethod]
        public void Sees_SneakingPlayerOnlyFromCloser()
        {
            var game = CreateGame(Corridor);
            var ghost = CreateGhost(game);
            ghost.Hear(1.5, 1.5, 100);
            Run(ghost, 0.5, 50, 50);

            double distance = (Ghost.SneakSightRange + Ghost.SightRange) / 2;
            Assert.IsTrue(ghost.Sees(ghost.X - distance, 1.5, sneaking: false));
            Assert.IsFalse(ghost.Sees(ghost.X - distance, 1.5, sneaking: true));

            // Without a light closer still
            double near = (Ghost.DarkSightRange + Ghost.SneakSightRange) / 2, closer = (Ghost.DarkSneakSightRange + Ghost.DarkSightRange) / 2;
            Assert.IsTrue(ghost.Sees(ghost.X - near, 1.5, sneaking: true));
            Assert.IsFalse(ghost.Sees(ghost.X - near, 1.5, sneaking: false, dark: true));
            Assert.IsTrue(ghost.Sees(ghost.X - closer, 1.5, sneaking: false, dark: true));
            Assert.IsFalse(ghost.Sees(ghost.X - closer, 1.5, sneaking: true, dark: true));
        }

        [TestMethod]
        public void Sees_NotThroughAClosedDoor()
        {
            var game = CreateGame(
                "##############",
                "#SK...D.....E#",
                "##############");
            var ghost = CreateGhost(game);
            ghost.Hear(1.5, 1.5, 100);
            Run(ghost, 0.5, 50, 50);
            double doorX = 6.5;
            Assert.IsTrue(ghost.X > doorX + 1);

            Assert.IsFalse(ghost.Sees(doorX - 1, 1.5, sneaking: false), "door closed");
            game.MovePlayerTo(2, 1); // picks up the key: the door opens
            Assert.IsTrue(ghost.Sees(doorX - 1, 1.5, sneaking: false), "door open");
        }

        [TestMethod]
        public void Hear_LoudNoiseFarAwayButNotAQuietOne()
        {
            var ghost = CreateGhost(CreateGame(Corridor));
            double distance = ghost.X - 1.5;

            Assert.IsFalse(ghost.Hear(1.5, 1.5, distance - 2), "too quiet");
            Assert.AreEqual(GhostMood.Wandering, ghost.Mood);
            Assert.IsTrue(ghost.Hear(1.5, 1.5, distance + 1), "loud enough");
            Assert.AreEqual(GhostMood.Listening, ghost.Mood);
        }

        [TestMethod]
        public void Hear_SoundGoesAroundCornersNotThroughWalls()
        {
            var game = CreateGame(
                "##########",
                "#S.......#",
                "########.#",
                "#E.......#",
                "##########");
            var ghost = CreateGhost(game);
            Assert.IsTrue(ghost.Z > 3, "ghost in the lower corridor");
            // Straight above the ghost is only one wall away, but the way round is long
            Assert.IsFalse(ghost.Hear(ghost.X, 1.5, 3));
        }

        [TestMethod]
        public void Update_HuntsAndCatchesAPlayerItSees()
        {
            var game = CreateGame(Corridor);
            var ghost = CreateGhost(game);
            ghost.Hear(1.5, 1.5, 100);  // makes it come this way, facing the player

            Assert.IsTrue(Run(ghost, 20, 1.5, 1.5), "caught");
            Assert.AreEqual(GhostMood.Hunting, ghost.Mood);
        }

        [TestMethod]
        public void Update_LosesThePlayerAndSearches()
        {
            var game = CreateGame(Corridor);
            var ghost = CreateGhost(game);
            ghost.Hear(1.5, 1.5, 100);
            Run(ghost, 0.5, ghost.X - 3, 1.5);
            Assert.AreEqual(GhostMood.Hunting, ghost.Mood);

            Run(ghost, 0.05, 50, 50); // the player is gone (e.g. around a corner)
            Assert.AreEqual(GhostMood.Searching, ghost.Mood);
            Run(ghost, 10, 50, 50);   // looks where they were, gives up
            Assert.AreEqual(GhostMood.Wandering, ghost.Mood);
        }

        // A corridor with a dead end going up in the middle: the dead end (6,1) gets a wardrobe
        private static readonly string[] CorridorWithNook =
        {
            "##############",
            "######.#######",
            "#S..........E#",
            "##############"
        };

        [TestMethod]
        public void HidingSpots_AreDeadEnds()
        {
            var game = CreateGame(CorridorWithNook);
            CollectionAssert.AreEquivalent(new[] { (6, 1) }, game.HidingSpots.Keys.ToArray());

            Assert.IsFalse(game.TryHide(), "not in the dead end");
            game.MovePlayerTo(6, 1);
            Assert.IsTrue(game.TryHide());
            Assert.IsTrue(game.PlayerHidden);
            game.MovePlayerTo(6, 2);
            Assert.IsFalse(game.PlayerHidden, "moving leaves the wardrobe");
        }

        [TestMethod]
        public void Hidden_PlayerIsNotSeenNorCaughtByAGhostPassingBy()
        {
            var game = CreateGame(CorridorWithNook);
            var ghost = CreateGhost(game);
            game.MovePlayerTo(6, 1);
            game.TryHide();

            ghost.Hear(6.5, 1.5, 100); // it comes right into the nook...
            Assert.IsFalse(Run(ghost, 15, 6.5, 1.5), "...and does not find the player");
            Assert.AreNotEqual(GhostMood.Hunting, ghost.Mood);
        }

        [TestMethod]
        public void Hidden_DoesNotHelpOnceItHunts()
        {
            var game = CreateGame(CorridorWithNook);
            var ghost = CreateGhost(game);
            game.MovePlayerTo(6, 2);
            ghost.Hear(1.5, 2.5, 100);
            Run(ghost, 0.6, 6.5, 2.5);
            Assert.AreEqual(GhostMood.Hunting, ghost.Mood, "sees the player in the corridor");

            game.MovePlayerTo(6, 1);
            game.TryHide();                     // hides while it watches
            Assert.IsTrue(Run(ghost, 15, 6.5, 1.5), "caught in the wardrobe");
        }

        [TestMethod]
        public void Reset_GoesBackAndForgets()
        {
            var game = CreateGame(Corridor);
            var ghost = CreateGhost(game);
            double homeX = ghost.X;
            ghost.Hear(1.5, 1.5, 100);
            Run(ghost, 2, 50, 50);

            ghost.Reset();
            Assert.AreEqual(homeX, ghost.X);
            Assert.AreEqual(GhostMood.Wandering, ghost.Mood);
        }
    }
}
