using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The keys and doors of a maze. Which door a key opens and what the player holds is up to <see cref="GameLogic"/>;
/// this class shows it. Each colour also has a shape: gold = circle, blue = square, purple = diamond.
/// </summary>
public partial class Locks : Node3D
{
    private const float OpenSeconds = 1;
    private const float DoorTop = 1.87f, Hinge = 0.44f;
    private const float KeyholeX = -0.034f, KeyholeHeight = 0.88f, KeyScale = 0.5f; // the lock of the left leaf

    // Unlocking, in seconds: the key is at the lock, in it, turns, the door swings
    private const float KeyThere = 0.65f, KeyIn = 0.9f, TurnFrom = 0.95f, TurnTo = 1.45f, Unlocked = 1.75f; // as in the sound door_unlock, which begins at KeyThere

    private sealed class Door
    {
        public required Cell Cell;
        public Block? Block;      // on a ground plan
        public required Node3D Place, Left, Right;
        public Node3D? Key;       // in its lock
        public float Opened = -1; // -1 = closed, 0..1 = swinging, 1 = open
        public float Side;        // where the player stands: 1 = at the local +z; the leaves swing the other way
    }

    private static readonly Dictionary<KeyColor, StandardMaterial3D> Metals = new()
    {
        [KeyColor.Gold] = Metal("d9a23a"), [KeyColor.Blue] = Metal("3f7fe0"), [KeyColor.Purple] = Metal("9a4fe0")
    };
    private static readonly StandardMaterial3D Iron = new() { AlbedoColor = new Color("2b2a2a"), Metallic = 0.8f, Roughness = 0.55f };

    private readonly GameLogic game;
    private readonly bool model;
    private readonly List<(KeyColor color, Node3D node, Vector3 front)> keys = new();
    private readonly List<Door> doors = new();
    private float time, unlocking;
    private Door? busy;

    /// <summary>
    /// Raised when a door starts to open, with its place.
    /// </summary>
    public event Action<Vector3>? DoorOpens;

    /// <summary>
    /// The key is at the lock: goes in and turns.
    /// </summary>
    public event Action? KeyTurns;

    /// <param name="nooks">Where the keys lie; null = for the level builder: keys that float, and low doors with their sign on top.</param>
    public Locks(GameLogic game, IReadOnlyList<MazeMesh.Nook>? nooks)
    {
        (this.game, model) = (game, nooks == null);
        foreach (var cell in game.Map)
        {
            var middle = new Vector3(cell.X + 0.5f, cell.Level * (model ? MazeMesh.ModelStorey : MazeMesh.Height), cell.Y + 0.5f);
            if (cell.Type == CellType.Key)
                AddKey(cell.KeyColor, middle, nooks?.FirstOrDefault(n => ((int)n.Front.X, (int)n.Front.Z) == (cell.X, cell.Y)));
            else if (cell.Type == CellType.Door)
                AddDoor(cell, middle);
        }
    }

    /// <summary>
    /// On a ground plan. Its doors get cells of their own that are in no map, only to say which key they need.
    /// </summary>
    public Locks(GameLogic game, Plan plan, IReadOnlyList<MazeMesh.Nook> nooks)
    {
        this.game = game;
        foreach (var (at, color) in plan.Keys)
            AddKey(color, new Vector3((float)at.X, 0, (float)at.Z), nooks.MinBy(n => new Vector2(n.Front.X - (float)at.X, n.Front.Z - (float)at.Z).Length()));
        foreach (var block in plan.Doors)
        {
            AddDoor(new Cell { Type = CellType.Door, KeyColor = block.Color!.Value, X = (int)block.At.X, Y = (int)block.At.Z }, new Vector3((float)block.At.X, 0, (float)block.At.Z), Across(block));
            doors[^1].Block = block;
        }
    }

