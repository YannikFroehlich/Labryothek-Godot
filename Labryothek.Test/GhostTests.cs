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

        private static readonly string[] LongCorridor = { "######################", "#S..................E#", "######################" };

        [TestMethod]
        public void TheBlindOne_SeesNobodyButHearsSteps()
        {
            var ghost = Ghost.At(CreateGame(LongCorridor), (10, 1), new Random(1), blind: true);
            Assert.IsFalse(Enumerable.Range(0, 30).Any(_ => ghost.Update(0.001, 12.5, 1.5, false) || ghost.Update(0.001, 8.5, 1.5, false)));
            Assert.AreEqual(GhostMood.Wandering, ghost.Mood, "nobody made a noise");
            Assert.IsFalse(ghost.Hear(14.5, 1.5, Ghost.SneakNoise));
            Assert.IsTrue(ghost.Hear(17.5, 1.5, Ghost.WalkNoise), "farther than the archivist");
            Assert.AreEqual(GhostMood.Listening, ghost.Mood);
            Assert.IsTrue(ghost.Hear(13.5, 1.5, Ghost.WalkNoise));
            Assert.AreEqual(GhostMood.Hunting, ghost.Mood);
            Assert.IsTrue(ghost.Hear(16.5, 1.5, Ghost.WalkNoise), "goes on listening while it hunts");
            Assert.IsTrue(Enumerable.Range(0, 200).Any(_ => ghost.Update(0.02, 16.5, 1.5, false)), "catches who stays where the noise was");
        }

        [TestMethod]
        public void TheOneOfBrass_OnlyMovesWhileNobodyLooks()
        {
            var ghost = Ghost.At(CreateGame(LongCorridor), (10, 1), new Random(1), clockwork: true);
            int Look(double seconds, bool watching, double at = 4.5)
            {
                int caught = -1;
                for (int i = 0; i < seconds * 50 && caught < 0; i++)
                    caught = ghost.Update(0.02, new[] { new Ghost.Prey(at, 1.5, Watching: watching) });
                return caught;
            }
            Assert.AreEqual(-1, Look(0.5, false));
            Assert.AreEqual(GhostMood.Hunting, ghost.Mood, "sees whoever is close, wherever it looks itself");
            double was = ghost.X;
            Assert.IsTrue(was < 10);
            Assert.AreEqual(-1, Look(3, true));
            Assert.AreEqual((was, GhostMood.Watched), (ghost.X, ghost.Mood));
            Assert.AreEqual(-1, Look(1, true, was), "nor does it take whoever walks into it");
            Assert.IsFalse(ghost.Hear(2.5, 1.5, 100));
            Assert.AreEqual(0, Look(3, false), "behind their back it does");
        }

        [TestMethod]
        public void TheOneOfBrass_RunsDownWhenItIsLookedAt()
        {
            var ghost = Ghost.At(CreateGame(LongCorridor), (10, 1), new Random(1), clockwork: true);
            void Look(double seconds, bool watching)
            {
                for (int i = 0; i < seconds * 50; i++)
                    Assert.AreEqual(-1, ghost.Update(0.02, new[] { new Ghost.Prey(5.5, 1.5, Watching: watching) }));
            }
            Look(0.3, false);
            Look(Ghost.FirstSpring - 0.5, true);
            Assert.AreEqual(GhostMood.Watched, ghost.Mood);
            Look(1, true);
            Assert.AreEqual(GhostMood.RunDown, ghost.Mood);
            double lies = ghost.X;
            Look(Ghost.DownSeconds - 1, false);
            Assert.AreEqual((lies, GhostMood.RunDown), (ghost.X, ghost.Mood));
            Look(4, true);
            Assert.AreEqual(GhostMood.RunDown, ghost.Mood, "nobody ever sees it get up");
            Look(0.1, false);
            Assert.AreEqual(GhostMood.Hunting, ghost.Mood);
            Look(Ghost.FirstSpring + 0.5, true);
            Assert.AreEqual(GhostMood.Watched, ghost.Mood, "it takes longer the next time");
            Look(1, true);
            Assert.AreEqual(GhostMood.RunDown, ghost.Mood);
            ghost.Reset();
            Assert.AreEqual(GhostMood.Wandering, ghost.Mood);
        }

        [TestMethod]
        public void TheOneOfBrass_LooksAfterAFallingStar()
        {
            var ghost = Ghost.At(CreateGame(LongCorridor), (10, 1), new Random(1), clockwork: true);
            ghost.Update(0.02, 4.5, 1.5, false);
            ghost.StarFalls();
            double was = ghost.X;
            for (int i = 0; i < (Ghost.StarSeconds - 0.5) * 50; i++)
                Assert.IsFalse(ghost.Update(0.02, 4.5, 1.5, false));
            Assert.AreEqual((was, GhostMood.Watched), (ghost.X, ghost.Mood));
            Assert.IsTrue(Enumerable.Range(0, 200).Any(_ => ghost.Update(0.02, 4.5, 1.5, false)), "then it goes on");
        }

        [TestMethod]
        public void TheBlindOne_LosesWhoeverIsSilent()
        {
            var game = CreateGame(LongCorridor);
            var ghost = Ghost.At(game, (10, 1), new Random(1), blind: true);
            ghost.Hear(7.5, 1.5, Ghost.WalkNoise);
            Assert.AreEqual(GhostMood.Hunting, ghost.Mood);
            for (int i = 0; i < 100; i++) // the player has sneaked on
                Assert.IsFalse(ghost.Update(0.02, 4.5, 1.5, true));
            Assert.AreEqual(GhostMood.Searching, ghost.Mood);
            for (int i = 0; i < 120 && ghost.Mood != GhostMood.Wandering; i++)
                ghost.Update(0.02, 1.5, 1.5, true);
            Assert.AreEqual(GhostMood.Wandering, ghost.Mood, "gives up");
        }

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
            var ghost = Ghost.At(game, (8, 1), new Random(1));
            double doorX = 6.5;
            Assert.IsFalse(ghost.Hear(1.5, 1.5, 100), "door closed: hears nothing, and cannot get there");
            Assert.IsFalse(Run(ghost, 60, doorX - 0.9, 1.5), "nor does it come through");
            Assert.IsTrue(ghost.X > doorX);
            Assert.AreEqual(GhostMood.Wandering, ghost.Mood);
            ghost.Reset();
            Assert.IsFalse(ghost.Sees(doorX - 1, 1.5, sneaking: false), "door closed");
            game.MovePlayerTo(2, 1); // picks up the key: the door opens
            Assert.IsTrue(ghost.Hear(1.5, 1.5, 100));
            Run(ghost, 0.5, 50, 50);
            Assert.IsTrue(ghost.Sees(doorX - 1, 1.5, sneaking: false), "door open");
        }

        [TestMethod]
        public void Create_OnThePlayersSideOfALockedDoor()
        {
            for (int seed = 0; seed < 50; seed++)
                Assert.IsTrue(Ghost.Create(CreateGame(LockedLate), new Random(seed))!.X < 28);
        }

        // Before the door there is room for the ghost in the first one, not in the others
        private static readonly string[] LockedLate = { "######################################", "#SK.........................D.......E#", "######################################" };
        private static readonly string[] LockedEarly = { "######################################", "#SK.........D.......................E#", "######################################" };
        private static readonly string[] LockedAndSmall = { "######################", "#SK.........D.......E#", "######################" };

        [TestMethod]
        public void Create_BehindALockedDoorIfThereIsNoRoomOnThePlayersSide()
        {
            for (int seed = 0; seed < 50; seed++)
                Assert.IsTrue(Ghost.Create(CreateGame(LockedEarly), new Random(seed))!.X > 1 + Ghost.FairStart);
            Assert.IsTrue(Ghost.Create(CreateGame(LockedAndSmall), new Random(1))!.X > 19, "as far as it goes");
        }

        [TestMethod]
        public void Reset_GoesFarAwayButNotAlwaysToTheSamePlace()
        {
            var ghost = CreateGhost(CreateGame(Corners));
            var homes = Enumerable.Range(0, 40).Select(_ =>
            {
                ghost.Reset();
                return ghost.Home;
            }).ToList();
            Assert.IsTrue(homes.All(h => h.y <= 3), "too close to the start");
            Assert.IsTrue(homes.Distinct().Count() > 5, "there again");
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

        // Two long corridors with a few corners between them
        private static readonly string[] Corners =
        {
            "####################",
            "#.................E#",
            "########.###########",
            "########...#########",
            "##########.#########",
            "##########......####",
            "###############.####",
            "#S..............####",
            "####################"
        };

        private static IEnumerable<Ghost> FromTheRight() =>
            Enumerable.Range(0, 200).Select(seed => Ghost.Create(CreateGame(Corners), new Random(seed))!).Where(g => g.Z < 2 && g.X > 12);

        private const double Walk = 2.2, Sprint = 4, Sneak = 1.1; // the player's, see Main.cs

        /// <summary>
        /// A player who has seen the ghost runs from (13, 1) along the cells, in the end crouching; with footsteps like in the game.
        /// </summary>
        /// <returns>Seconds until caught, or null if they got away.</returns>
        private static double? Chase(Ghost ghost, double lead, (double x, double z)[] way, int sneakFrom, double seconds = 25)
        {
            var (x, z) = (ghost.X - lead, ghost.Z);
            ghost.Hear(1.5, 1.5, 100); // it looks this way
            for (int i = 0; ghost.Mood != GhostMood.Hunting && i < 100; i++)
                ghost.Update(0.02, x = ghost.X - lead, z, false);
            Assert.AreEqual(GhostMood.Hunting, ghost.Mood);
            int next = 0;
            double sinceStep = 0;
            for (double t = 0; t < seconds; t += 0.02)
            {
                bool sneaking = next >= sneakFrom;
                double left = next < way.Length ? (sneaking ? Sneak : Sprint) * 0.02 : 0;
                while (left > 0 && next < way.Length)
                {
                    double dx = way[next].x - x, dz = way[next].z - z, far = Math.Sqrt(dx * dx + dz * dz), step = Math.Min(left, far);
                    if (far > 1e-9)
                        (x, z) = (x + dx / far * step, z + dz / far * step);
                    left -= step;
                    if (far - step < 1e-9)
                        next++;
                }
                if (next < way.Length && (sinceStep += 0.02) > 0.3)
                {
                    sinceStep = 0;
                    ghost.Hear(x, z, sneaking ? Ghost.SneakNoise : Ghost.SprintNoise);
                }
                if (ghost.Update(0.02, x, z, sneaking))
                    return t;
            }
            return null;
        }

        [TestMethod]
        public void Hunt_IsFasterThanARunningPlayer()
        {
            Assert.IsTrue(Ghost.HuntSpeed > Sprint && Ghost.ListenSpeed < Walk);
            for (int seed = 0; seed < 10; seed++)
            {
                var ghost = Ghost.Create(CreateGame(Corners[0], "#S................E#", Corners[0]), new Random(seed))!;
                Assert.IsNotNull(Chase(ghost, 2, new[] { (1.5, 1.5) }, 1), "straight ahead nobody gets away");
            }
        }

        [TestMethod]
        public void Hunt_IsShakenOffRoundCorners()
        {
            foreach (var ghost in FromTheRight().Take(10))
            {
                var way = new[] { (8.5, 1.5), (8.5, 3.5), (10.5, 3.5), (10.5, 5.5), (15.5, 5.5), (15.5, 7.5), (2.5, 7.5) };
                Assert.IsNull(Chase(ghost, 3.5, way, 5, 12), "round the corners, then quietly");
                Assert.AreNotEqual(GhostMood.Hunting, ghost.Mood);
            }
        }

        [TestMethod]
        public void Hunt_FindsWhoStopsBehindTheFirstCorner()
        {
            foreach (var ghost in FromTheRight().Take(10))
                Assert.IsNotNull(Chase(ghost, 3.5, new[] { (8.5, 1.5), (8.5, 3.5) }, 5), "it comes to look");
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
        public void Tutorial_GhostPassesTheWardrobeAndLeaves()
        {
            var game = new GameLogic(Tutorial.Map(), furnished: true); // throws if the maze is not valid
            var (spot, _) = game.HidingSpots.Single();
            var ghost = Ghost.At(game, Tutorial.GhostHome, new Random(1));
            game.MovePlayerTo(spot.x, spot.y);
            Assert.IsTrue(game.TryHide());
            foreach (var (x, y) in new[] { Tutorial.GhostLooks, Tutorial.GhostLeaves })
            {
                Assert.IsTrue(ghost.Hear(x + 0.5, y + 0.5, 99));
                for (int i = 0; i < 1200 && ghost.Mood != GhostMood.Wandering; i++)
                    Assert.IsFalse(ghost.Update(1 / 60.0, spot.x + 0.5, spot.y + 0.5, false));
                Assert.IsTrue(Math.Abs(ghost.X - x - 0.5) + Math.Abs(ghost.Z - y - 0.5) < 0.1, $"at {ghost.X} {ghost.Z}");
            }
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
