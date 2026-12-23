using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The maze of the level builder as a model on a table: low bookcases, the floor, doors, keys, furniture and the golden book, with
/// a camera to turn, move and zoom. It stands far below the maze of the game, in the same world, so it follows the graphics settings.
/// </summary>
public partial class EditorView : Node3D
{
    private const float FieldOfView = 24, Steep = 1.08f, Flattest = 0.6f, Steepest = 1.5f; // the angles in radians
    private const float PanelShare = 0.125f; // moves the maze to the right of the panel, per unit of distance
    private static readonly Color Gold = new("ffcf4d"), Red = new("ff4a36");
    private static readonly StandardMaterial3D Mark = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = Gold };
    private static readonly StandardMaterial3D Shape = new() { AlbedoColor = new Color(1, 0.8f, 0.3f, 0.6f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
    private static readonly StandardMaterial3D Veil = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1, 0.8f, 0.3f, 0.12f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
    private static readonly StandardMaterial3D Green = new() { AlbedoColor = new Color("4fbf5a"), EmissionEnabled = true, Emission = new Color("3fae4a"), EmissionEnergyMultiplier = 0.7f, Roughness = 0.5f };

    private readonly Camera3D camera = new() { Fov = FieldOfView, Near = 0.5f, Far = 200 };
    private readonly DirectionalLight3D sun = new()
    {
        LightColor = new Color(1, 0.85f, 0.64f), LightEnergy = 2, ShadowEnabled = true, Rotation = new Vector3(-0.95f, 0.65f, 0),
        DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowMaxDistance = 140
    };
    private readonly Dictionary<(int, int), (string looks, Node3D node)> chunks = new();
    private readonly List<Goal> goals = new();
    private readonly List<(Node3D place, PlayerFigure figure)> starts = new();
    private Locks? locks;
    private string locked = ""; // the keys and doors that locks shows
    private readonly MeshInstance3D table = new();
    private int side;           // cells per side
    private HashSet<(int x, int y)> walls = new();
    private Dictionary<(int x, int y), float> heights = new();

    private Vector3 target;
    private float yaw, pitch = Steep, distance = 20;

    private readonly Node3D cursor = new();
    private readonly MeshInstance3D veil = new() { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = Veil };
    private readonly Dictionary<(CellType, KeyColor, Furniture, bool), Node3D> samples = new();

    public EditorView()
    {
        Position = new Vector3(0, -200, 0);
        foreach (var part in new Node[] { camera, sun, table, cursor })
            AddChild(part);
        var frame = new Carpenter(new Random(0));
        foreach (float edge in new[] { -0.5f, 0.5f })
        {
            frame.Box(Mark, Transform3D.Identity, new(-0.52f, 0, edge - 0.02f), new(0.52f, 0.03f, edge + 0.02f), 0);
            frame.Box(Mark, Transform3D.Identity, new(edge - 0.02f, 0, -0.52f), new(edge + 0.02f, 0.03f, 0.52f), 2);
        }
        cursor.AddChild(new MeshInstance3D { Mesh = frame.Build(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        cursor.AddChild(veil);
        cursor.Visible = Visible = false;
    }

    /// <param name="like">The environment of the game: the same picture, only with more light and no fog.</param>
    public void Enter(Godot.Environment like)
    {
        var light = (Godot.Environment)like.Duplicate();
        light.BackgroundColor = new Color("0a0604");
        (light.AmbientLightColor, light.AmbientLightEnergy) = (new Color(0.75f, 0.66f, 0.6f), 0.7f);
        light.VolumetricFogEnabled = false;
        camera.Environment = light;
        Visible = true;
        camera.MakeCurrent();
    }

    // ---- The maze ----

    public ulong LastBuild { get; private set; } // milliseconds, for the check

    /// <summary>
    /// Builds anew what looks different than before: a drawn cell changes only the few cells around it.
    /// </summary>
    public void Show(List<Cell> maze)
    {
        ulong began = Time.GetTicksMsec();
        var game = GameLogic.Unchecked(maze);
        var cells = maze.ToDictionary(c => (c.X, c.Y));
        walls = maze.Where(c => c.Type == CellType.Wall).Select(c => (c.X, c.Y)).ToHashSet();
        heights = maze.ToDictionary(c => (c.X, c.Y), c => MazeMesh.ModelTop(cells, c));
        int size = maze.Max(c => c.X) + 1;
        if (size != side)
        {
            side = size;
            var top = new Carpenter(new Random(2));
            for (int i = 0; i < 6; i++)
                top.Box(MazeMesh.Wood, Transform3D.Identity, new(-0.4f, -0.4f, -0.4f + i * (side + 0.8f) / 6), new(side + 0.4f, -0.1f, -0.4f + (i + 1) * (side + 0.8f) / 6), 0, 0.5f + 0.06f * (i % 3), 0.03f);
            table.Mesh = top.Build();
            Centre();
        }

        string Looks((int x, int y) at) => !cells.TryGetValue(at, out var cell) ? "-"
            : $"{(int)cell.Type}{(game.HallCells.TryGetValue(at, out var hall) ? (int)hall : 9)}{(game.Furniture.TryGetValue(at, out var piece) ? (int)piece : 9)}{(game.HidingSpots.TryGetValue(at, out var side) ? 5 + side.dx + 3 * side.dy : 0)}{cell.Level}{game.TopOf(cell)}{cell.StairsInFile ?? -1}";
        var wanted = cells.Keys.Select(MazeMesh.ChunkOf).ToHashSet();
        foreach (var gone in chunks.Keys.Where(c => !wanted.Contains(c)).ToList())
        {
            chunks[gone].node.QueueFree();
            chunks.Remove(gone);
        }
        foreach (var chunk in wanted)
        {
            const int wide = MazeMesh.ChunkSize;
            string looks = string.Concat(from y in Enumerable.Range(chunk.y * wide - 1, wide + 2) from x in Enumerable.Range(chunk.x * wide - 1, wide + 2) select Looks((x, y)));
            if (chunks.TryGetValue(chunk, out var old))
            {
                if (old.looks == looks)
                    continue;
                old.node.QueueFree();
            }
            var node = new Node3D();
            AddChild(node);
            _ = new MazeMesh(game, cells, node, chunk);
            chunks[chunk] = (looks, node);
        }

        string keys = string.Concat(maze.Where(c => c.Type is CellType.Key or CellType.Door).Select(c => $"{c.X},{c.Y},{c.Level},{c.Type},{c.KeyColor},{Looks((c.X - 1, c.Y))[0]}{Looks((c.X + 1, c.Y))[0]};"));
        if (locks == null || keys != locked)
        {
            locks?.QueueFree();
            AddChild(locks = new Locks(game, model: true));
            locked = keys;
        }
        Put(goals, CellType.End, () => new Goal(), g => g);
        Put(starts, CellType.Start, StartPlace, s => s.place);
        foreach (var (cell, (place, _)) in maze.Where(c => c.Type == CellType.Start).Zip(starts))
            place.Rotation = Facing(game.StartFacing(cell));
        LastBuild = Time.GetTicksMsec() - began;

        void Put<T>(List<T> all, CellType type, Func<T> create, Func<T, Node3D> node)
        {
            var spots = maze.Where(c => c.Type == type).ToList();
            for (int i = 0; i < Math.Max(spots.Count, all.Count); i++)
            {
                if (i == all.Count)
                {
                    all.Add(create());
                    AddChild(node(all[i]));
                }
                node(all[i]).Visible = i < spots.Count;
                if (i < spots.Count)
                    node(all[i]).Position = new Vector3(spots[i].X + 0.5f, heights[(spots[i].X, spots[i].Y)], spots[i].Y + 0.5f);
            }
        }
    }

    /// <summary>
    /// The player stands where the game starts, in a green ring, and looks where the arrow points.
    /// </summary>
    private static (Node3D place, PlayerFigure figure) StartPlace()
    {
        var place = new Node3D();
        var figure = new PlayerFigure();
        place.AddChild(Arrow(Green));
        place.AddChild(figure);
        place.AddChild(new OmniLight3D { Position = new Vector3(0.2f, 1, 0), LightColor = new Color(1, 0.75f, 0.45f), OmniRange = 2.2f, LightEnergy = 0.7f });
        return (place, figure);
    }

    private static Vector3 Facing(int side) => new(0, -side * Mathf.Pi / 2, 0);

    /// <summary>
    /// A ring that points somewhere (up, as long as it is not turned).
    /// </summary>
    private static Node3D Arrow(Material material)
    {
        var both = new Node3D();
        both.AddChild(Ring(material));
        both.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(0.34f, 0.24f, 0.03f), Material = material }, Position = new Vector3(0, 0.03f, -0.56f), Rotation = new Vector3(-Mathf.Pi / 2, 0, 0) });
        return both;
    }

    private static MeshInstance3D Ring(Material material) =>
        new() { Mesh = new TorusMesh { InnerRadius = 0.36f, OuterRadius = 0.43f, Rings = 40, RingSegments = 8, Material = material }, Position = new Vector3(0, 0.02f, 0), Scale = new Vector3(1, 0.5f, 1) };

    public void Animate(float dt)
    {
        locks?.Animate(dt);
        foreach (var goal in goals.Where(g => g.Visible))
            goal.Animate(dt, new Vector3(0, 0, 1000)); // nobody comes close
        foreach (var (_, figure) in starts.Where(s => s.place.Visible))
            figure.Idle(dt, figure.GlobalPosition + new Vector3(0, 0.9f, 3), null);
    }

    // ---- The camera ----

    /// <summary>
    /// The whole maze, seen from the south.
    /// </summary>
    public void Centre()
    {
        (target, yaw, pitch, distance) = (new Vector3(side / 2f, 0, side * 0.52f), 0, Steep, side * 2.35f + 3);
        Aim();
    }

    private void Aim()
    {
        target = target.Clamp(Vector3.Zero, new Vector3(side, 0, side));
        pitch = Mathf.Clamp(pitch, Flattest, Steepest);
        distance = Mathf.Clamp(distance, 6, 100);
        var turn = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, -pitch);
        camera.Transform = new Transform3D(turn, target + turn.Z * distance);
        camera.HOffset = -PanelShare * distance;
    }

    public void Turn(float aside, float up)
    {
        (yaw, pitch) = (yaw + aside, pitch + up);
        Aim();
    }

    /// <param name="way">x = right, y = away from the camera, in parts of what is to be seen.</param>
    public void Move(Vector2 way)
    {
        target += new Basis(Vector3.Up, yaw) * new Vector3(way.X, 0, -way.Y) * distance * 0.6f;
        Aim();
    }

    /// <summary>
    /// Closer or farther; what is under the mouse stays there.
    /// </summary>
    public void Zoom(float factor, Vector2 mouse)
    {
        var before = Ground(mouse);
        distance *= factor;
        Aim();
        if (before is { } was && Ground(mouse) is { } now)
            target += was - now;
        Aim();
    }

    /// <summary>
    /// The place on the floor under a point of the screen.
    /// </summary>
    private Vector3? Ground(Vector2 screen)
    {
        Vector3 from = camera.ProjectRayOrigin(screen) - Position, way = camera.ProjectRayNormal(screen);
        return way.Y > -0.01f ? null : from - way * (from.Y / way.Y);
    }

    // ---- The mouse ----

    /// <summary>
    /// The walls, and how high each cell is, as they are now. The heights are for <see cref="Pick"/>: while a stroke is drawn, the mouse has to find the cells as they were
    /// at its beginning. Otherwise a wall that is dug away would uncover the next one behind it, and so on.
    /// </summary>
    public Dictionary<(int x, int y), float> Heights => heights;
    public HashSet<(int x, int y)> Walls => walls;

    /// <summary>
    /// The cell under a point of the screen: the top or the side of a wall or of a raised floor, or the ground.
    /// </summary>
    public (int x, int y)? Pick(Vector2 screen, Dictionary<(int x, int y), float> standing)
    {
        if (Ground(screen) is not { } end)
            return null;
        var way = camera.ProjectRayNormal(screen);
        float top = standing.Values.Max();
        var start = end - way * (top / -way.Y);
        (int x, int y) Cell(Vector3 at) => (Mathf.FloorToInt(at.X), Mathf.FloorToInt(at.Z));
        int steps = 20 + (int)(start.DistanceTo(end) * 40);
        for (int i = 0; i <= steps; i++)
            if (start.Lerp(end, i / (float)steps) is var at && standing.TryGetValue(Cell(at), out float high) && high > 0 && at.Y <= high)
                return Cell(at);
        var floor = Cell(end);
        return floor.x >= 0 && floor.y >= 0 && floor.x < side && floor.y < side ? floor : null;
    }

    /// <summary>
    /// The middle of a cell on the screen.
    /// </summary>
    public Vector2 Middle(int x, int y) => camera.UnprojectPosition(Position + new Vector3(x + 0.5f, heights[(x, y)], y + 0.5f));

    /// <summary>
    /// Shows what a click would put there; null = the mouse is somewhere else.
    /// </summary>
    /// <param name="stairs">Three cells of stairs that lead up to where <paramref name="facing"/> says.</param>
    /// <param name="fits">False = a click would do nothing: the mark turns red.</param>
    public void Point((int x, int y)? at, CellType tool, KeyColor color, Furniture piece = Furniture.None, bool fits = true, int facing = 0, bool stairs = false)
    {
        cursor.Visible = at != null;
        if (at is not { } cell)
            return;
        bool wall = walls.Contains(cell), rises = tool == CellType.Wall && !wall;
        cursor.Position = new Vector3(cell.x + 0.5f, heights[cell] + (rises ? MazeMesh.ModelHeight : wall ? 0 : 0.01f), cell.y + 0.5f);
        veil.Mesh ??= new BoxMesh();
        (Mark.AlbedoColor, Veil.AlbedoColor) = fits ? (Gold, Gold with { A = 0.12f }) : (Red, Red with { A = 0.25f });
        (veil.Scale, veil.Position) = rises ? (new Vector3(0.98f, MazeMesh.ModelHeight, 0.98f), new Vector3(0, -MazeMesh.ModelHeight / 2, 0)) : (new Vector3(0.98f, 0.012f, 0.98f), new Vector3(0, 0.006f, 0));

        if (tool is not (CellType.Key or CellType.Door))
            color = KeyColor.Gold;
        if (!samples.TryGetValue((tool, color, piece, stairs), out var sample))
        {
            sample = tool switch
            {
                CellType.Key => Locks.KeyModel(color), CellType.Door => Locks.Shape(color, 0.26f, 0.06f, hollow: false),
                CellType.Start => Arrow(Green), CellType.End => Ring(Mark), _ => stairs ? Ramp() : Outline(piece)
            };
            if (tool == CellType.Key)
                (sample.Scale, sample.Position) = (Vector3.One * 2, new Vector3(0, 0.45f, 0));
            else if (tool == CellType.Door)
                (sample.Rotation, sample.Position) = (sample.Rotation with { X = -Mathf.Pi / 2 }, new Vector3(0, 0.1f, 0));
            samples[(tool, color, piece, stairs)] = sample;
            cursor.AddChild(sample);
        }
        foreach (var (kind, node) in samples)
            node.Visible = kind == (tool, color, piece, stairs);
        if (tool == CellType.Start || stairs)
            sample.Rotation = Facing(facing);
    }

    /// <summary>
    /// The room that stairs take, rising upwards on the map.
    /// </summary>
    private static Node3D Ramp()
    {
        const float length = Core.Cell.StairCells;
        var place = new Node3D();
        place.AddChild(new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(length, MazeMesh.ModelStorey, 0.9f), LeftToRight = 1, Material = Shape }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Rotation = new Vector3(0, Mathf.Pi / 2, 0), Position = new Vector3(0, MazeMesh.ModelStorey / 2, 0.5f - length / 2)
        });
        return place;
    }

    /// <summary>
    /// How much room a piece of furniture takes, as a clear block.
    /// </summary>
    private static Node3D Outline(Furniture piece)
    {
        var block = new MeshInstance3D { MaterialOverride = Shape, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        void Box(Vector3 size, Vector3 middle) => (block.Mesh, block.Position) = (new BoxMesh { Size = size }, middle with { Y = size.Y / 2 });
        if (((Furniture?)piece).WardrobeSide() is { } side)
            Box(side.dx == 0 ? new(0.9f, 0.89f, 0.4f) : new(0.4f, 0.89f, 0.9f), new Vector3(side.dx, 0, side.dy) * 0.44f);
        else if (piece == Furniture.Table)
            Box(new(MazeMesh.TableWidth, MazeMesh.TableHeight, MazeMesh.TableWidth), Vector3.Zero);
        else if (piece == Furniture.Altar)
            Box(new(0.92f, 0.46f, 0.76f), Vector3.Zero);
        else if (piece == Furniture.Books)
            (block.Mesh, block.Position) = (new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.5f, Height = 0.55f }, new Vector3(0, 0.275f, 0));
        return block;
    }

    /// <summary>
    /// A side as seen on the screen (0 = up, then clockwise) as a side of the maze, whichever way it is turned.
    /// </summary>
    public int Side(int seen) => Mathf.PosMod(seen - Mathf.RoundToInt(yaw / (Mathf.Pi / 2)), 4);

    /// <summary>
    /// The other way round: a side of the maze as seen on the screen.
    /// </summary>
    public int Seen(int side) => Mathf.PosMod(side + Mathf.RoundToInt(yaw / (Mathf.Pi / 2)), 4);
}
