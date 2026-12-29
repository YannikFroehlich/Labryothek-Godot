using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// Furnishes a map: bookcases with real depth let into the walls, stone slabs, a plank ceiling on beams and wardrobes.
/// Units: cell (x, y) spans x..x+1 and z = y..y+1, the floor is at 0, the ceiling at <see cref="Height"/>.
/// In a tower everything lies higher by the level of its cell; where the floor drops there is a railing.
/// Halls are twice as high, with a second row of shelves, and each kind has its own furniture and walls.
/// Everything stays behind the wall line (apart from mouldings of a few centimetres), so corridors keep their width.
/// </summary>
public partial class MazeMesh
{
    public const float Height = 2;
    public const int ChunkSize = 4;         // cells; the engine skips chunks out of view or out of the light's reach
    private const float Depth = 0.26f;       // of a bookcase; less than half a wall, so both sides fit
    private const float Side = 0.03f, Board = 0.025f, Plinth = 0.1f, Top = 1.9f;
    private const int Shelves = 4, PanelPercent = 8;
    public const float WardrobeDepth = 0.4f, WardrobeWidth = 0.9f, WardrobeHeight = 1.78f;
    private const float SetIn = 0.19f; // of the wardrobe into the wall; more, and who hides in it would stand in the next cell

    private static readonly (int dx, int dz)[] Directions = { (0, -1), (1, 0), (0, 1), (-1, 0) };
    public static readonly StandardMaterial3D Wood = Photographed("dark_wood", new Color(0.85f, 1.05f, 1.1f), 0.9f);
    // Not everything is made of the same tree: walls, floors, handrails and beams (the quiet grain comes from tools/calm_wood.py)
    private static readonly StandardMaterial3D Panel = Photographed("dark_wood", new Color("664c3c"), 1.1f, 0.5f, color: "calm_wood");
    private static readonly StandardMaterial3D Oak = Photographed("dark_wood", new Color("b8935f"), 1.3f, 0.7f, color: "calm_wood");
    private static readonly StandardMaterial3D Polished = Photographed("dark_wood", new Color("4a1c14"), 2.6f, 0.3f, 0.55f, "calm_wood");
    private static readonly StandardMaterial3D Timbers = Photographed("dark_wood", new Color(0.62f, 0.82f, 1), 1.4f, 1.5f);
    public static readonly StandardMaterial3D Stone = Photographed("stone_tiles_02", new Color(0.88f, 0.83f, 0.76f), 0.75f, 1.2f, 0.7f);
    private static readonly StandardMaterial3D Brass = new() { AlbedoColor = new Color("b08a3c"), Metallic = 0.9f, Roughness = 0.35f };

    /// <summary>
    /// The sky over the observatory. Main lets a star fall in it.
    /// </summary>
    public static ShaderMaterial Dome => dome ??= new() { Shader = GD.Load<Shader>("res://dome.gdshader") };
    private static ShaderMaterial StarFloor => starFloor ??= new() { Shader = GD.Load<Shader>("res://starfloor.gdshader") };
    private static ShaderMaterial? dome, starFloor;

    private readonly Dictionary<(int, int), Cell> cells;
    private readonly (int x, int y)? only; // the one chunk of a model
    private readonly GameLogic game;
    private Furniture? hall; // the kind of hall the current cell belongs to
    private Random random = new(0);
    private Carpenter carpenter = null!;
    private Books books = null!, lying = null!;
    private readonly List<(Rect2 area, MultiMeshInstance3D books)> shelves = new(); // per chunk
    private readonly List<(int Index, Vector3 At)> loose = new(); // books of this chunk that may fall
    private const int LoosePercent = 30, ShelfWebPercent = 5, CornerWebPercent = 45, CorridorWebPercent = 14;
    private readonly List<Vector3> hiding = new(); // corners of the bookcases' backs: what lies behind them need not be drawn
    private const float BookShadowRange = 2.5f;    // cells; farther away the shadows of single books cannot be told apart

    public Decor Decor { get; }

    /// <summary>
    /// A gap in a bookcase for a key or a lighter: where that lies on the board, which way it looks, and where one stands before it.
    /// </summary>
    public sealed record Nook(Vector3 Place, Basis Turn, Vector3 Front);

    public List<Nook> Nooks { get; } = new();
    private readonly HashSet<(int x, int y, int dx, int dz)> nookWalls = new(); // seen from these cells

    /// <summary>
    /// Which walls get one: beside every key, and now and then along the corridors.
    /// </summary>
    /// <param name="always">A cell that needs one, too.</param>
    private void ChooseNooks((int x, int y)? always)
    {
        foreach (var cell in game.Map.Where(c => c.Type is CellType.Key or CellType.Path && c.Stairs == null && !game.HidingSpots.ContainsKey((c.X, c.Y)) && !game.Furniture.ContainsKey((c.X, c.Y))
                                                 && !(game.HallCells.TryGetValue((c.X, c.Y), out var kind) && kind == Furniture.Altar)))
        {
            var chance = new Random(cell.X * 92821 + cell.Y * 68917);
            bool wanted = cell.Type == CellType.Key || (cell.X, cell.Y) == always;
            var sides = Directions.Where(d => !OpenAt(cell.X + d.dx, cell.Y + d.dz, cell.Level)).ToList();
            if (sides.Count > 0 && (wanted || chance.Next(100) < 20))
                nookWalls.Add((cell.X, cell.Y, sides[^1].dx, sides[^1].dz));
        }
    }

    /// <summary>
    /// The floor space of each wardrobe, by its cell: (x, z) as a Rect2.
    /// </summary>
    public Dictionary<(int, int), (Rect2 Area, Vector3 Inside, Vector3 Front, float Yaw, WardrobeDoors Doors)> Wardrobes { get; } = new();

    public sealed class WardrobeDoors
    {
        public const float SwingSeconds = 0.45f;

        /// <summary>
        /// Where a hand takes hold of a door: the knob outside, the edge of the same board inside.
        /// </summary>
        public Vector3 Handle(bool left, bool inside) =>
            (left ? Left : Right).GlobalTransform * new Vector3(left ? 0.418f : -0.418f, 0.82f, inside ? -0.035f : 0.02f);
        public required Node3D Left, Right;
        public bool Open;    // where they swing to
        public float Opened; // 0..1
    }

    public void SwingDoors(float dt)
    {
        foreach (var doors in Wardrobes.Values.Select(w => w.Doors))
        {
            float to = doors.Open ? 1 : 0;
            if (doors.Opened == to)
                continue;
            doors.Opened = Mathf.MoveToward(doors.Opened, to, dt / WardrobeDoors.SwingSeconds);
            float angle = 1.54f * Mathf.SmoothStep(0, 1, doors.Opened); // along the bookcases, not into them
            (doors.Left.Rotation, doors.Right.Rotation) = (new Vector3(0, -angle, 0), new Vector3(0, angle, 0));
        }
    }

    public static (int x, int y) ChunkOf((int x, int y) cell) => (cell.x / ChunkSize, cell.y / ChunkSize);

    /// <param name="only">For the level builder: just this chunk, as a model with low walls and no ceiling.</param>
    /// <param name="lighter">A cell with a place for a lighter.</param>
    public MazeMesh(GameLogic game, Dictionary<(int, int), Cell> cells, Node3D parent, (int x, int y)? only = null, (int x, int y)? lighter = null)
    {
        (this.game, this.cells, level, model, this.only, farthest) = (game, cells, parent, only != null, only, game.Map.Max(c => c.X));
        if (model)
            storey = ModelStorey;
        Decor = new Decor { FromAfar = model, Ground = (x, z) => cells.TryGetValue(((int)x, (int)z), out var cell) ? (float)cell.FloorAt(x, z) : 0 };
        if (!model)
            ChooseNooks(lighter);
        if (model)
            foreach (int _ in Build()) { }
    }

    /// <summary>
    /// Builds it, a few milliseconds at a time.
    /// </summary>
    public IEnumerable<int> Build() => plan != null ? BuildPlan(plan) : BuildCells();

