using Labryothek.Core;

namespace Labryothek.Test
{
    [TestClass]
    public sealed class LevelBuilderTests
    {
        // Eigene Datei pro Test: Tests laufen parallel (MSTestSettings), und jedes TestCleanup löscht seine Datei
        private readonly string testFilePath = Path.Combine(Path.GetTempPath(), $"labryothek-{Guid.NewGuid()}.maze");

        [TestMethod]
        public void Initialize()
        {
            var builder = new LevelBuilder();
            Assert.IsNotNull(builder);
        }

        [TestMethod]
        public void SetSize()
        {
            var builder = new LevelBuilder();
            builder.SetSize(10);
            var maze = builder.GetMaze();
            Assert.IsNotNull(maze);
            Assert.AreEqual((10 + 2) * (10 + 2), maze.Cells.Count);
        }

        [TestMethod]
        public void SetInvalidSize()
        {
            var builder = new LevelBuilder();
            Assert.ThrowsException<System.ArgumentOutOfRangeException>(() => builder.SetSize(0));
            Assert.ThrowsException<System.ArgumentOutOfRangeException>(() => builder.SetSize(-5));
        }

        [TestMethod]
        public void SetCell()
        {
            var builder = new LevelBuilder();
            builder.SetSize(10);

            // Randzellen dürfen nicht geändert werden
            builder.SetCell(0, 0, CellType.Start);
            var maze = builder.GetMaze();
            var cell = maze.Cells.First(c => c.X == 0 && c.Y == 0);
            Assert.AreEqual(CellType.Wall, cell.Type); // Jetzt Wall

            // Eine innere Zelle darf geändert werden
            builder.SetCell(1, 1, CellType.Start);
            var innerCell = maze.Cells.First(c => c.X == 1 && c.Y == 1);
            Assert.AreEqual(CellType.Start, innerCell.Type);
        }


        [TestMethod]
        public void SaveLoad()
        {
            var builder = new LevelBuilder();
            builder.SetSize(10);

            // Randzelle bleibt Wall
            builder.SetCell(0, 0, CellType.Start);

            // Innere Zelle
            builder.SetCell(1, 1, CellType.Start);

            var maze = builder.GetMaze();
            Assert.IsNotNull(maze);

            var fileInfo = new FileInfo(testFilePath);
            builder.Save(fileInfo);

            var builder2 = new LevelBuilder();
            builder2.Load(fileInfo);
            var maze2 = builder2.GetMaze();
            Assert.IsNotNull(maze2);

            // Randzelle bleibt Wall
            var loadedEdgeCell = maze2.Cells.First(c => c.X == 0 && c.Y == 0);
            Assert.AreEqual(CellType.Wall, loadedEdgeCell.Type);

            // Innere Zelle bleibt Start
            var loadedInnerCell = maze2.Cells.First(c => c.X == 1 && c.Y == 1);
            Assert.AreEqual(CellType.Start, loadedInnerCell.Type);
        }

        [TestMethod]
        public void SaveLoad_KeepsKeyAndDoorColours()
        {
            var builder = new LevelBuilder();
            builder.SetSize(5);
            builder.SetCell(1, 1, CellType.Key, KeyColor.Purple);
            builder.SetCell(2, 1, CellType.Door, KeyColor.Blue);
            builder.SetCell(3, 1, CellType.Path, KeyColor.Blue); // colour only counts for keys and doors

            var fileInfo = new FileInfo(testFilePath);
            builder.Save(fileInfo);
            var loaded = new LevelBuilder();
            loaded.Load(fileInfo);

            KeyColor ColorAt(int x, int y) => loaded.GetMaze().Cells.First(c => c.X == x && c.Y == y).KeyColor;
            Assert.AreEqual(KeyColor.Purple, ColorAt(1, 1));
            Assert.AreEqual(KeyColor.Blue, ColorAt(2, 1));
            Assert.AreEqual(KeyColor.Gold, ColorAt(3, 1));
            Assert.IsFalse(File.ReadAllText(testFilePath).Contains("\"KeyColor\": 0"), "the default colour is not written");
        }


        [TestMethod]
        public void Validity_RequiresReachableTarget()
        {
            var builder = new LevelBuilder();
            bool? lastValid = null;
            builder.MazeValidityChanged += (valid, message) => lastValid = valid;
            builder.SetSize(3); // inner cells 1..3, all walls

            builder.SetCell(1, 1, CellType.Start);
            builder.SetCell(3, 3, CellType.End);
            Assert.AreEqual(false, lastValid); // walls in between

            builder.SetCell(2, 1, CellType.Path);
            builder.SetCell(3, 1, CellType.Path);
            builder.SetCell(3, 2, CellType.Path);
            Assert.AreEqual(true, lastValid);
        }

