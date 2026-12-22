using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The torch burns down. Lighters lie on the floor of the maze, with one of them it burns like new.
/// </summary>
public partial class Main
{
    private const float BurnSeconds = 120, WeakSeconds = 30; // how long it burns; how long before the end it gets weaker
    private const float LighterCells = 40, LighterReach = 0.85f; // cells per lighter; how close the player has to be
    private const float RelightSeconds = 1.3f, SparkAt = 0.75f, DarkAmbient = 0.6f, Ambient = 0.05f, Ember = 0.09f;

    private float fuel = BurnSeconds; // seconds left
    private float eyes;               // 0..1: used to the dark
    private float relight = -1;       // seconds since the player bent for a lighter; -1 = does not
    private Node3D? taken;            // the lighter in the hand
    private Vector3 takenFrom;
    private readonly List<Node3D> lighters = new();
    private Random lighterPlaces = new();

    private bool BurnsDown => options["torch"] > 0;

    /// <summary>
    /// How strong the torch burns: 1 until near the end, 0 = out.
    /// </summary>
    private float Strength => fuel <= 0 ? 0 : Mathf.Lerp(0.3f, 1, Math.Min(1, fuel / WeakSeconds));

    private static readonly StandardMaterial3D Brass = new() { AlbedoColor = new Color("c79a4b"), Metallic = 0.75f, Roughness = 0.35f, EmissionEnabled = true, Emission = new Color("4a3312"), EmissionEnergyMultiplier = 0.35f };
    private static readonly StandardMaterial3D Steel = new() { AlbedoColor = new Color("8a8680"), Metallic = 0.8f, Roughness = 0.4f };
    private static readonly ShaderMaterial Glint = new() { Shader = GD.Load<Shader>("res://glint.gdshader") };

    private void LayLighters()
    {
        fuel = BurnSeconds;
        (eyes, relight, taken) = (0, -1, null);
        lighters.Clear();
        lighterPlaces = checkFolder == null ? new Random() : new Random(1); // of its own, so the mazes of the checks stay as they are
        int count = Math.Max(2, Mathf.RoundToInt(game.Map.Count(c => c.Type != CellType.Wall) / LighterCells));
        for (int i = 0; i < count; i++)
        {
            var lighter = Lighter();
            level.AddChild(lighter);
            Lay(lighter, behindDoors: i % 2 == 1);
            lighter.Visible = BurnsDown;
            lighters.Add(lighter);
        }
    }

    private Node3D Lighter()
    {
        var lighter = new Node3D();
        MeshInstance3D Part(Mesh mesh, Material material, Vector3 at)
        {
            var part = new MeshInstance3D { Mesh = mesh, MaterialOverride = material, Position = at };
            lighter.AddChild(part);
            return part;
        }
        Part(new BoxMesh { Size = new Vector3(0.05f, 0.06f, 0.02f) }, Brass, new Vector3(0, 0.03f, 0));
        Part(new BoxMesh { Size = new Vector3(0.03f, 0.022f, 0.013f) }, Steel, new Vector3(-0.005f, 0.071f, 0)); // around the wick
        Part(new CylinderMesh { TopRadius = 0.008f, BottomRadius = 0.008f, Height = 0.01f, RadialSegments = 10 }, Steel, new Vector3(0.016f, 0.07f, 0)).Rotation = new Vector3(Mathf.Pi / 2, 0, 0);
        Part(new BoxMesh { Size = new Vector3(0.05f, 0.026f, 0.02f) }, Brass, new Vector3(0.042f, 0.068f, 0)).Rotation = new Vector3(0, 0, -1.9f); // the lid hangs open
        var glint = Part(new QuadMesh { Size = Vector2.One * 0.3f }, Glint, new Vector3(0.01f, 0.09f, 0));
        glint.Name = "Glint";
        glint.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        glint.SetInstanceShaderParameter("own", (float)lighters.Count * 1.7f);
        return lighter;
    }

    /// <summary>
    /// Puts a lighter beside a wall, far from the player and from the other ones.
    /// </summary>
    /// <param name="behindDoors">Also where the player cannot get yet.</param>
    private void Lay(Node3D lighter, bool behindDoors = false)
    {
        var way = new Queue<(int x, int y)>(new[] { (game.Player.X, game.Player.Y) });
        var reached = new HashSet<(int x, int y)>(way);
        while (way.TryDequeue(out var at))
            foreach (var next in new[] { (at.x + 1, at.y), (at.x - 1, at.y), (at.x, at.y + 1), (at.x, at.y - 1) })
                if (cells.TryGetValue(next, out var cell) && (behindDoors ? cell.Type != CellType.Wall : game.IsPassable(cell)) && reached.Add(next))
                    way.Enqueue(next);

        var others = lighters.Where(l => l != lighter).Select(l => new Vector2(l.Position.X, l.Position.Z)).Append(new Vector2(x, z)).ToList();
        var spots = (from at in reached
                     where cells[at].Type == CellType.Path && !maze.Wardrobes.ContainsKey(at) && !game.Furniture.ContainsKey(at)
                     from side in new[] { (x: 1, y: 0), (x: -1, y: 0), (x: 0, y: 1), (x: 0, y: -1) }
                     where cells.TryGetValue((at.x + side.x, at.y + side.y), out var wall) && wall.Type == CellType.Wall
                     select new Vector2(at.x + 0.5f + side.x * 0.27f, at.y + 0.5f + side.y * 0.27f)).ToList();
        if (spots.Count == 0) // a tiny maze of one's own
            spots.Add(new Vector2(game.Player.X + 0.5f, game.Player.Y + 0.5f));
        // The best of a few: spread out, but not the same place every time
        var spot = Enumerable.Range(0, 6).Select(_ => spots[lighterPlaces.Next(spots.Count)]).MaxBy(s => others.Min(o => o.DistanceTo(s)));
        lighter.Rotation = new Vector3(0, (float)lighterPlaces.NextDouble() * Mathf.Tau, 0);
        Rest(lighter, new Vector3(spot.X, 0, spot.Y));
    }