    private IEnumerable<int> BuildCells()
    {
        var parent = level;
        foreach (var chunk in cells.Values.Where(c => only is { } wanted ? ChunkOf((c.X, c.Y)) == wanted : c.Type != CellType.Wall).GroupBy(c => (c.X / ChunkSize, c.Y / ChunkSize)))
        {
            random = new Random(chunk.Key.Item1 * 7919 + chunk.Key.Item2); // the same map always looks the same
            carpenter = new Carpenter(random);
            (books, lying) = (new Books(), new Books(lying: true));
            loose.Clear();
            foreach (var cell in chunk)
            {
                hall = game.HallCells.TryGetValue((cell.X, cell.Y), out var kind) ? kind : null;
                if (model) // a change beside it leaves a cell as it was
                    random = new Random(cell.X * 7919 + cell.Y);
                if (cell.Type == CellType.Wall)
                {
                    LowWall(cell);
                    continue;
                }
                if (cell.Stairs is { } stairs)
                    Steps(cell, stairs.Way, stairs.Part);
                else
                    Floor(cell);
                if (model)
                    Raised(cell);
                else
                    Ceiling(cell);
                foreach (var (dx, dz) in model ? Array.Empty<(int, int)>() : Directions)
                {
                    for (int i = cell.Level; i < game.TopOf(cell); i++)
                    {
                        int level = i;
                        if (!OpenAt(cell.X + dx, cell.Y + dz, level))
                            Wall(cell, dx, dz, (x, y) => OpenAt(x, y, level), level); // also above the ways out
                    }
                    if (OpenAt(cell.X + dx, cell.Y + dz, cell.Level) && cells[(cell.X + dx, cell.Y + dz)].Level < cell.Level && !cell.Joins(cells[(cell.X + dx, cell.Y + dz)]))
                        Railing(cell, dx, dz);
                }
                game.Furniture.TryGetValue((cell.X, cell.Y), out var piece);
                if (((Furniture?)piece).CouchSide() is { } back)
                    Couch(cell, back);
                else if (game.Furniture.ContainsKey((cell.X, cell.Y)))
                    Furnish(new Vector3(cell.X + 0.5f, Base(cell), cell.Y + 0.5f), piece, parent, (game.TopOf(cell) - cell.Level) * Height,
                        large: Enumerable.Range(0, 25).All(i => game.HallCells.ContainsKey((cell.X - 2 + i % 5, cell.Y - 2 + i / 5)) && cells[(cell.X - 2 + i % 5, cell.Y - 2 + i / 5)].Level == cell.Level));
                if (game.HidingSpots.ContainsKey((cell.X, cell.Y)))
                {
                    var (sideX, sideZ) = game.HidingSpots[(cell.X, cell.Y)];
                    var outwards = new Vector3(-sideX, 0, -sideZ);
                    Wardrobe((cell.X, cell.Y), new Vector3(cell.X + 0.5f, Base(cell), cell.Y + 0.5f) - outwards * (0.45f + SetIn), outwards, parent);
                }
                else if (!model && cell.Stairs == null)
                    Corners(cell);
            }
            carpenter.Place(parent);
            var many = books.Build();
            parent.AddChild(many);
            Decor.Loose(many.Multimesh, loose);
            var area = new Rect2(chunk.Key.Item1 * ChunkSize, chunk.Key.Item2 * ChunkSize, ChunkSize, ChunkSize);
            shelves.Add((area, many));
            if (lying.Count > 0)
            {
                shelves.Add((area, lying.Build()));
                parent.AddChild(shelves[^1].books);
            }
            yield return 0;
        }

        if (model)
        {
            if (Decor.HasCandles)
                parent.AddChild(Decor);
            else
                Decor.Free();
            yield break;
        }
        AddOccluder(parent);
        parent.AddChild(Decor);
    }

    private void AddOccluder(Node3D parent)
    {
        var occluder = new ArrayOccluder3D();
        occluder.SetArrays(hiding.ToArray(), Enumerable.Range(0, hiding.Count / 4)
            .SelectMany(i => new[] { 0, 1, 2, 0, 2, 3 }.Select(corner => i * 4 + corner)).ToArray());
        parent.AddChild(new OccluderInstance3D { Occluder = occluder });
    }

    /// <summary>
    /// Only the books around the player throw shadows: drawing thousands of them once more for the lantern is expensive.
    /// </summary>
    public void UpdateShadows(float x, float z)
    {
        foreach (var (area, many) in shelves)
        {
            var wanted = area.Grow(BookShadowRange).HasPoint(new Vector2(x, z))
                ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            if (many.CastShadow != wanted)
                many.CastShadow = wanted;
        }
    }

    private bool Open(int x, int y) => cells.TryGetValue((x, y), out var cell) && cell.Type != CellType.Wall;

    /// <summary>
    /// Whether there is air in a cell on this level.
    /// </summary>
    private bool OpenAt(int x, int y, int level) => Open(x, y) && cells[(x, y)] is var cell && cell.Level <= level && level < game.TopOf(cell);

    private float Base(Cell cell) => cell.Level * storey;

    private float Between(float from, float to) => from + (to - from) * random.NextSingle();

    // ---- The model of the level builder ----

    public const float ModelHeight = 0.52f, ModelStorey = 0.6f; // a wall, and from one floor to the next
    private readonly bool model;
    private readonly float storey = Height;

    /// <summary>
    /// How high the model is in a cell: the floor, or the top of a wall, which is as high as the highest floor beside it needs.
    /// </summary>
    public static float ModelTop(IReadOnlyDictionary<(int, int), Cell> cells, Cell cell) => cell.Type != CellType.Wall
        ? (cell.Level + (cell.Stairs is { } stairs ? (stairs.Part + 0.5f) / Cell.StairCells : 0)) * ModelStorey
        : ModelHeight + ModelStorey * (from dx in new[] { -1, 0, 1 } from dz in new[] { -1, 0, 1 } select cells.GetValueOrDefault((cell.X + dx, cell.Y + dz)))
            .Max(c => c == null || c.Type == CellType.Wall ? 0 : c.Level + (c.Stairs != null ? 1 : 0));

    /// <summary>
    /// What a raised floor of the model stands on, and its edges: a railing where one can look down, or else a board for the wall that is there.
    /// </summary>
    private void Raised(Cell cell)
    {
        if (cell.Level == 0)
            return;
        carpenter.Box(Stone, new Transform3D(Basis.Identity, new Vector3(cell.X, 0, cell.Y)), new(0, -0.1f, 0), new(1, Base(cell) - 0.02f, 1), 0, 0.62f, 0.004f);
        if (cell.Stairs != null)
            return;
        foreach (var (dx, dz) in Directions)
        {
            if (!Open(cell.X + dx, cell.Y + dz) || cells[(cell.X + dx, cell.Y + dz)] is not { } next || next.Level >= cell.Level || cell.Joins(next))
                continue;
            if (OpenAt(next.X, next.Y, cell.Level))
                Railing(cell, dx, dz);
            else
            {
                Vector3 right = new(-dz, 0, dx), outwards = new(-dx, 0, -dz);
                var at = new Transform3D(new Basis(right, Vector3.Up, outwards), new Vector3(cell.X + 0.5f, Base(cell), cell.Y + 0.5f) - outwards * 0.5f - right * 0.5f);
                carpenter.Box(Wood, at, new(0, 0, 0.004f), new(1, ModelHeight, 0.06f), 0, 0.8f, 0.008f);
            }
        }
    }