        [TestMethod]
        public void SetCell_SecondTargetMovesTheFirst()
        {
            var builder = new LevelBuilder();
            builder.SetSize(3);

            builder.SetCell(1, 1, CellType.End);
            builder.SetCell(3, 3, CellType.End);

            var cells = builder.GetMaze().Cells;
            Assert.AreEqual(1, cells.Count(c => c.Type == CellType.End));
            Assert.AreEqual(CellType.End, cells.Single(c => c.X == 3 && c.Y == 3).Type);
            Assert.AreEqual(CellType.Path, cells.Single(c => c.X == 1 && c.Y == 1).Type);
        }

        [TestMethod]
        public void SetMaze_TakesGeneratedMaze()
        {
            var builder = new LevelBuilder();
            bool? lastValid = null;
            builder.MazeValidityChanged += (valid, message) => lastValid = valid;

            builder.SetMaze(MazeGenerator.Generate(21, new Random(5)));

            Assert.AreEqual(21 * 21, builder.GetMaze().Cells.Count);
            Assert.AreEqual(true, lastValid);
        }

        [TestMethod]
        public void UndoRedo_StepsThroughChanges()
        {
            var builder = new LevelBuilder();
            builder.SetSize(5);
            Assert.IsFalse(builder.CanUndo);

            CellType At(int x, int y) => builder.GetMaze().Cells.First(c => c.X == x && c.Y == y).Type;

            builder.Checkpoint();                   // one stroke, two cells
            builder.SetCell(1, 1, CellType.Path);
            builder.SetCell(2, 1, CellType.Path);
            builder.Checkpoint();
            builder.SetSize(3);                     // a new size is undoable too

            Assert.IsTrue(builder.Undo());
            Assert.AreEqual(7 * 7, builder.GetMaze().Cells.Count);
            Assert.AreEqual(CellType.Path, At(2, 1));

            Assert.IsTrue(builder.Undo());
            Assert.AreEqual(CellType.Wall, At(1, 1));
            Assert.AreEqual(CellType.Wall, At(2, 1));
            Assert.IsFalse(builder.Undo());

            Assert.IsTrue(builder.Redo());
            Assert.AreEqual(CellType.Path, At(1, 1));

            builder.Checkpoint();                   // a new change drops what could be redone
            builder.SetCell(3, 3, CellType.Path);
            Assert.IsFalse(builder.CanRedo);
        }

        [TestMethod]
        public void Load_RejectsOversizedMap()
        {
            File.WriteAllText(testFilePath, "[{\"Type\":1,\"X\":100000,\"Y\":100000}]");

            Assert.ThrowsException<InvalidDataException>(() => new LevelBuilder().Load(new FileInfo(testFilePath)));
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (File.Exists(testFilePath))
                File.Delete(testFilePath);
        }

        [TestMethod]
        public void Furniture_StandsOnlyWhereItIsPut()
        {
            var builder = new LevelBuilder();
            builder.SetSize(7);
            for (int y = 1; y <= 5; y++)
                for (int x = 1; x <= 5; x++)
                    builder.SetCell(x, y, CellType.Path);
            builder.SetCell(6, 1, CellType.Path); // a dead end
            builder.SetCell(1, 1, CellType.Start);
            Assert.AreEqual(1, GameLogic.Unchecked(builder.GetMaze().Cells).StartFacing(builder.GetMaze().Cells.First(c => c.Type == CellType.Start)), "to the right is the first open way");
            builder.SetCell(1, 1, CellType.Start, facing: 3);
            builder.SetCell(5, 5, CellType.End);
            var maze = builder.GetMaze().Cells;
            GameLogic Game() => new(maze, furnished: true);
            Assert.AreEqual(0, Game().Furniture.Count, "a drawn room is free");
            Assert.AreEqual(0, Game().HidingSpots.Count, "a drawn dead end has no wardrobe");
            Assert.IsTrue(Game().HallCells.Count == 25 && Game().HallCells.Values.All(k => k == Furniture.None));

            Assert.IsNotNull(Halls.WhyNot(maze, 1, 2, Furniture.Table), "beside a wall");
            Assert.IsNotNull(Halls.WhyNot(maze, 3, 1, Furniture.WardrobeDown), "no wall there");
            Assert.IsNull(Halls.WhyNot(maze, 2, 2, Furniture.Table));
            builder.SetCell(2, 2, CellType.Path, furniture: Furniture.Table);
            Assert.IsNotNull(Halls.WhyNot(maze, 3, 3, Furniture.Books), "too close");
            builder.SetCell(4, 4, CellType.Path, furniture: Furniture.Altar);
            builder.SetCell(3, 1, CellType.Path, furniture: Furniture.WardrobeUp);
            var game = Game();
            Assert.AreEqual(2, game.Furniture.Count);
            Assert.AreEqual((0, -1), game.HidingSpots[(3, 1)]);
            Assert.IsTrue(game.HallCells.Values.All(k => k == Furniture.Altar), "an altar makes the room a stone chamber");
            Assert.IsNotNull(game.GetPathToGoal());

            // Kept in the file, undone with the rest, and gone when their room or wall goes
            var file = new FileInfo(Path.GetTempFileName());
            builder.Save(file);
            var other = new LevelBuilder();
            other.Load(file);
            file.Delete();
            Assert.AreEqual(3, other.GetMaze().Cells.First(c => c.Type == CellType.Start).Facing);
            CollectionAssert.AreEqual(maze.Select(c => c.Furniture).ToArray(), other.GetMaze().Cells.Select(c => c.Furniture).ToArray());
            builder.Checkpoint();
            builder.SetCell(3, 3, CellType.Wall);
            Assert.AreEqual(0, Game().Furniture.Count);
            builder.Undo();
            maze = builder.GetMaze().Cells;
            Assert.AreEqual(2, Game().Furniture.Count);
        }