    /// <summary>
    /// How far something is turned that has its z along the way through.
    /// </summary>
    public static float Across(Block block) => Mathf.Atan2((float)block.Way.X, (float)block.Way.Z);

    public Cell DoorOf(Block block) => doors.First(d => d.Block == block).Cell;

    /// <summary>
    /// The key was picked up: every key of its colour vanishes.
    /// </summary>
    public void Take(KeyColor color)
    {
        foreach (var key in keys.Where(k => k.color == color))
            key.node.QueueFree();
        keys.RemoveAll(k => k.color == color);
    }

    /// <summary>
    /// The keys that were not taken yet: where they lie, and the place in front of them.
    /// </summary>
    public IEnumerable<(KeyColor Color, Vector3 At, Vector3 Front)> Keys => keys.Select(k => (k.color, k.node.Position, k.front));

    /// <summary>
    /// A hand has closed around it.
    /// </summary>
    public void Lift(KeyColor color, Vector3 at)
    {
        foreach (var key in keys.Where(k => k.color == color && k.node.Position.DistanceTo(at) < 1))
            key.node.Position = at;
    }

    /// <summary>
    /// A door is being unlocked right now.
    /// </summary>
    public bool Busy => busy != null;

    /// <summary>
    /// Where the player stands and looks meanwhile.
    /// </summary>
    public Vector3 Spot => busy!.Place.Transform * new Vector3(busy.Side * 0.12f, 0, busy.Side * 0.81f); // a little to the right: the left arm is not in the way
    /// <summary>
    /// The left hand of the player: where it holds the key, how much it does, and how far it has turned it.
    /// </summary>
    public (Vector3 At, float Much, float Turn) Hand
    {
        get
        {
            float turn = 1 - Mathf.SmoothStep(TurnFrom, TurnTo, unlocking), away = Mathf.SmoothStep(TurnTo + 0.08f, Unlocked, unlocking);
            var at = busy!.Place.Transform * (busy.Left.Transform * (busy.Key!.Transform * new Vector3(0, 0.2f + 0.16f * away, 0)));
            return (at, Mathf.SmoothStep(0, 0.3f, unlocking) * (1 - 0.6f * away), turn * Mathf.Pi / 2);
        }
    }

    /// <summary>
    /// Which way the bits of the key point, for the check: down, then to the right.
    /// </summary>
    public Vector3 Bits => (busy!.Key!.GlobalBasis * Vector3.Right).Normalized();

    public Vector3 Keyhole => busy!.Place.Transform * new Vector3(KeyholeX, KeyholeHeight, 0);

    /// <summary>
    /// The player puts the key into the lock of this door and turns it; then the door opens.
    /// </summary>
    public void Unlock(Cell cell, Vector3 player)
    {
        var door = doors.First(d => d.Cell == cell);
        if (Busy || door.Opened >= 0)
            return;
        busy = door;
        unlocking = 0;
        door.Side = (door.Place.Transform.AffineInverse() * player).Z > 0 ? 1 : -1;
        door.Key = KeyModel(cell.KeyColor);
        door.Key.Scale = Vector3.One * KeyScale;
        door.Left.AddChild(door.Key); // it stays in the lock and swings with the leaf
        MoveKey(door);
    }

    /// <summary>
    /// Interrupted (the ghost): the door stays shut.
    /// </summary>
    public void Stop()
    {
        busy?.Key!.QueueFree();
        busy = null;
    }