    /// <summary>
    /// A wall cell as a low block with one row of books on every side that is open.
    /// </summary>
    private void LowWall(Cell cell)
    {
        const float top = 0.045f, foot = 0.06f, low = ModelHeight - top;
        float full = ModelTop(cells, cell), under = full - top;
        bool At(int dx, int dz) => Open(cell.X + dx, cell.Y + dz);
        var corner = new Transform3D(Basis.Identity, new Vector3(cell.X, 0, cell.Y));
        carpenter.Box(Wood, corner, new(At(-1, 0) ? Depth : 0, 0, At(0, -1) ? Depth : 0), new(At(1, 0) ? 1 - Depth : 1, under, At(0, 1) ? 1 - Depth : 1), 1, 0.5f, 0.001f);
        carpenter.Box(Wood, corner, new(0.002f, under, 0.002f), new(0.998f, full, 0.998f), random.Next(2) * 2, Between(0.55f, 0.75f), 0.014f);
        foreach (var (dx, dz) in Directions)
        {
            if (!At(dx, dz))
                continue;
            // Local as in Wall: x from left to right as seen from the open cell, z out of the wall
            Vector3 right = new(dz, 0, -dx), outwards = new(dx, 0, dz);
            var at = new Transform3D(new Basis(right, Vector3.Up, outwards), new Vector3(cell.X + 0.5f, 0, cell.Y + 0.5f) + outwards * 0.5f - right * 0.5f);
            bool leftOpen = At(-dz, dx), rightOpen = At(dz, -dx);
            float left = leftOpen ? Depth : 0, end = rightOpen ? 1 - Depth : 1, shade = Between(0.9f, 1.1f);
            hall = game.HallCells.TryGetValue((cell.X + dx, cell.Y + dz), out var kind) ? kind : null;
            if (rightOpen) // the left one belongs to the side round the corner
                carpenter.Box(hall == Furniture.Altar ? Stone : Wood, at, new(1 - Depth, 0, -Depth), new(1, under, 0), 1, shade * 0.9f, 0.012f);
            var beside = cells[(cell.X + dx, cell.Y + dz)];
            float ground = Base(beside);
            if (beside.Stairs != null) // boards beside the steps
            {
                carpenter.Box(Wood, at, new(left, 0, -Depth), new(end, under, -0.004f), 1, shade * 0.85f, 0.006f);
                continue;
            }
            if (ground > 0)
                carpenter.Box(Wood, at, new(left, 0, -Depth), new(end, ground, -0.004f), 1, shade * 0.7f, 0.001f);
            if (under - ground - low > 0.01f)
                carpenter.Box(Wood, at, new(left, ground + low, -Depth), new(end, under, -0.004f), 1, shade * 0.85f, 0.006f);
            at = at.TranslatedLocal(new Vector3(0, ground, 0));
            if (hall == Furniture.Altar)
            {
                for (int row = 0; row < 2; row++)
                    foreach (var (from, to) in row == 0 ? new[] { (left, 0.5f), (0.5f, end) } : new[] { (left, 0.3f), (0.3f, 0.72f), (0.72f, end) })
                        if (to - from > 0.03f)
                            carpenter.Box(Stone, at, new(from + 0.006f, row * low / 2 + 0.005f, -Depth), new(to - 0.006f, (row + 1) * low / 2 - 0.005f, Between(-0.012f, 0.005f)), 0, Between(0.6f, 0.95f), 0.014f);
                continue;
            }
            carpenter.Box(Wood, at, new(left, 0, -Depth), new(end, foot, 0), 0, shade * 0.9f);
            carpenter.Box(Wood, at, new(left, foot, -Depth), new(left + Side, low, 0), 1, shade);
            carpenter.Box(Wood, at, new(end - Side, foot, -Depth), new(end, low, 0), 1, shade);
            if (!game.HidingSpots.TryGetValue((cell.X + dx, cell.Y + dz), out var side) || side != (-dx, -dz)) // a wardrobe stands before it
                FillShelf(at, left + Side + 0.004f, end - Side - 0.004f, foot);
        }
        hall = null;
    }

    // ---- Walls ----

    private void Wall(Cell cell, int dx, int dz, Func<int, int, bool> open, int level)
    {
        // Local: x from left to right as seen from the corridor, y up, z out of the wall
        var right = new Vector3(-dz, 0, dx);
        var outwards = new Vector3(-dx, 0, -dz);
        var at = new Transform3D(new Basis(right, Vector3.Up, outwards),
                                 new Vector3(cell.X + 0.5f, 0, cell.Y + 0.5f) - outwards * 0.5f - right * 0.5f + Vector3.Up * level * Height);
        bool low = level == cell.Level;

        // Where the wall ends, the bookcase round the corner needs the same space: a solid post stands there instead
        int wallX = cell.X + dx, wallY = cell.Y + dz;
        bool leftCorner = open(wallX + dz, wallY - dx), rightCorner = open(wallX - dz, wallY + dx);
        float left = leftCorner ? Depth : 0, end = rightCorner ? 1 - Depth : 1;
        if (rightCorner) // the left one belongs to the wall round the corner
            Post(at.TranslatedLocal(new Vector3(1 - Depth, 0, -Depth)));

        foreach (var (cornerX, cornerY) in new[] { (left, 0f), (end, 0f), (end, Height), (left, Height) })
            hiding.Add(at * new Vector3(cornerX, cornerY, -Depth - 0.01f));

        float shade = Between(0.85f, 1.1f);
        if (hall == Furniture.Altar && !(low && game.HidingSpots.TryGetValue((cell.X, cell.Y), out var against) && against == (dx, dz)))
        {
            Masonry(at, left, end);
            if (random.Next(100) < 60)
                Painting(at, left, end, !low);
            return;
        }
        bool niche = low && game.HidingSpots.TryGetValue((cell.X, cell.Y), out var side) && side == (dx, dz);
        bool plain = cell.Stairs != null || cell.Type == CellType.Door; // no shelf to look past the door, none that a step would cut
        bool nook = low && nookWalls.Contains((cell.X, cell.Y, dx, dz)) && !niche && !plain;
        if (!nook && !niche && !plain && Special(cell, (wallX, wallY), at, left, end, shade, level))
            return;
        if (!niche)
            carpenter.Box(Wood, at, new(left, 0, -0.06f), new(end, Plinth, 0.015f), 0, shade * 0.9f);
        carpenter.Box(Wood, at, new(left, Top, -0.06f), new(end, Top + 0.06f, 0.02f), 0, shade, 0.008f);
        carpenter.Box(Wood, at, new(left, Top + 0.05f, -0.06f), new(end, Height, 0.045f), 0, shade, 0.012f);

        if (niche) // room for the wardrobe instead of books
            carpenter.Box(Wood, at, new(left, 0, -Depth), new(end, Top + 0.05f, -Depth + 0.02f), 1, shade * 0.6f, 0.001f);
        else if (nook)
            Bookcase(at, left, end, shade, -1, nook: true);
        else if (plain || random.Next(100) < PanelPercent)
        {
            Panelling(at, left, end, shade);
            if (low && cell.Stairs != null)
                Handrail(cell, at);
        }
        else
        {
            // Now and then somebody has lit a candle between the books
            var glow = at * new Vector3(0.5f, 1, 0.12f);
            bool candle = cell.Type == CellType.Path && cell.Stairs == null && random.Next(100) < 35 && Decor.RoomForCandles(glow);
            Bookcase(at, left, end, shade, candle ? random.Next(1, 3) : -1);
        }
    }