        [TestMethod]
        public void Restore_BringsBackWhatWasThereBefore()
        {
            var builder = new LevelBuilder();
            builder.SetSize(5);
            Cell Cell() => builder.GetMaze().Cells.First(c => (c.X, c.Y) == (2, 2));
            builder.SetCell(2, 2, CellType.Path);
            builder.SetCell(2, 2, CellType.Key, KeyColor.Blue);
            builder.SetCell(2, 2, CellType.Door, KeyColor.Gold);
            builder.SetCell(2, 2, CellType.Wall);
            builder.Checkpoint();
            builder.Restore(2, 2);
            Assert.AreEqual(CellType.Door, Cell().Type, "below the wall");
            builder.Undo();
            Assert.AreEqual(CellType.Wall, Cell().Type);
            foreach (var type in new[] { CellType.Door, CellType.Path, CellType.Wall, CellType.Wall })
            {
                builder.Restore(2, 2);
                Assert.AreEqual(type, Cell().Type);
            }

            // Nothing known, as in a loaded maze: thing, floor, wall, and the floor again
            builder.SetMaze(builder.GetMaze().Cells.Select(c => new Cell { X = c.X, Y = c.Y, Type = (c.X, c.Y) == (2, 2) ? CellType.Start : c.Type }).ToList());
            foreach (var type in new[] { CellType.Path, CellType.Wall, CellType.Path })
            {
                builder.Restore(2, 2);
                Assert.AreEqual(type, Cell().Type);
            }
        }

        /// <summary>
        /// Start on the ground, stairs to the right, the goal on the floor above.
        /// </summary>
        private static LevelBuilder TwoFloors()
        {
            var builder = new LevelBuilder();
            builder.SetSize(9);
            builder.SetCell(1, 1, CellType.Start);
            builder.SetStairs(3, 1, 1, 0);
            builder.SetCell(7, 1, CellType.End, level: 1);
            return builder;
        }

        [TestMethod]
        public void Stairs_JoinTheFloors()
        {
            var builder = TwoFloors();
            Cell At(int x, int y) => builder.GetMaze().Cells.First(c => (c.X, c.Y) == (x, y));
            bool valid = false;
            builder.MazeValidityChanged += (ok, _) => valid = ok;
            Assert.IsTrue(At(2, 1).Type == CellType.Path && At(2, 1).Level == 0 && At(6, 1).Type == CellType.Path && At(6, 1).Level == 1, "both ends are opened");
            builder.CheckMazeValidity();
            Assert.IsTrue(valid);

            builder.SetCell(7, 1, CellType.End, level: 0);
            Assert.IsFalse(valid, "a wall as high as a floor is in between");
            builder.SetCell(7, 1, CellType.End, level: 1);
            builder.Restore(4, 1);
            Assert.IsTrue(Enumerable.Range(3, 3).All(x => At(x, 1).Type == CellType.Wall && At(x, 1).Stairs == null), "stairs go as a whole");
            Assert.IsFalse(valid);

            for (int x = 3; x < 6; x++)
                builder.SetCell(x, 1, CellType.Path);
            builder.SetStairs(3, 1, 1, 0);
            Assert.IsTrue(valid);
            builder.SetCell(4, 1, CellType.Key);
            Assert.IsTrue(At(3, 1).Stairs == null && At(5, 1).Stairs == null, "without its middle it is no stairs");
            builder.SetStairs(3, 1, 1, 0);
            builder.Restore(5, 1);
            Assert.IsTrue(At(3, 1).Type == CellType.Path && At(4, 1).Type == CellType.Key && At(5, 1).Type == CellType.Path, "what was there before");

            Assert.IsNotNull(LevelBuilder.WhyNoStairs(builder.GetMaze().Cells, 7, 1, 1, 0), "no room to arrive");
            Assert.IsNotNull(LevelBuilder.WhyNoStairs(builder.GetMaze().Cells, 3, 1, 1, Cell.MaxLevel));
            Assert.ThrowsException<InvalidOperationException>(() => builder.SetStairs(1, 1, 0, 0));
        }