    private static void Rest(Node3D lighter, Vector3 at)
    {
        lighter.Position = at;
        lighter.Scale = Vector3.One;
        var glint = lighter.GetNode<Node3D>("Glint");
        (glint.Visible, glint.Scale) = (true, Vector3.One);
    }

    /// <summary>
    /// The lighter within reach, if the torch has use for it.
    /// </summary>
    private Node3D? LighterNear() => game.PlayerHidden || relight >= 0 || fuel > BurnSeconds * 0.9f ? null
        : lighters.Where(l => Distance(l) < LighterReach && InSight(l.Position.X, l.Position.Z)).MinBy(Distance);

    private void TakeLighter(Node3D lighter)
    {
        (relight, taken, takenFrom) = (0, lighter, lighter.Position);
        effects.Play("torch_light");
    }

    /// <summary>
    /// The ghost was faster: the lighter stays where it was.
    /// </summary>
    private void DropLighter()
    {
        if (taken != null)
            Rest(taken, takenFrom);
        (relight, taken, grab.Much) = (-1, null, 0);
    }

    /// <summary>
    /// Every frame while the player plays: burns down, or is lit again.
    /// </summary>
    private void BurnTorch(float dt)
    {
        if (!BurnsDown)
            fuel = BurnSeconds;
        else if (!game.PlayerHidden && relight < SparkAt) // turned down in a hiding place
        {
            bool burnt = fuel > 0;
            fuel = Math.Max(0, fuel - dt);
            if (burnt && fuel <= 0)
            {
                effects.Play("torch_out");
                Say("Your torch went out. The dark hides you a little.");
            }
        }
        if (relight < 0 || taken == null)
            return;

        // The left hand brings it up from the floor to the head of the torch and goes down again
        float before = relight;
        relight += dt;
        var turn = new Basis(Vector3.Up, -yaw);
        var low = camera.Position + turn * new Vector3(-0.1f, -0.42f, -0.3f);
        var fire = lantern.Position + turn * new Vector3(-0.055f, -0.05f, 0.02f);
        float up = Mathf.SmoothStep(0, 0.3f, relight), to = Mathf.SmoothStep(0.25f, 0.65f, relight) * (1 - Mathf.SmoothStep(0.95f, RelightSeconds, relight));
        var hand = low.Lerp(fire, to);
        taken.Position = takenFrom.Lerp(hand, up) - new Vector3(0, 0.03f * up, 0);
        taken.Rotation = new Vector3(0, Mathf.LerpAngle(taken.Rotation.Y, -yaw, up), 0);
        grab = (hand, Mathf.SmoothStep(0.1f, 0.3f, relight) * (1 - Mathf.SmoothStep(1.1f, RelightSeconds, relight)));
        taken.Scale = Vector3.One * Mathf.Lerp(1, 0.6f, up);
        var flame = taken.GetNode<Node3D>("Glint"); // in the hand the glint is the little flame
        (flame.Visible, flame.Scale) = (relight is > 0.5f and < 1.05f, Vector3.One * 0.6f);
        if (before < SparkAt && relight >= SparkAt)
        {
            fuel = BurnSeconds;
            Rumble(0.2f, 0.15f);
        }
        if (relight < RelightSeconds)
            return;
        // ponytail: a used lighter turns up somewhere else, so nobody is left in the dark for good
        Lay(taken);
        (relight, taken) = (-1, null);
    }

    /// <summary>
    /// The light of the torch around 1. The weaker, the more it flickers; just lit it flares up.
    /// </summary>
    private float TorchLight()
    {
        float strength = Strength, flare = relight >= SparkAt ? 1 - Mathf.SmoothStep(SparkAt, RelightSeconds, relight) : 0;
        return strength * Mathf.Pow(Flicker(time), 1 + 2.5f * (1 - strength)) * (1 + 0.5f * flare);
    }

    /// <summary>
    /// Without the torch the eyes slowly get used to the dark: just enough to find the way.
    /// </summary>
    private void SeeInTheDark(float dt)
    {
        float dark = 1 - Mathf.SmoothStep(0, 0.45f, Strength);
        eyes = Mathf.MoveToward(eyes, dark, dt * (dark > eyes ? 0.4f : 2));
        environment.AmbientLightEnergy = Mathf.Lerp(Ambient, DarkAmbient, eyes);
    }
}