    /// <summary>
    /// Cobwebs under the ceiling and candles on the floor, where two walls meet; now and then a web right across the corridor.
    /// </summary>
    private void Corners(Cell cell)
    {
        var middle = new Vector3(cell.X + 0.5f, Base(cell), cell.Y + 0.5f);
        for (int i = 0; i < 4; i++)
        {
            var ((ax, az), (bx, bz)) = (Directions[i], Directions[(i + 1) % 4]);
            if (Open(cell.X + ax, cell.Y + az) || Open(cell.X + bx, cell.Y + bz))
                continue;
            Vector3 a = new(-ax, 0, -az), b = new(-bx, 0, -bz), corner = middle - (a + b) * 0.47f; // away from the walls
            if (random.Next(100) < CornerWebPercent)
            {
                float size = Between(0.35f, 0.6f);
                corner.Y = middle.Y + 1.88f;
                Decor.Web(corner - Vector3.Up * size * 0.35f, a * size + Vector3.Up * size * 0.3f, b * size + Vector3.Up * size * 0.3f, Vector3.Down * 0.07f, random.NextSingle());
                if (random.Next(2) == 0)
                    Decor.Web(corner, a * size * 1.1f, Vector3.Down * size * 1.2f + b * 0.03f, b * 0.05f, random.NextSingle());
                Decor.Web(corner, b * size * 0.8f, Vector3.Down * size + a * 0.03f, a * 0.05f, random.NextSingle());
            }
            corner.Y = middle.Y;
            var glow = corner + (a + b) * 0.16f + Vector3.Up * 0.32f;
            if (cell.Type == CellType.Path && !Couches.ContainsKey((cell.X, cell.Y)) && random.Next(100) < 40 && Decor.RoomForCandles(glow))
                Decor.Candles(new[] { (0.05f, 0.05f), (0.13f, 0.04f), (0.045f, 0.125f), (0.1f, 0.11f) }.Take(random.Next(2, 5))
                    .Select(p => (corner + a * (p.Item1 + Between(-0.01f, 0.01f)) + b * (p.Item2 + Between(-0.01f, 0.01f)), Between(0.05f, 0.2f))).ToList(), glow);
        }

        bool alongX = !Open(cell.X, cell.Y - 1) && !Open(cell.X, cell.Y + 1), alongZ = !Open(cell.X - 1, cell.Y) && !Open(cell.X + 1, cell.Y);
        if (alongX == alongZ || cell.Type == CellType.Door || random.Next(100) >= CorridorWebPercent)
            return;
        Vector3 across = alongX ? Vector3.Back : Vector3.Right, along = alongX ? Vector3.Right : Vector3.Back;
        foreach (int side in new[] { -1, 1 })
        {
            float wide = Between(0.45f, 0.7f); // high enough to walk under
            Decor.Web(middle + across * side * 0.48f + along * side * 0.02f + Vector3.Up * 1.9f, across * -side * wide, Vector3.Down * Between(0.3f, 0.5f), along * side * 0.08f, random.NextSingle());
        }
    }

    /// <summary>
    /// Bare stone blocks, every other row shifted by half a block.
    /// </summary>
    /// <param name="hole">Left out for a window, in whole rows.</param>
    private void Masonry(Transform3D at, float left, float right, (float Left, float Right, int From, int To)? hole = null)
    {
        const int rows = 6;
        const float high = Height / rows, joint = 0.006f;
        for (int row = 0; row < rows; row++)
            foreach (var (low, up) in hole is { } gap && row >= gap.From && row < gap.To ? new[] { (left, gap.Left), (gap.Right, right) } : new[] { (left, right) })
            {
                carpenter.Box(Stone, at, new(low, row * high, -0.1f), new(up, (row + 1) * high, -0.03f), 0, 0.3f, 0); // mortar
                for (float x = Mathf.Floor(left * 2) / 2 - row % 2 * 0.25f; x < right; x += 0.5f)
                {
                    float from = Math.Max(x, low), to = Math.Min(x + 0.5f, up);
                    if (to - from > 0.03f)
                        carpenter.Box(Stone, at, new(from + joint, row * high + joint, -0.08f), new(to - joint, (row + 1) * high - joint, Between(-0.012f, 0.01f)), 0, Between(0.55f, 0.95f), 0.014f);
                }
            }
    }

