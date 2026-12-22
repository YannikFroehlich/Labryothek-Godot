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
    }
}
