using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public class GameLogicTests
    {
        private List<Cell> CreateSimpleMap()
        {
            var map = new List<Cell>();

            for (int y = 0; y < 5; y++)
            {
                for (int x = 0; x < 5; x++)
                {
                    if (x == 0 || y == 0 || x == 4 || y == 4)
                        map.Add(new Cell { X = x, Y = y, Type = CellType.Wall });
                    else
                        map.Add(new Cell { X = x, Y = y, Type = CellType.Path });
                }
            }

            map.First(c => c.X == 1 && c.Y == 2).Type = CellType.Start;
            map.First(c => c.X == 2 && c.Y == 2).Type = CellType.Path;
            map.First(c => c.X == 3 && c.Y == 2).Type = CellType.End;

            map.First(c => c.X == 2 && c.Y == 3).Type = CellType.Wall;

            return map;
        }

        [TestMethod]
        public void GameLogic_ShouldSpawnPlayerAtStart()
        {
            var map = CreateSimpleMap();
            var game = new GameLogic(map);

            Assert.IsNotNull(game.Player);
            var cellOfGamer = map.Find(c => c.X == game.Player.X && c.Y == game.Player.Y);
            Assert.IsNotNull(cellOfGamer);
            Assert.AreEqual(CellType.Start, cellOfGamer.Type);
        }

        [TestMethod]
        public void Player_ShouldMoveForwardOnPath()
        {
            var map = CreateSimpleMap();
            var game = new GameLogic(map);

            game.Player.TurnRight();
            bool reachedEnd = game.TryMovePlayerForward();

            Assert.IsFalse(reachedEnd);
            Assert.AreEqual(2, game.Player.X);
            Assert.AreEqual(2, game.Player.Y);
        }

        [TestMethod]
        public void Player_ShouldReachEndCell()
        {
            var map = CreateSimpleMap();
            var game = new GameLogic(map);

            game.Player.TurnRight();
            game.TryMovePlayerForward();
            bool reachedEnd = game.TryMovePlayerForward();

            Assert.IsTrue(reachedEnd);
            Assert.AreEqual(3, game.Player.X);
            Assert.AreEqual(2, game.Player.Y);
        }

        [TestMethod]
        public void Player_ShouldNotMoveIntoWall()
        {
            var map = CreateSimpleMap();
            var game = new GameLogic(map);
            
            game.Player.TurnLeft();
            bool moved = game.TryMovePlayerForward();

            Assert.IsFalse(moved);
            Assert.AreEqual(1, game.Player.X);
            Assert.AreEqual(2, game.Player.Y);
        }

        [TestMethod]
        public void GameLogic_MapWithoutStartThrowException()
        {
            var map = new List<Cell>
            {
                new Cell { X = 1, Y = 1, Type = CellType.Path },
                new Cell { X = 2, Y = 1, Type = CellType.End },
                new Cell { X = 3, Y = 1, Type = CellType.Wall }
            };
            Assert.ThrowsException<InvalidOperationException>(() => new GameLogic(map));
        }

        [TestMethod]
        public void GameLogic_UnreachableGoalThrowsException()
        {
            var map = CreateSimpleMap();
            map.First(c => c.X == 2 && c.Y == 1).Type = CellType.Wall;
            map.First(c => c.X == 2 && c.Y == 2).Type = CellType.Wall;

            Assert.ThrowsException<InvalidOperationException>(() => new GameLogic(map));
        }

        [TestMethod]
        public void GetPathToGoal_ReturnsPathWithoutStart()
        {
            var game = new GameLogic(CreateSimpleMap());

            var path = game.GetPathToGoal();

            Assert.IsNotNull(path);
            CollectionAssert.AreEqual(new[] { (2, 2), (3, 2) }, path.Select(c => (c.X, c.Y)).ToArray());
        }

        [TestMethod]
        [DoNotParallelize] // or the others take its time
        [Timeout(5000)] // the old BFS enqueued every shortest path and never finished on open maps
        public void GetPathToGoal_OpenMap_ReturnsShortestPath()
        {
            const int size = 32;
            var map = new List<Cell>();
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                {
                    bool border = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                    map.Add(new Cell { X = x, Y = y, Type = border ? CellType.Wall : CellType.Path });
                }
            map.First(c => c.X == 1 && c.Y == 1).Type = CellType.Start;
            map.First(c => c.X == size - 2 && c.Y == size - 2).Type = CellType.End;

            var path = new GameLogic(map).GetPathToGoal();

            Assert.IsNotNull(path);
            Assert.AreEqual(2 * (size - 3), path.Count); // Manhattan distance
        }

        /// <summary>
        /// Key (1,1) | Path  (2,1) | Wall
        /// Start     | Door  (2,2) | End (3,2)
        /// Path      | Wall        | Wall
        /// </summary>
        private List<Cell> CreateLockedMap()
        {
            var map = CreateSimpleMap();
            map.First(c => c.X == 1 && c.Y == 1).Type = CellType.Key;
            map.First(c => c.X == 2 && c.Y == 2).Type = CellType.Door;
            map.First(c => c.X == 3 && c.Y == 1).Type = CellType.Wall;
            map.First(c => c.X == 3 && c.Y == 3).Type = CellType.Wall;
            return map;
        }

        [TestMethod]
        public void Door_UnlockByHand_StaysShutUntilTheKeyIsUsed()
        {
            var game = new GameLogic(CreateLockedMap()) { UnlockByHand = true };
            var door = game.Map.Single(c => c.Type == CellType.Door);
            Assert.IsFalse(game.Unlock(door), "no key yet");

            game.MovePlayerTo(1, 1); // the key
            Assert.IsTrue(game.HasKey(door.KeyColor));
            Assert.IsFalse(game.IsPassable(door), "the key alone opens nothing");
            Assert.AreEqual(CellType.End, game.GetPathToGoal()![^1].Type, "but the hint leads through the door");

            Assert.IsTrue(game.Unlock(door));
            Assert.IsTrue(game.IsPassable(door));
            game.Respawn();
            Assert.IsTrue(game.IsPassable(door), "caught: it stays open");
        }

        [TestMethod]
        public void Door_OpensOnlyAfterTheKey()
        {
            var game = new GameLogic(CreateLockedMap());
            int collected = 0;
            game.KeyCollected += _ => collected++;

            game.Player.TurnRight(); // facing the door
            Assert.IsFalse(game.TryMovePlayerForward());
            Assert.AreEqual((1, 2), (game.Player.X, game.Player.Y), "the closed door blocks");
            var hint = game.GetPathToGoal();
            Assert.IsNotNull(hint);
            Assert.AreEqual((1, 1), (hint[^1].X, hint[^1].Y), "the hint leads to the key first");

            game.Player.TurnLeft(); // up, onto the key
            game.TryMovePlayerForward();
            Assert.IsTrue(game.HasKey(KeyColor.Gold));
            Assert.AreEqual(1, collected);

            game.Player.TurnRight();
            game.Player.TurnRight(); // down, back to the start
            game.TryMovePlayerForward();
            game.Player.TurnLeft(); // right, through the open door
            Assert.IsFalse(game.TryMovePlayerForward());
            Assert.AreEqual((2, 2), (game.Player.X, game.Player.Y));
            Assert.IsTrue(game.TryMovePlayerForward());
            Assert.AreEqual(1, collected, "the key is only collected once");
        }

        [TestMethod]
        public void AllStartsReachGoal_NeedsAKeyBeforeTheDoor()
        {
            var map = CreateLockedMap();
            Assert.IsTrue(GameLogic.AllStartsReachGoal(map));

            map.First(c => c.X == 1 && c.Y == 1).Type = CellType.Path; // no key at all
            Assert.IsFalse(GameLogic.AllStartsReachGoal(map));
            Assert.ThrowsException<InvalidOperationException>(() => new GameLogic(map));

            map.First(c => c.X == 3 && c.Y == 3).Type = CellType.Key; // a key only behind the door
            Assert.IsFalse(GameLogic.AllStartsReachGoal(map));
        }

        [TestMethod]
        public void Key_OpensOnlyDoorsOfItsColour()
        {
            var map = CreateLockedMap();
            map.First(c => c.X == 1 && c.Y == 1).KeyColor = KeyColor.Blue; // the only key is blue, the door gold
            Assert.IsFalse(GameLogic.AllStartsReachGoal(map));

            map.First(c => c.X == 2 && c.Y == 2).KeyColor = KeyColor.Blue;
            Assert.IsTrue(GameLogic.AllStartsReachGoal(map));

            Assert.AreEqual(KeyColor.Gold, new Cell { KeyColor = (KeyColor)7 }.KeyColor, "unknown colours from a file become gold");
        }

        /// <summary>
        /// Blue door (1,1) | Gold key (2,1) | Wall
        /// Start           | Gold door      | End
        /// Blue key  (1,3) | Wall           | Wall
        /// The way crosses the start twice: down for the blue key, up through the blue door for the gold key, then
        /// through the gold door.
        /// </summary>
        [TestMethod]
        public void Keys_CanBeNeededInTurn()
        {
            var map = CreateLockedMap();
            void Set(int x, int y, CellType type, KeyColor color)
            {
                var cell = map.First(c => c.X == x && c.Y == y);
                cell.Type = type;
                cell.KeyColor = color;
            }
            Set(1, 1, CellType.Door, KeyColor.Blue);
            Set(2, 1, CellType.Key, KeyColor.Gold);
            Set(1, 3, CellType.Key, KeyColor.Blue);

            Assert.IsTrue(GameLogic.AllStartsReachGoal(map));
            var hint = new GameLogic(map).GetPathToGoal();
            Assert.IsNotNull(hint);
            CollectionAssert.AreEqual(new[] { (1, 3) }, hint.Select(c => (c.X, c.Y)).ToArray(), "first the blue key");

            Set(1, 3, CellType.Path, KeyColor.Gold); // no blue key: the gold key stays locked away
            Assert.IsFalse(GameLogic.AllStartsReachGoal(map));
        }

        [TestMethod]
        public void ShippedMaps_AreAllPlayable()
        {
            // Find the maps from the test output folder
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "Labryothek.sln")))
                root = root.Parent;
            Assert.IsNotNull(root, "solution folder not found");

            var maps = Directory.GetFiles(Path.Combine(root.FullName, "Labryothek.Test", "Maps"), "*.json", SearchOption.AllDirectories);
            Assert.IsTrue(maps.Length > 0, "no maps found");

            foreach (var file in maps)
            {
                try
                {
                    _ = new GameLogic(MapLoader.LoadFromJson(file)); // start, one goal, closed outer wall, goal reachable
                }
                catch (InvalidOperationException ex)
                {
                    Assert.Fail($"{Path.GetFileName(file)} cannot be finished:{Environment.NewLine}{ex.Message}");
                }
            }
        }

        [TestMethod]
        public void GetRandomMapPath_NeverRepeatsPreviousMap()
        {
            string folder = Path.Combine(Path.GetTempPath(), "labryothek-maps-" + Guid.NewGuid());
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(Path.Combine(folder, "a.json"), "[]");
                File.WriteAllText(Path.Combine(folder, "b.json"), "[]");

                string previous = MapLoader.GetRandomMapPath(folder);
                for (int i = 0; i < 20; i++)
                {
                    string next = MapLoader.GetRandomMapPath(folder);
                    Assert.AreNotEqual(previous, next);
                    previous = next;
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
