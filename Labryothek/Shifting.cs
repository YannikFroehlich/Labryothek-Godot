using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The library changes: bookcases move while the player does not look (<see cref="ShiftingShelves"/> knows where to). Only in generated mazes.
/// </summary>
public partial class Main
{
    private const int CellsPerShelf = 60;
    private const float ShiftNear = 2.2f, ShiftFar = 9; // cells from the player: close enough to be heard

    private ShiftingShelves? shifting;
    private readonly Dictionary<Cell, Node3D> bookcases = new(); // by the cell they stand in
    private float nextShift;
    private bool shiftTold;
    private Random shiftPlaces = new();
    private AudioStreamPlayer3D rumbling = null!;

    /// <summary>
    /// Builds the maze as if the bookcases were not there, and puts them in.
    /// </summary>
    private IEnumerable<int> BuildMaze(bool generated)
    {
        shiftPlaces = checkFolder == null ? new Random() : new Random(1); // of its own, so the mazes of the checks stay as they are
        shifting = generated && plan == null ? new ShiftingShelves(game, Math.Max(2, game.Map.Count(c => c.Type != CellType.Wall) / CellsPerShelf), shiftPlaces) : null;
        (nextShift, shiftTold) = (shiftPlaces.Next(25, 45), false);
        bookcases.Clear();
        var hidden = shifting?.Standing ?? Array.Empty<Cell>();
        foreach (var cell in hidden)
            cell.Type = CellType.Door; // panelled like at a door: no candles in there, no shelves
        var built = plan != null ? new MazeMesh(plan, level) { Realm = Realm } : new MazeMesh(game, cells, level, lighter: learning ? Tutorial.Lighter : null);
        try
        {
            foreach (int part in built.Build())
                yield return part;
        }
        finally
        {
            if (built.Decor.GetParent() == null) // the game ends before the maze is done
                built.Decor.Free();
        }
        foreach (var cell in hidden)
        {
            cell.Type = CellType.Wall;
            level.AddChild(bookcases[cell] = built.Block());
            PlaceBookcase(cell);
        }
        shelvesInPlan.Clear();
        foreach (var (corridor, block) in plan?.Shelves ?? new())
        {
            level.AddChild(shelvesInPlan[corridor] = built.Block());
            StandShelf(shelvesInPlan[corridor], block);
        }
        level.AddChild(rumbling = new AudioStreamPlayer3D { Bus = Sounds.Effects, MaxDistance = 16, UnitSize = 4 });
        maze = built;
    }

    private void PlaceBookcase(Cell cell)
    {
        bookcases[cell].Position = new Vector3(cell.X + 0.5f, cell.Level * Cell.LevelHeight, cell.Y + 0.5f);
        bookcases[cell].Rotation = new Vector3(0, shifting!.Passage(cell) is (1, 0) ? Mathf.Pi / 2 : 0, 0);
    }

    private void ShiftShelves(float dt)
    {
        if (Guest) // the other one says when
            return;
        if (shifting == null && plan == null || options["shift"] == 0)
            return;
        nextShift -= dt;
        if (nextShift > 0)
            return;
        nextShift = (plan != null ? ShiftInPlan() : ShiftOne()) ? shiftPlaces.Next(35, 70) : 1;
    }

    /// <summary>
    /// Moves a bookcase into a corridor near the player, if there is a place nobody looks at.
    /// </summary>
    private bool ShiftOne()
    {
        if (Ghosts.Any(g => g.Mood is GhostMood.Hunting or GhostMood.Searching)) // no way closes in front of somebody who runs
            return false;
        var here = cells[(game.Player.X, game.Player.Y)];
        double Far(Cell cell) => Math.Sqrt(Math.Pow(cell.X + 0.5 - x, 2) + Math.Pow(cell.Y + 0.5 - z, 2));
        var to = game.Map.Where(c => Far(c) < ShiftFar && c.Level == here.Level && shifting!.Fits(c) && Unseen(c) && !maze.Decor.LightIn(c.X, c.Y)
            && lighters.All(l => FrontOf(l) is var f && ((int)f.X, (int)f.Z) != (c.X, c.Y))).OrderBy(_ => shiftPlaces.Next()).Take(6).ToList(); // a few at a time, or the picture would stop
        foreach (var from in shifting!.Standing.Where(Unseen).OrderBy(_ => shiftPlaces.Next()).Take(1).ToList())
            foreach (var cell in to)
                if (shifting.Move(from, cell))
                {
                    bookcases.Remove(from, out var moved);
                    bookcases[cell] = moved!;
                    PlaceBookcase(cell);
                    game.Ghost?.WayClosed(cell);
                    ShowHint(hintWay != null); // the map knows
                    Shifted(bookcases[cell].Position);
                    return true;
                }
        return false;
    }

    private void Shifted(Vector3 at)
    {
        rumbling.Position = at + Vector3.Up;
        rumbling.Play("shelf_move", (float)GD.RandRange(0.92, 1.06));
        shake = Math.Max(shake, 0.35f);
        Rumble(0.3f, 1.2f);
        if (!shiftTold)
            notice.Show("The shelves are moving", "One way has closed, another one is open");
        shiftTold = true;
    }

    /// <summary>
    /// Neither the player nor the ghost is near this cell, and the player does not see into it.
    /// </summary>
    private bool Unseen(Cell cell)
    {
        var middle = new Vector3(cell.X + 0.5f, cell.Level * Cell.LevelHeight + 1, cell.Y + 0.5f);
        var way = middle - camera.Position;
        if (new Vector2(way.X, way.Z).Length() < ShiftNear || game.Ghost is { } ghost && (ghost.Home == (cell.X, cell.Y) || Math.Abs(ghost.X - middle.X) + Math.Abs(ghost.Z - middle.Z) < ShiftNear))
            return false;
        if (way.Normalized().Dot(-camera.Basis.Z with { Y = 0 }) < -0.1f) // behind the player
            return true;
        var (dx, dy) = shifting!.Passage(cell) ?? (1, 0);
        Vector3 along = new(dx, 0, dy), across = new(dy, 0, dx);
        return !new[] { -0.55f, 0.55f }.Any(a => new[] { -0.45f, 0, 0.45f }.Any(b => InSight(middle + along * a + across * b)));
    }
}