    private void MoveKey(Door door)
    {
        float bring = Mathf.SmoothStep(0, KeyThere, unlocking), push = Mathf.SmoothStep(KeyThere, KeyIn, unlocking);
        float turn = 1 - Mathf.SmoothStep(TurnFrom, TurnTo, unlocking); // from upright, as the keyhole is, to level: outwards, as a left hand turns
        // With the left hand from below, to the front of the keyhole, into it
        var hand = new Vector3(-0.16f * door.Side, -0.34f, 0.46f * door.Side);
        var place = hand.Lerp(new Vector3(0, 0, 0.17f * door.Side), bring) with { Z = door.Side * Mathf.Lerp(Mathf.Lerp(0.46f, 0.17f, bring), 0.085f, push) };
        door.Key!.Position = new Vector3(KeyholeX + Hinge, KeyholeHeight, 0) + place;
        var pointing = new Basis(Vector3.Right, door.Side * Mathf.Pi / 2) * new Basis(Vector3.Up, door.Side > 0 ? 0 : Mathf.Pi); // its tip towards the door, its bits to the right of who stands there when level
        door.Key.Basis = (new Basis(Vector3.Back, -door.Side * Mathf.Pi / 2 * turn) * new Basis(Vector3.Right, 0.5f * door.Side * (1 - bring)) * pointing).Scaled(Vector3.One * KeyScale);
    }

    public void Animate(float dt)
    {
        time += dt;
        foreach (var (_, node, front) in keys)
            if (model)
            {
                node.Rotation = new Vector3(0, time * 1.9f, 0.12f);
                node.Position = front + Vector3.Up * (0.45f + 0.05f * Mathf.Sin(time * 2.1f));
            }

        if (busy is { } door)
        {
            float before = unlocking;
            unlocking += dt;
            MoveKey(door);
            if (before < KeyThere && unlocking >= KeyThere)
                KeyTurns?.Invoke();
            if (unlocking >= Unlocked)
            {
                busy = null;
                game.Unlock(door.Cell);
                if (door.Block != null)
                    door.Block.Open = true;
                door.Opened = 0;
                DoorOpens?.Invoke(door.Place.Position);
            }
        }

        foreach (var open in doors.Where(d => d.Opened is >= 0 and < 1))
        {
            open.Opened = Math.Min(1, open.Opened + dt / OpenSeconds);
            float angle = open.Side * Mathf.Pi / 2 * Mathf.SmoothStep(0, 1, open.Opened);
            open.Left.Rotation = new Vector3(0, angle, 0);
            open.Right.Rotation = new Vector3(0, -angle, 0);
        }
    }

    private static StandardMaterial3D Metal(string color) => new()
    {
        AlbedoColor = new Color(color), Metallic = 0.5f, Roughness = 0.5f,
        EmissionEnabled = true, Emission = new Color(color), EmissionEnergyMultiplier = 0.25f // found in the dark, too
    };

    /// <summary>
    /// The shape of a colour as a flat plate or (hollow) as a ring, standing upright, facing z.
    /// </summary>
    public static Node3D Shape(KeyColor color, float size, float thickness, bool hollow)
    {
        var shape = new Node3D();
        if (color == KeyColor.Gold)
        {
            Mesh round = hollow
                ? new TorusMesh { InnerRadius = size * 0.62f, OuterRadius = size, Rings = 32, RingSegments = 12, Material = Metals[color] }
                : new CylinderMesh { TopRadius = size, BottomRadius = size, Height = thickness, Material = Metals[color] };
            shape.AddChild(new MeshInstance3D { Mesh = round, Rotation = new Vector3(Mathf.Pi / 2, 0, 0) });
            return shape;
        }

        var carpenter = new Carpenter(new Random(0));
        float edge = size * 0.9f, bar = size * 0.3f, half = thickness / 2;
        if (hollow)
            foreach (var (from, to) in new[] { (new Vector2(-edge, -edge), new Vector2(edge, -edge + bar)), (new Vector2(-edge, edge - bar), new Vector2(edge, edge)),
                                               (new Vector2(-edge, -edge), new Vector2(-edge + bar, edge)), (new Vector2(edge - bar, -edge), new Vector2(edge, edge)) })
                carpenter.Box(Metals[color], Transform3D.Identity, new(from.X, from.Y, -half), new(to.X, to.Y, half), 0, 1, 0.003f);
        else
            carpenter.Box(Metals[color], Transform3D.Identity, new(-edge, -edge, -half), new(edge, edge, half), 0, 1, 0.003f);
        shape.AddChild(new MeshInstance3D { Mesh = carpenter.Build() });
        shape.Rotation = new Vector3(0, 0, color == KeyColor.Purple ? Mathf.Pi / 4 : 0);
        return shape;
    }