    /// <summary>
    /// A painting in a heavy frame, seldom straight; the ones high up are larger. None comes twice before all of them were there.
    /// </summary>
    /// <param name="left">Its piece of the wall reaches from here to <paramref name="right"/>; the frame stays well inside.</param>
    private void Painting(Transform3D at, float left, float right, bool high)
    {
        const int upright = 12; // four portraits the shader paints, then the eight upright ones of gemaelde.png and its four lying ones
        order ??= Enumerable.Range(0, upright + 4).OrderBy(_ => random.Next()).ToArray();
        int kind = order[painted++ % order.Length];
        bool lies = kind >= upright;
        float tall = (high ? Between(0.8f, 1.05f) : Between(0.5f, 0.66f)) * (lies ? 0.8f : 1), w = tall * (lies ? 0.667f : 0.375f), h = tall / 2, rim = 0.045f;
        if (lies && !high && w > 0.24f)
            (w, h) = (0.24f, 0.18f); // the pieces of a wall are not much wider
        float turn = Between(-0.05f, 0.05f), room = (right - left) / 2 - 0.1f - rim - h * Mathf.Abs(turn);
        if (w > room)
            (w, h) = (room, h * room / w);
        if (h < 0.12f)
            return; // too small to be one
        tall = 2 * h;
        var hung = at * new Transform3D(new Basis(Vector3.Back, turn), new Vector3((left + right) / 2, high ? Between(0.85f, 1) : Between(1.05f, 1.15f), 0.012f));
        foreach (int side in new[] { -1, 1 })
        {
            var (low, up) = (Math.Min(side * w, side * (w + rim)), Math.Max(side * w, side * (w + rim)));
            carpenter.Box(Wood, hung, new(low, -h - rim, 0), new(up, h + rim, 0.035f), 1, 0.5f, 0.012f);
            var (inner, outer) = (Math.Min(side * (w - 0.008f), side * (w + 0.004f)), Math.Max(side * (w - 0.008f), side * (w + 0.004f)));
            carpenter.Box(Brass, hung, new(inner, -h, 0), new(outer, h, 0.026f), 1, 0.55f, 0.003f);
            (low, up) = (Math.Min(side * h, side * (h + rim)), Math.Max(side * h, side * (h + rim)));
            carpenter.Box(Wood, hung, new(-w - rim, low, 0), new(w + rim, up, 0.034f), 0, 0.5f, 0.012f);
            (inner, outer) = (Math.Min(side * (h - 0.008f), side * (h + 0.004f)), Math.Max(side * (h - 0.008f), side * (h + 0.004f)));
            carpenter.Box(Brass, hung, new(-w, inner, 0), new(w, outer, 0.026f), 0, 0.55f, 0.003f);
        }
        var canvas = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2 * w, tall), Material = Portrait }, Transform = hung.TranslatedLocal(new Vector3(0, 0, 0.012f)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        canvas.SetInstanceShaderParameter("kind", (float)kind);
        canvas.SetInstanceShaderParameter("own", random.NextSingle());
        level.AddChild(canvas);
        Paintings.Add(hung);
    }

    /// <summary>
    /// Where the paintings hang, for the check.
    /// </summary>
    public List<Transform3D> Paintings { get; } = new();

    private static readonly ShaderMaterial Portrait = PaintingsLook();
    private int painted;
    private int[]? order;

    private static ShaderMaterial PaintingsLook()
    {
        var look = new ShaderMaterial { Shader = GD.Load<Shader>("res://portrait.gdshader") };
        var sheet = Sounds.Picture("gemaelde");
        sheet.GenerateMipmaps();
        look.SetShaderParameter("sheet", ImageTexture.CreateFromImage(sheet));
        return look;
    }
    private readonly Node3D level;

    private void Post(Transform3D at)
    {
        float shade = Between(0.9f, 1.05f);
        if (hall == Furniture.Altar)
        {
            for (int i = 0; i < 5; i++)
                carpenter.Box(Stone, at, new(-0.01f, i * Height / 5 + 0.004f, -0.01f), new(Depth + 0.02f, (i + 1) * Height / 5 - 0.004f, Depth + 0.02f), 0, shade * Between(0.7f, 1), 0.015f);
            return;
        }
        carpenter.Box(Wood, at, new(0, 0, 0), new(Depth, Height, Depth), 1, shade, 0.015f);
        carpenter.Box(Wood, at, new(-0.005f, 0, -0.005f), new(Depth + 0.02f, 0.14f, Depth + 0.02f), 0, shade * 0.9f, 0.012f);
        carpenter.Box(Wood, at, new(-0.005f, Top, -0.005f), new(Depth + 0.025f, Height, Depth + 0.025f), 0, shade, 0.012f);
    }

    private bool moves; // the bookcase being built is one that moves

    /// <summary>
    /// A bookcase that fills a whole cell of a corridor: books on two sides, on its z axis. Its foot is at the origin.
    /// </summary>
    public Node3D Block()
    {
        (carpenter, books, moves) = (new Carpenter(random), new Books(), true);
        foreach (var at in new[] { new Transform3D(Basis.Identity, new Vector3(-0.5f, 0, 0.5f)), new Transform3D(new Basis(Vector3.Up, Mathf.Pi), new Vector3(0.5f, 0, -0.5f)) })
        {
            float shade = Between(0.85f, 1.1f);
            carpenter.Box(Wood, at, new(0, 0, -0.06f), new(1, Plinth, 0.015f), 0, shade * 0.9f);
            carpenter.Box(Wood, at, new(0, Top, -0.06f), new(1, Top + 0.06f, 0.02f), 0, shade, 0.008f);
            carpenter.Box(Wood, at, new(0, Top + 0.05f, -0.06f), new(1, Height, 0.045f), 0, shade, 0.012f);
            Bookcase(at, 0, 1, shade, -1);
        }
        moves = false;
        var block = new Node3D();
        block.AddChild(new MeshInstance3D { Mesh = carpenter.Build() });
        block.AddChild(books.Build());
        return block;
    }

    private void Bookcase(Transform3D at, float left, float right, float shade, int candleShelf, bool nook = false)
    {
        int nookShelf = nook ? random.Next(1, 3) : -1; // at the height of the chest or a little lower
        Case(at, left, right, shade);
        for (int i = 0; i <= Shelves; i++)
        {
            float y = Plinth + i * (Top - Plinth) / Shelves; // the board's upper side
            carpenter.Box(Wood, at, new(left + Side, y - Board, -Depth), new(right - Side, y, -0.008f), 0, shade * Between(0.9f, 1.1f));
            if (i < Shelves)
            {
                float from = left + Side + 0.004f, to = right - Side - 0.004f;
                if (i == candleShelf)
                {
                    float gap = Between(from + 0.05f, to - 0.25f);
                    FillShelf(at, from, gap, y);
                    Decor.Candles(new[] { (0.05f, -0.07f), (0.11f, -0.11f), (0.13f, -0.05f) }.Take(random.Next(1, 4))
                        .Select(p => (at * new Vector3(gap + p.Item1, y, p.Item2), Between(0.06f, 0.19f))).ToList(), at * new Vector3(gap + 0.09f, y + 0.2f, 0.1f));
                    from = gap + 0.18f;
                }
                if (i == nookShelf)
                {
                    float wide = Math.Min(0.36f, to - from), gap = Between(from, to - wide);
                    FillShelf(at, from, gap, y);
                    from = gap + wide;
                    Nooks.Add(new(at * new Vector3(gap + wide / 2, y, -0.075f), at.Basis, at * new Vector3((left + right) / 2, 0, 0.42f)));
                }
                FillShelf(at, from, to, y);
                if (!moves && random.Next(100) < ShelfWebPercent)
                {
                    bool toLeft = random.Next(2) == 0;
                    float size = Between(0.14f, 0.26f);
                    Decor.Web(at * new Vector3(toLeft ? to : from, y + (Top - Plinth) / Shelves - Board, -0.004f), at.Basis * new Vector3(toLeft ? -size : size, 0, 0),
                              Vector3.Down * size, at.Basis * new Vector3(0, 0, -0.03f), random.NextSingle());
                }
            }
        }
    }

    /// <summary>
    /// Books from left to right: most stand, some lean on their neighbour, some lie in a pile; a few shelves are half empty.
    /// </summary>
    private void FillShelf(Transform3D at, float x, float right, float y)
    {
        double gaps = hall == Furniture.Books ? 0.6 : random.Next(100) switch { < 70 => 0.03, < 90 => 0.25, _ => 0.6 }; // those lie on the heap
        bool afterBook = false;
        while (x < right - 0.02f)
        {
            float roll = random.NextSingle();
            if (roll < gaps)
            {
                x += Between(0.04f, 0.14f);
                afterBook = false;
                continue;
            }

            var size = new Vector3(Between(0.018f, 0.05f), Between(0.25f, 0.37f), Between(0.15f, 0.2f));
            float front = -Between(0.02f, 0.045f); // not lined up perfectly
            if (roll > 0.97f && x + size.Y < right)
            {
                // A pile: lying books, spines to the front
                float height = y;
                for (int i = random.Next(2, 5); i > 0; i--)
                {
                    var lying = new Vector3(Between(0.025f, 0.05f), size.Y * Between(0.85f, 1), size.Z);
                    var flat = new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2).Rotated(Vector3.Up, Between(-0.08f, 0.08f)),
                                               new Vector3(x + size.Y, height, front - 0.02f)); // its foot points right
                    books.Add(at * flat, lying, random);
                    height += lying.X;
                }
                x += size.Y + 0.01f;
                afterBook = false;
                continue;
            }

            float lean = afterBook && roll > 0.9f ? Between(0.1f, 0.22f) : 0;
            float width = size.X * Mathf.Cos(lean) + size.Y * Mathf.Sin(lean);
            if (x + width > right)
                break;
            if (lean == 0 && y > 0.3f && random.Next(100) < LoosePercent)
                loose.Add((books.Count, at * new Vector3(x + width / 2, y, 0.1f)));
            books.Add(at * new Transform3D(new Basis(Vector3.Back, lean), new Vector3(x + size.Y * Mathf.Sin(lean), y, front)), size, random);
            x += width + 0.001f;
            afterBook = true;
        }
    }

    private void Panelling(Transform3D at, float left, float right, float shade)
    {
        const float rail = 0.09f, middle = 0.75f;
        carpenter.Box(Panel, at, new(left, 0, -0.06f), new(right, Top, -0.035f), 1, shade * 0.8f, 0.001f);
        carpenter.Box(Panel, at, new(left, Plinth, -0.05f), new(left + rail, Top, 0), 1, shade);
        carpenter.Box(Panel, at, new(right - rail, Plinth, -0.05f), new(right, Top, 0), 1, shade);
        foreach (var (bottom, top) in new[] { (Plinth, middle), (middle, Top) })
        {
            carpenter.Box(Panel, at, new(left + rail, bottom, -0.05f), new(right - rail, bottom + rail / 2, -0.002f), 0, shade);
            carpenter.Box(Panel, at, new(left + rail, top - rail / 2, -0.05f), new(right - rail, top, -0.002f), 0, shade);
            carpenter.Box(Panel, at, new(left + rail + 0.03f, bottom + 0.08f, -0.05f), new(right - rail - 0.03f, top - 0.08f, -0.008f), 1, shade * 1.1f, 0.008f);
        }
    }

    // ---- Floor and ceiling ----

    private void Floor(Cell cell)
    {
        var at = new Transform3D(Basis.Identity, new Vector3(cell.X, Base(cell), cell.Y));
        carpenter.Box(Stone, at, new(0, -0.1f, 0), new(1, -0.022f, 1), 0, 0.3f, 0); // mortar

        float a = Between(0.38f, 0.62f), b = Between(0.38f, 0.62f), c = Between(0.38f, 0.62f);
        var slabs = random.Next(3) switch
        {
            0 => new[] { new Rect2(0, 0, a, b), new Rect2(a, 0, 1 - a, b), new Rect2(0, b, c, 1 - b), new Rect2(c, b, 1 - c, 1 - b) },
            1 => new[] { new Rect2(0, 0, a, 1), new Rect2(a, 0, 1 - a, b), new Rect2(a, b, 1 - a, 1 - b) },
            _ => new[] { new Rect2(0, 0, 1, a), new Rect2(0, a, b, 1 - a), new Rect2(b, a, 1 - b, 1 - a) }
        };
        const float joint = 0.006f;
        foreach (var slab in slabs)
            carpenter.Box(Stone, at, new(slab.Position.X + joint, -0.06f, slab.Position.Y + joint),
                          new(slab.End.X - joint, Between(-0.007f, 0.003f), slab.End.Y - joint), 0, Between(0.65f, 1.05f), 0.01f);
    }

    private void Ceiling(Cell cell)
    {
        var at = new Transform3D(Basis.Identity, new Vector3(cell.X, game.TopOf(cell) * Height, cell.Y));
        const int planks = 5;
        for (int i = 0; i < planks; i++)
            carpenter.Box(Timbers, at, new(0, Between(0, 0.008f), i / (float)planks + 0.002f), new(1, 0.04f, (i + 1) / (float)planks - 0.002f),
                          0, Between(0.5f, 0.75f), 0.005f);

        // A beam across every passage to the next cell; on the edge of a hall it lies lower and carries the wall above
        bool Beam(int x, int y)
        {
            if (!Open(x, y))
                return false;
            int top = Math.Min(game.TopOf(cell), game.TopOf(cells[(x, y)]));
            at.Origin.Y = top * Height;
            return top > Math.Max(cell.Level, cells[(x, y)].Level);
        }
        if (Beam(cell.X + 1, cell.Y))
            carpenter.Box(Timbers, at, new(0.93f, -0.13f, 0), new(1.07f, 0.02f, 1), 2, Between(0.6f, 0.8f), 0.012f);
        if (Beam(cell.X, cell.Y + 1))
            carpenter.Box(Timbers, at, new(0, -0.13f, 0.93f), new(1, 0.02f, 1.07f), 0, Between(0.6f, 0.8f), 0.012f);
    }

    // ---- Stairs and railings ----

    /// <summary>
    /// One cell of stairs: stone steps with a wooden tread. Their front edges lie on the slope the player walks on.
    /// </summary>
    private void Steps(Cell cell, int way, int part)
    {
        int steps = model ? 3 : 6;
        const float nose = 0.012f;
        float deep = 1f / steps;
        float rise = storey / (Cell.StairCells * steps);
        // Local: x across, z from the lower end to the upper one
        var ahead = new Vector3(Directions[way].dx, 0, Directions[way].dz);
        var at = new Transform3D(new Basis(Vector3.Up.Cross(ahead), Vector3.Up, ahead), new Vector3(cell.X + 0.5f, Base(cell), cell.Y + 0.5f) - ahead * 0.5f);
        for (int i = 0; i < steps; i++)
        {
            float top = (part * steps + i) * rise;
            if (model) // fewer and light ones, to be seen from far away
            {
                carpenter.Box(Stone, at, new(-0.5f, -0.1f, i * deep), new(0.5f, top + rise / 2, (i + 1) * deep), 0, 1.25f, 0.012f);
                carpenter.Box(Wood, at, new(-0.32f, top + rise / 2 - 0.01f, i * deep + 0.02f), new(0.32f, top + rise / 2 + 0.008f, (i + 1) * deep), 0, 1.7f, 0.004f);
                continue;
            }
            carpenter.Box(Stone, at, new(-0.5f, -0.1f, i * deep), new(0.5f, top - 0.02f, (i + 1) * deep + 0.02f), 0, Between(0.6f, 0.85f), 0.006f);
            carpenter.Box(Oak, at, new(-0.5f, top - 0.022f, i * deep - nose), new(0.5f, top, (i + 1) * deep + 0.004f), 0, Between(0.8f, 1.05f), 0.006f);
        }
        // The last riser below the floor up there
        if (part == Cell.StairCells - 1 && !model)
            carpenter.Box(Stone, at, new(-0.5f, storey - Math.Min(0.45f, storey), 1 - 0.004f), new(0.5f, storey - 0.03f, 1.02f), 0, 0.7f, 0.004f);
    }

    public const float RailHeight = 0.52f;

    /// <summary>
    /// Along one side of a cell where it goes down: turned balusters between two rails, and a post at each end.
    /// </summary>
    private void Railing(Cell cell, int dx, int dz)
    {
        Vector3 right = new(-dz, 0, dx), outwards = new(-dx, 0, -dz);
        var at = new Transform3D(new Basis(right, Vector3.Up, outwards), new Vector3(cell.X + 0.5f, Base(cell), cell.Y + 0.5f) - outwards * 0.5f - right * 0.5f);
        const float middle = 0.06f;
        void Bar(float x, float half, float bottom, float top, float shade, float bevel) =>
            carpenter.Box(Wood, at, new(x - half, bottom, middle - half), new(x + half, top, middle + half), 1, shade, bevel);
        float tint = Between(0.85f, 1.05f);
        carpenter.Box(Wood, at, new(0, 0, 0.004f), new(1, 0.035f, 0.115f), 0, tint * 0.8f, 0.008f);
        carpenter.Box(Polished, at, new(0, RailHeight - 0.035f, middle - 0.036f), new(1, RailHeight, middle + 0.036f), 0, tint * 1.1f, 0.014f);
        carpenter.Box(Polished, at, new(0, RailHeight - 0.055f, middle - 0.018f), new(1, RailHeight - 0.03f, middle + 0.018f), 0, tint * 0.9f);
        foreach (float end in new[] { 0.035f, 0.965f })
        {
            Bar(end, 0.033f, 0, RailHeight + 0.03f, tint, 0.008f);
            Bar(end, 0.043f, RailHeight + 0.02f, RailHeight + 0.045f, tint * 1.1f, 0.012f);
        }
        const int many = 7;
        for (int i = 1; i <= many; i++)
        {
            float x = 0.035f + 0.93f * i / (many + 1), shade = tint * Between(0.9f, 1.1f);
            Bar(x, 0.009f, 0.03f, RailHeight - 0.04f, shade, 0.004f);
            Bar(x, 0.016f, 0.12f, 0.25f, shade, 0.012f); // the belly
            Bar(x, 0.014f, 0.34f, 0.37f, shade, 0.008f);
        }
    }

    // ---- Furniture of the halls ----

    private static readonly StandardMaterial3D Iron = new() { AlbedoColor = new Color("1b1a1a"), Metallic = 0.7f, Roughness = 0.6f };
    public const float TableHeight = 0.42f, TableWidth = 0.84f;

    private void Furnish(Vector3 middle, Furniture piece, Node3D parent, float roof, bool large)
    {
        var at = new Transform3D(Basis.Identity, middle);
        MeshInstance3D Put(Mesh mesh, Vector3 place)
        {
            var part = new MeshInstance3D { Mesh = mesh, Position = middle + place, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            parent.AddChild(part);
            return part;
        }
        ShaderMaterial Flat(string shader, float size)
        {
            var look = new ShaderMaterial { Shader = GD.Load<Shader>($"res://{shader}.gdshader") };
            Put(new PlaneMesh { Size = Vector2.One * size, Material = look }, new Vector3(0, 0.008f, 0));
            return look;
        }

        switch (piece)
        {
            case Furniture.Table:
                float rug = large ? 3.7f : 1.95f; // in a large hall everything around the table is larger
                Flat("carpet", rug).SetShaderParameter("size", rug);
                Table(at);
                if (model)
                    break;
                Ring(middle, large ? 0.8f : 0.3f, large ? 2.1f : 1.75f, roof, parent);
                break;

            case Furniture.Altar:
                Flat("rune_circle", 2.9f).SetShaderParameter("glow", new Vector3(1, 0.05f, 0.015f)); // not the golden one of the goal
                carpenter.Box(Stone, at, new(-0.46f, 0, -0.38f), new(0.46f, 0.07f, 0.38f), 0, 0.7f, 0.015f);
                carpenter.Box(Stone, at, new(-0.32f, 0.07f, -0.2f), new(0.32f, 0.38f, 0.2f), 0, 0.6f, 0.02f);
                carpenter.Box(Stone, at, new(-0.42f, 0.38f, -0.28f), new(0.42f, 0.46f, 0.28f), 0, 0.85f, 0.02f);
                Lying(middle + new Vector3(0, 0.46f, 0.02f), 0.15f, new Vector3(0.06f, 0.36f, 0.26f));
                Decor.Candles(new[] { (-0.36f, -0.2f), (-0.31f, 0.19f), (0.36f, -0.19f), (0.33f, 0.2f), (-0.38f, 0.02f) }
                    .Select(p => (middle + new Vector3(p.Item1, 0.46f, p.Item2), Between(0.06f, 0.2f)))
                    .Concat(from sx in new[] { -1, 1 } from sz in new[] { -1, 1 } select (middle + new Vector3(0.41f * sx, 0.07f, 0.33f * sz), Between(0.08f, 0.22f))).ToList(),
                    middle + Vector3.Up * 0.95f, 2.3f);
                if (!model)
                    Ironwork(middle);
                break;

            case Furniture.Books:
                const int many = 150;
                for (int i = 0; i < many; i++)
                {
                    float up = i / (float)many, far = 0.5f * Mathf.Pow(1 - up, 0.8f) * Mathf.Sqrt(random.NextSingle()), way = random.NextSingle() * Mathf.Tau;
                    Lying(middle + new Vector3(far * Mathf.Cos(way), 0.55f * up, far * Mathf.Sin(way)), random.NextSingle() * Mathf.Tau, tilt: 0.45f);
                }
                for (int i = 0; i < 16; i++) // some slid further
                {
                    float far = Between(0.55f, 1.3f), way = random.NextSingle() * Mathf.Tau;
                    Lying(middle + new Vector3(far * Mathf.Cos(way), 0.002f, far * Mathf.Sin(way)), random.NextSingle() * Mathf.Tau);
                }
                break;
        }
    }

    /// <summary>
    /// Under the ceiling of the stone chamber: a wheel of candles on chains, loose chains, and a cage with nobody in it.
    /// </summary>
    private void Ironwork(Vector3 middle)
    {
        const float roof = 2 * Height, wheel = 0.55f, hangs = 2.35f, link = 0.045f;
        var links = new List<Transform3D>();
        void Chain(Vector3 top, Vector3 end)
        {
            var way = end - top;
            int many = (int)(way.Length() / link);
            var along = new Basis(new Quaternion(Vector3.Up, way.Normalized()));
            for (int i = 0; i < many; i++)
                links.Add(new Transform3D(along * new Basis(Vector3.Up, i % 2 * Mathf.Pi / 2) * new Basis(Vector3.Right, Mathf.Pi / 2) * Basis.FromScale(new Vector3(0.62f, 1, 1)), top + way * ((i + 0.5f) / many)));
        }
        void Bar(Vector3 from, Vector3 to, float thick)
        {
            var way = to - from;
            var at = new Transform3D(new Basis(new Quaternion(Vector3.Up, way.Normalized())), from);
            carpenter.Box(Iron, at, new(-thick, 0, -thick), new(thick, way.Length(), thick), 1, 1, thick * 0.4f);
        }
        void Hoop(Vector3 centre, float radius, float thick, int parts)
        {
            Vector3 On(int i) => centre + new Vector3(Mathf.Cos(Mathf.Tau * i / parts), 0, Mathf.Sin(Mathf.Tau * i / parts)) * radius;
            for (int i = 0; i < parts; i++)
                Bar(On(i), On(i + 1), thick);
        }

        var hub = middle + Vector3.Up * hangs;
        Hoop(hub, wheel, 0.016f, 20);
        Hoop(hub + Vector3.Up * 0.02f, 0.16f, 0.012f, 10);
        for (int i = 0; i < 4; i++)
        {
            var arm = new Vector3(Mathf.Cos(i * Mathf.Pi / 2 + 0.4f), 0, Mathf.Sin(i * Mathf.Pi / 2 + 0.4f));
            Bar(hub, hub + arm * wheel, 0.012f);
            Chain(hub + Vector3.Up * 0.75f, hub + arm * wheel);
        }
        Chain(middle + Vector3.Up * roof, hub + Vector3.Up * 0.75f);
        Decor.Candles(Enumerable.Range(0, 10).Where(_ => random.Next(5) > 0).Select(i => Mathf.Tau * i / 10)
            .Select(a => (hub + new Vector3(wheel * Mathf.Cos(a), 0.016f, wheel * Mathf.Sin(a)), Between(0.05f, 0.15f))).ToList(), hub + Vector3.Up * 0.25f, 2.4f);

        // The loose ones end above everybody's head, with a hook
        for (int i = 0; i < 7; i++)
        {
            float turn = Mathf.Tau * (i + Between(0, 0.6f)) / 7, far = Between(0.8f, 1.3f);
            var top = middle + new Vector3(far * Mathf.Cos(turn), roof, far * Mathf.Sin(turn));
            var end = top with { Y = Between(1.95f, 3.2f) };
            Chain(top, end);
            Bar(end, end + new Vector3(0, -0.06f, 0), 0.007f);
            Bar(end + new Vector3(0, -0.06f, 0), end + new Vector3(0.035f, -0.085f, 0), 0.007f);
            Bar(end + new Vector3(0.035f, -0.085f, 0), end + new Vector3(0.055f, -0.04f, 0), 0.006f);
        }
        var cage = middle + new Vector3(random.Next(2) == 0 ? 1.02f : -1.02f, 1.95f, random.Next(2) == 0 ? 1.02f : -1.02f);
        const float round = 0.2f, tall = 0.55f;
        foreach (float y in new[] { 0, tall * 0.55f, tall })
            Hoop(cage + Vector3.Up * y, round, 0.009f, 12);
        for (int i = 0; i < 12; i++)
        {
            var foot = cage + new Vector3(Mathf.Cos(Mathf.Tau * i / 12), 0, Mathf.Sin(Mathf.Tau * i / 12)) * round;
            Bar(foot, foot + Vector3.Up * tall, 0.006f);
            if (i % 2 == 0)
                Bar(foot + Vector3.Up * tall, cage + Vector3.Up * (tall + 0.16f), 0.006f);
            if (i < 6)
                Bar(foot, 2 * cage - foot, 0.005f);
        }
        Chain(cage with { Y = roof }, cage + Vector3.Up * (tall + 0.16f));

        var chains = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = links.Count,
            Mesh = new TorusMesh { InnerRadius = 0.021f, OuterRadius = 0.031f, Rings = 10, RingSegments = 5, Material = Iron }
        };
        for (int i = 0; i < links.Count; i++)
            chains.SetInstanceTransform(i, links[i]);
        level.AddChild(new MultiMeshInstance3D { Multimesh = chains });
    }

    /// <summary>
    /// A book lying at the given place (its middle), on a random side.
    /// </summary>
    private void Lying(Vector3 at, float turn, Vector3? wanted = null, float tilt = 0)
    {
        var size = wanted ?? new Vector3(Between(0.025f, 0.05f), Between(0.25f, 0.35f), Between(0.15f, 0.2f));
        var basis = new Basis(Vector3.Up, turn) * new Basis(Vector3.Right, Between(-tilt, tilt)) * new Basis(Vector3.Back, Mathf.Pi / 2 + Between(-tilt, tilt));
        lying.Add(new Transform3D(basis, at + Vector3.Up * size.X / 2 - basis * (size * new Vector3(0.5f, 0.5f, -0.5f))), size, random);
    }

    private void Table(Transform3D at)
    {
        const float w = TableWidth / 2, top = TableHeight, leg = 0.05f;
        const int planks = 5;
        for (int i = 0; i < planks; i++)
            carpenter.Box(Wood, at, new(-w, top - 0.032f, -w + i * 2 * w / planks + 0.001f), new(w, top + Between(-0.002f, 0.001f), -w + (i + 1) * 2 * w / planks - 0.001f), 0, Between(0.8f, 1.05f), 0.005f);
        foreach (int side in new[] { -1, 1 })
        {
            float inner = side * (w - 0.05f), outer = side * (w - 0.05f - 0.02f);
            var (low, high) = (Math.Min(inner, outer), Math.Max(inner, outer));
            carpenter.Box(Wood, at, new(-w + 0.06f, top - 0.075f, low), new(w - 0.06f, top - 0.03f, high), 0, 0.8f);
            carpenter.Box(Wood, at, new(low, top - 0.075f, -w + 0.06f), new(high, top - 0.03f, w - 0.06f), 2, 0.8f);
            foreach (int other in new[] { -1, 1 })
            {
                var foot = at.TranslatedLocal(new Vector3(side * (w - 0.06f), 0, other * (w - 0.06f)));
                carpenter.Box(Wood, foot, new(-leg / 2, 0, -leg / 2), new(leg / 2, top - 0.03f, leg / 2), 1, 0.85f, 0.008f);
                carpenter.Box(Wood, foot, new(-leg * 0.7f, 0, -leg * 0.7f), new(leg * 0.7f, 0.04f, leg * 0.7f), 1, 0.75f, 0.01f);
            }
        }

        // Somebody was reading here
        var on = at.Origin + Vector3.Up * top;
        float height = 0;
        for (int i = random.Next(3, 6); i > 0; i--)
        {
            Lying(on + new Vector3(-0.24f, height, -0.2f), Between(-0.3f, 0.3f), new Vector3(0.04f, 0.27f, 0.19f));
            height += 0.04f;
        }
        Lying(on + new Vector3(0.05f, 0, 0.18f), Between(1, 2));
        Lying(on + new Vector3(0.27f, 0, -0.02f), Between(-0.6f, 0.6f));
        Decor.Candles(new[] { (0.12f, -0.26f), (0.2f, -0.3f), (0.17f, -0.21f) }.Select(p => (on + new Vector3(p.Item1, 0, p.Item2), Between(0.05f, 0.17f))).ToList(), on + new Vector3(0.1f, 0.35f, -0.15f), 1.5f);
    }

    // ---- Wardrobes ----


    /// <summary>
    /// A wardrobe on one side of its cell, half set into the wall, so there is room to walk past. The louvres are real slats: from
    /// the inside you look out between them.
    /// </summary>
    /// <param name="key">Its name in <see cref="Wardrobes"/>.</param>
    /// <param name="back">The middle of its back, on the floor.</param>
    private void Wardrobe((int, int) key, Vector3 back, Vector3 outwards, Node3D parent)
    {
        var right = Vector3.Up.Cross(outwards);
        // Local: x across, z from the back (0) to the doors
        var at = new Transform3D(new Basis(right, Vector3.Up * (model ? 0.5f : 1), outwards), back);
        const float w = WardrobeWidth / 2, d = WardrobeDepth, h = WardrobeHeight, t = 0.025f;
        const float shade = 0.75f;

        carpenter.Box(Wood, at, new(-w, 0.06f, 0), new(w, h, 0.015f), 1, shade * 0.7f);
        carpenter.Box(Wood, at, new(-w, 0, 0), new(-w + t, h, d - t), 1, shade);
        carpenter.Box(Wood, at, new(w - t, 0, 0), new(w, h, d - t), 1, shade);
        carpenter.Box(Wood, at, new(-w, 0.06f, 0), new(w, 0.09f, d - t), 0, shade);
        carpenter.Box(Wood, at, new(-w - 0.01f, 0, 0), new(w + 0.01f, 0.07f, d + 0.005f), 0, shade * 0.9f, 0.01f);
        carpenter.Box(Wood, at, new(-w - 0.01f, h - 0.05f, 0), new(w + 0.01f, h, d + 0.01f), 0, shade, 0.01f);
        carpenter.Box(Wood, at, new(-w - 0.03f, h, 0), new(w + 0.03f, h + 0.04f, d + 0.03f), 0, shade * 1.1f, 0.015f);

        const float bottom = 0.075f, top = h - 0.055f, split = 0.62f, stile = 0.06f;
        var body = carpenter;
        var place = new Node3D { Transform = at };
        parent.AddChild(place);
        var leaves = new List<Node3D>();
        foreach (float x0 in new[] { -w + 0.002f, 0.002f })
        {
            // Each door is a piece of its own and turns round its outer edge
            var hinge = new Vector3(x0 < 0 ? -w : w, 0, d);
            carpenter = new Carpenter(random);
            at = new Transform3D(Basis.Identity, -hinge);
            float x1 = x0 + w - 0.004f;
            carpenter.Box(Wood, at, new(x0, bottom, d - t), new(x0 + stile, top, d), 1, shade * 1.1f);
            carpenter.Box(Wood, at, new(x1 - stile, bottom, d - t), new(x1, top, d), 1, shade * 1.1f);
            foreach (float y in new[] { bottom, split - stile / 2, top - stile })
                carpenter.Box(Wood, at, new(x0 + stile, y, d - t), new(x1 - stile, y + stile, d - 0.001f), 0, shade * 1.05f);
            carpenter.Box(Wood, at, new(x0 + stile, bottom, d - t), new(x1 - stile, split, d - 0.017f), 1, shade * 0.8f, 0.001f);
            carpenter.Box(Wood, at, new(x0 + stile + 0.02f, bottom + stile + 0.02f, d - 0.02f), new(x1 - stile - 0.02f, split - stile / 2 - 0.02f, d - 0.003f), 1, shade * 1.15f, 0.006f);

            for (float y = split + 0.055f; y < top - stile - 0.01f; y += 0.052f)
            {
                var slat = at * new Transform3D(new Basis(Vector3.Right, 0.6f), new Vector3(0, y, d - t / 2)); // rain would run off outside
                carpenter.Box(Wood, slat, new(x0 + stile, -0.004f, -0.017f), new(x1 - stile, 0.004f, 0.017f), 0, shade * Between(1, 1.2f), 0.002f);
            }

            float knob = x0 < 0 ? x1 - stile / 2 : x0 + stile / 2;
            carpenter.Box(Brass, at, new(knob - 0.012f, 0.78f, d), new(knob + 0.012f, 0.86f, d + 0.004f), 1, 1, 0.003f);
            carpenter.Box(Brass, at, new(knob - 0.01f, 0.81f, d), new(knob + 0.01f, 0.83f, d + 0.03f), 1, 1, 0.008f);
            var leaf = new MeshInstance3D { Mesh = carpenter.Build(), Position = hinge };
            place.AddChild(leaf);
            leaves.Add(leaf);
        }
        (carpenter, at) = (body, place.Transform);

        Vector3 one = at * new Vector3(-w, 0, 0), other = at * new Vector3(w, 0, d);
        var area = new Rect2(one.X, one.Z, 0, 0).Expand(new Vector2(other.X, other.Z));
        Wardrobes[key] = (area, at * new Vector3(0, 0, d * 0.4f), at * new Vector3(0, 0, d + 0.33f), Mathf.Atan2(outwards.X, -outwards.Z),
            new WardrobeDoors { Left = leaves[0], Right = leaves[1] });
    }

    // ---- Materials ----

    /// <summary>
    /// A surface out of noise: stretched along the grain it is wood, unstretched it is stone. The same noise gives the relief.
    /// </summary>
    private static StandardMaterial3D Grained(string dark, string medium, string light, Vector3 scale, float frequency, float roughness, float relief)
    {
        var noise = new FastNoiseLite
        {
            Seed = 7, Frequency = frequency, FractalOctaves = 5, FractalGain = 0.6f,
            DomainWarpEnabled = true, DomainWarpAmplitude = 12, DomainWarpFrequency = 0.008f
        };
        var colors = new Gradient { Offsets = new[] { 0.1f, 0.5f, 0.9f }, Colors = new[] { new Color(dark), new Color(medium), new Color(light) } };
        var (painted, rough) = (new ImageTexture(), new ImageTexture());
        Main.Elsewhere(() => // like NoiseTexture2D, but that would hold up the main thread, or the end of the game
        {
            const int size = 512;
            using var grain = noise.GetSeamlessImage(size, size); // a byte for each point
            var shades = Enumerable.Range(0, 256).Select(i => colors.Sample(i / 255f)).Select(c => new[] { (byte)c.R8, (byte)c.G8, (byte)c.B8 }).ToArray();
            using var picture = Image.CreateFromData(size, size, false, Image.Format.Rgb8, grain.GetData().SelectMany(point => shades[point]).ToArray());
            picture.GenerateMipmaps();
            painted.SetImage(picture);
            grain.BumpMapToNormalMap(relief);
            grain.GenerateMipmaps();
            rough.SetImage(grain);
            return true;
        });
        return new StandardMaterial3D
        {
            AlbedoTexture = painted,
            NormalEnabled = true,
            NormalTexture = rough,
            Uv1Scale = scale,
            Roughness = roughness,
            VertexColorUseAsAlbedo = true,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
    }
}