        [TestMethod]
        public void Floors_AreSavedAndLoaded()
        {
            var builder = TwoFloors();
            // A hall that the second and the third floor look into
            for (int y = 4; y < 9; y++)
                for (int x = 1; x < 6; x++)
                    builder.SetCell(x, y, CellType.Path, level: x < 4 ? 0 : x == 4 ? 1 : 2);
            builder.SetCell(2, 6, CellType.Path, furniture: Furniture.Table);
            builder.Save(new FileInfo(testFilePath));
            var loaded = new LevelBuilder();
            loaded.Load(new FileInfo(testFilePath));
            string Looks(LevelBuilder one) => string.Join(" ", one.GetMaze().Cells.Select(c => (c.X, c.Y, c.Type, c.Furniture, c.Level, c.Floor, c.Top, c.Stairs)));
            Assert.AreEqual(Looks(builder), Looks(loaded));
            var cells = loaded.GetMaze().Cells.ToDictionary(c => (c.X, c.Y));
            Assert.AreEqual((1, 2), cells[(5, 1)].Stairs);
            Assert.AreEqual(0, cells[(2, 6)].Top, "two levels are what every hall has");
            loaded.SetCell(4, 6, CellType.Path, level: 2);
            Assert.AreEqual(3, cells[(2, 6)].Top, "open up to the floor beside it");
            Assert.AreEqual(Furniture.Table, cells[(2, 6)].Furniture);
            loaded.SetCell(1, 5, CellType.Path, level: 1);
            Assert.AreEqual(Furniture.None, cells[(2, 6)].Furniture, "a table needs even floor around it");

            // What is no stairs or no level in a file does no harm
            File.WriteAllText(testFilePath, File.ReadAllText(testFilePath).Replace("\"Stairs\": 4", "\"Stairs\": 99").Replace("\"Level\": 2", "\"Level\": 2000000"));
            loaded.Load(new FileInfo(testFilePath));
            Assert.IsTrue(loaded.GetMaze().Cells.All(c => c.Stairs == null && c.Level <= Cell.MaxLevel));
        }

        [TestMethod]
        public void SetMaze_TakesATower()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var tower = Tower.Generate(4, 4, 2, new Random(seed));
                var game = new GameLogic(tower, furnished: true);
                var builder = new LevelBuilder();
                bool valid = false;
                builder.MazeValidityChanged += (ok, _) => valid = ok;
                builder.SetMaze(tower);
                Assert.IsTrue(valid);
                var after = new GameLogic(builder.GetMaze().Cells, furnished: true);
                CollectionAssert.AreEquivalent(game.Furniture.ToArray(), after.Furniture.ToArray(), $"seed {seed}");
                CollectionAssert.AreEquivalent(tower.Where(c => c.Type != CellType.Wall).Select(c => (c.X, c.Y, c.Level, c.Stairs, game.TopOf(c))).ToArray(),
                    builder.GetMaze().Cells.Where(c => c.Type != CellType.Wall).Select(c => (c.X, c.Y, c.Level, c.Stairs, after.TopOf(c))).ToArray(), $"seed {seed}");
            }
        }

        [TestMethod]
        public void SetMaze_KeepsWhatTheGameWouldPutThere()
        {
            var map = MazeGenerator.Generate(21, new Random(3), locks: 1, halls: 3);
            var before = new GameLogic(map, furnished: true);
            var builder = new LevelBuilder();
            builder.SetMaze(map);
            var after = new GameLogic(builder.GetMaze().Cells, furnished: true);
            Assert.IsTrue(before.Furniture.Count > 0 && before.HidingSpots.Count > 0);
            CollectionAssert.AreEquivalent(before.Furniture.ToArray(), after.Furniture.ToArray());
            CollectionAssert.AreEquivalent(before.HidingSpots.ToArray(), after.HidingSpots.ToArray());
        }
    }
}