    private void AddKey(KeyColor color, Vector3 middle, MazeMesh.Nook? nook = null)
    {
        var key = KeyModel(color);
        AddChild(key);
        keys.Add((color, key, nook?.Front ?? middle));
        if (model)
        {
            (key.Position, key.Scale) = (middle, Vector3.One * 1.5f);
            key.AddChild(new OmniLight3D { LightColor = Metals[color].Emission, OmniRange = 2.2f, LightEnergy = 0.7f });
            return;
        }
        // On its side between the books, leaning back a little so its bow can be told; with no bookcase near on the floor
        const float size = 0.72f;
        var turn = nook != null ? nook.Turn * new Basis(Vector3.Right, -0.55f) : new Basis(Vector3.Right, -Mathf.Pi / 2 + 0.05f);
        key.Transform = new Transform3D((turn * new Basis(Vector3.Back, Mathf.Pi / 2 - 0.12f)).Scaled(Vector3.One * size), (nook?.Place ?? middle) + (nook != null ? new Vector3(0, 0.055f, 0) : new Vector3(0, 0.02f, 0)));
        var glint = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One * 0.5f }, MaterialOverride = Main.Glint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(0.03f, 0.17f, 0.02f) };
        glint.SetInstanceShaderParameter("own", (int)color * 2.3f + 0.8f);
        glint.SetInstanceShaderParameter("tint", new Color(color switch { KeyColor.Blue => "8fc0ff", KeyColor.Purple => "d9a8ff", _ => "ffd98a" }));
        key.AddChild(glint);
        key.AddChild(new OmniLight3D { LightColor = Metals[color].Emission, OmniRange = 0.7f, LightEnergy = 0.45f, Position = new Vector3(0, 0.05f, 0.14f) });
    }

    /// <summary>
    /// A big old key, upright: the bow has the shape of its colour.
    /// </summary>
    public static Node3D KeyModel(KeyColor color)
    {
        var key = new Node3D();
        var bow = Shape(color, 0.075f, 0.022f, hollow: true);
        bow.Position = new Vector3(0, 0.14f, 0);
        key.AddChild(bow);

        var metal = Metals[color];
        key.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.013f, BottomRadius = 0.013f, Height = 0.27f, RadialSegments = 16, Material = metal },
            Position = new Vector3(0, -0.06f, 0)
        });
        foreach (float y in new[] { 0.055f, 0.035f }) // rings below the bow
            key.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.01f, OuterRadius = 0.022f, Rings = 20, RingSegments = 8, Material = metal }, Position = new Vector3(0, y, 0)
            });
        var bits = new Carpenter(new Random(0));
        bits.Box(metal, Transform3D.Identity, new(0, -0.19f, -0.008f), new(0.07f, -0.155f, 0.008f), 0, 1, 0.003f);
        bits.Box(metal, Transform3D.Identity, new(0, -0.135f, -0.008f), new(0.05f, -0.11f, 0.008f), 0, 1, 0.003f);
        bits.Box(metal, Transform3D.Identity, new(0.05f, -0.175f, -0.008f), new(0.07f, -0.13f, 0.008f), 1, 1, 0.003f);
        key.AddChild(new MeshInstance3D { Mesh = bits.Build() });
        return key;
    }

    /// <summary>
    /// A double door across the passage: a frame and two leaves of heavy planks with iron bands and the sign of its colour.
    /// </summary>
    private void AddDoor(Cell cell, Vector3 middle, float? turn = null)
    {
        // Across the way through: a door cell lies in a corridor, with walls on two sides
        bool alongX = turn == null && game.Map.Any(c => c.Y == cell.Y && Math.Abs(c.X - cell.X) == 1 && c.Type != CellType.Wall);
        var place = new Node3D { Position = middle, Rotation = new Vector3(0, turn ?? (alongX ? Mathf.Pi / 2 : 0), 0) }; // local z = through the door
        AddChild(place);
        if (model)
        {
            place.Scale = new Vector3(1, 0.45f, 1);
            var sign = Shape(cell.KeyColor, 0.24f, 0.05f, hollow: false);
            (sign.Position, sign.Rotation) = (middle + new Vector3(0, 0.94f, 0), sign.Rotation with { X = -Mathf.Pi / 2 });
            AddChild(sign);
        }

        var random = new Random(cell.X * 31 + cell.Y);
        var frame = new Carpenter(random);
        foreach (float side in new[] { -1f, 1f })
            frame.Box(MazeMesh.Wood, Transform3D.Identity, new(Math.Min(side * 0.54f, side * Hinge), 0, -0.08f), new(Math.Max(side * 0.54f, side * Hinge), 2, 0.08f), 1, 0.8f, 0.01f);
        frame.Box(MazeMesh.Wood, Transform3D.Identity, new(-0.54f, DoorTop, -0.09f), new(0.54f, 2.02f, 0.09f), 0, 0.85f, 0.01f);
        place.AddChild(new MeshInstance3D { Mesh = frame.Build() });

        var door = new Door { Cell = cell, Place = place, Left = Leaf(cell.KeyColor, 1, random), Right = Leaf(cell.KeyColor, -1, random) };
        place.AddChild(door.Left);
        place.AddChild(door.Right);
        doors.Add(door);
    }

    /// <param name="to">Which way the leaf reaches from its hinge: 1 = right.</param>
    private static Node3D Leaf(KeyColor color, int to, Random random)
    {
        const float width = Hinge - 0.003f, half = 0.022f, bottom = 0.012f, top = DoorTop - 0.006f;
        var leaf = new Node3D { Position = new Vector3(-to * Hinge, 0, 0) };
        var carpenter = new Carpenter(random);
        void Box(Material material, float x0, float x1, float y0, float y1, float depth, int grain, float shade, float bevel) =>
            carpenter.Box(material, Transform3D.Identity, new(Math.Min(to * x0, to * x1), y0, -depth), new(Math.Max(to * x0, to * x1), y1, depth), grain, shade, bevel);

        const int planks = 3;
        for (int i = 0; i < planks; i++)
            Box(MazeMesh.Wood, width * i / planks + 0.001f, width * (i + 1) / planks - 0.001f, bottom, top, half, 1, 0.75f + 0.3f * random.NextSingle(), 0.006f);
        foreach (float y in new[] { 0.28f, 1.5f })
        {
            Box(Iron, 0, width * 0.92f, y, y + 0.07f, half + 0.006f, 0, 1, 0.003f);
            for (int nail = 0; nail < 4; nail++)
                Box(Iron, 0.05f + nail * 0.1f, 0.074f + nail * 0.1f, y + 0.023f, y + 0.047f, half + 0.014f, 0, 1, 0.006f);
        }
        Box(Iron, width - 0.05f, width - 0.012f, 0.82f, 1.0f, half + 0.005f, 1, 1, 0.003f); // the lock
        Box(Metals[color], width - 0.04f, width - 0.022f, 0.86f, 0.9f, half + 0.009f, 1, 1, 0.003f);
        leaf.AddChild(new MeshInstance3D { Mesh = carpenter.Build() });

        var sign = Shape(color, 0.095f, 2 * half + 0.03f, hollow: false); // reaches through: seen from both sides
        sign.Position = new Vector3(to * width / 2, 1.2f, 0);
        leaf.AddChild(sign);
        return leaf;
    }
}
