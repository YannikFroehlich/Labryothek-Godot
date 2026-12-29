using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The torch burns down. Lighters lie in the bookcases of the maze, with one of them it burns like new.
/// </summary>
public partial class Main
{
    private const float BurnSeconds = 120, WeakSeconds = 30; // how long it burns; how long before the end it gets weaker
    private const float LighterCells = 40, LighterReach = 1.0f; // cells per lighter; how close the player has to be
    private const float RelightSeconds = 2.7f, SparkAt = 1.85f, LidOpens = 0.82f, LidShuts = 2.3f, LidOpen = -1.9f, LidShut = 0, DarkAmbient = 0.2f, Mist = 0.04f, DarkMist = 0.012f, Ambient = 0.05f, Ember = 0.09f;

    private float fuel = BurnSeconds; // seconds left
    private float eyes;               // 0..1: used to the dark
    private float relight = -1;       // seconds since the player bent for a lighter; -1 = does not
    private static readonly float[] FlickAt = { 1.05f, 1.38f }; // the wheel is turned; the second time it burns
    private float bow, bowAside, offer, flourish; // 0..1: down to the lighter, turned to it; the torch held out to it; raised once it burns
    private float lighterCurl = 0.95f, lighterThumb; // how the left hand holds the lighter
    private float caughtFire, leftBefore; // how strong the torch still was when it was lit again, and how much of it was left
    private Node3D? taken;            // the lighter in the hand
    private Vector3 takenFrom;
    private readonly List<Node3D> lighters = new();
    private readonly Dictionary<Node3D, Vector3> fronts = new(); // where one stands to reach each of them
    private Random lighterPlaces = new();

    private Vector3 FrontOf(Node3D lighter) => fronts.GetValueOrDefault(lighter, lighter.Position);

    private bool BurnsDown => options["torch"] > 0;

    /// <summary>
    /// How strong the torch burns: 1 until near the end, 0 = out.
    /// </summary>
    private float Strength => fuel <= 0 ? 0 : Mathf.Lerp(0.3f, 1, Math.Min(1, fuel / WeakSeconds));

    private static readonly ShaderMaterial LighterFire = new() { Shader = GD.Load<Shader>("res://torch.gdshader") };
    public static readonly ShaderMaterial Glint = new() { Shader = GD.Load<Shader>("res://glint.gdshader") };

    private void LayLighters()
    {
        fuel = BurnSeconds;
        (eyes, relight, taken, bow, offer, flourish) = (0, -1, null, 0, 0, 0);
        lighters.Clear();
        fronts.Clear();
        diaryPage = null;
        lighterPlaces = checkFolder == null ? new Random() : new Random(1); // of its own, so the mazes of the checks stay as they are
        int count = Math.Max(2, Mathf.RoundToInt((plan == null ? game.Map.Count(c => c.Type != CellType.Wall) : plan.Corridors.Count * 3) / LighterCells));
        if (Nightmare)
            count = Math.Max(1, count / 2);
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
        Node3D Part(string name, string model, Vector3 at)
        {
            var part = MazeMesh.Model(model);
            (part.Name, part.Position) = (name, at);
            lighter.AddChild(part);
            return part;
        }
        Part("Body", "lighter_body", Vector3.Zero);
        Part("Wheel", "lighter_wheel", new Vector3(0.0133f, 0.0665f, 0));
        Part("Lid", "lighter_lid", new Vector3(0.0245f, 0.058f, 0)); // turns about its hinge
        var glint = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One * 0.36f }, MaterialOverride = Glint, Position = new Vector3(0.01f, 0.09f, 0) };
        lighter.AddChild(glint);
        glint.Name = "Glint";
        glint.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        glint.SetInstanceShaderParameter("own", (float)lighters.Count * 1.7f);

        // Its flame and the sparks of the wheel, only when it is used
        var flame = new Node3D { Name = "Flame", Position = new Vector3(-0.0067f, 0.0755f, 0), Visible = false };
        lighter.AddChild(flame);
        var fire = PlayerFigure.FireIn(LighterFire, 0.05f);
        fire.Name = "Fire";
        flame.AddChild(fire);
        flame.AddChild(new OmniLight3D { Name = "Light", LightColor = new Color(1, 0.62f, 0.28f), OmniRange = 1.6f, OmniAttenuation = 1.2f, Position = new Vector3(0, 0.05f, 0.05f) });
        lighter.AddChild(new CpuParticles3D
        {
            Name = "Sparks", Emitting = false, OneShot = true, Explosiveness = 0.95f, Amount = 16, Lifetime = 0.28, Position = new Vector3(0.01f, 0.08f, 0), Direction = new Vector3(-0.4f, 1, 0.1f), Spread = 40,
            Gravity = new Vector3(0, -2.2f, 0), InitialVelocityMin = 0.25f, InitialVelocityMax = 0.75f, ScaleAmountMin = 0.4f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new SphereMesh { Radius = 0.0016f, Height = 0.0032f, RadialSegments = 6, Rings = 3, Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(3, 1.6f, 0.5f) } }
        });
        return lighter;
    }

    /// <summary>
    /// Puts a lighter into a bookcase, far from the player and from the other ones.
    /// </summary>
    /// <param name="behindDoors">Also where the player cannot get yet.</param>
    private void Lay(Node3D lighter, bool behindDoors = false)
    {
        var way = new Queue<(int x, int y)>(new[] { (game.Player.X, game.Player.Y) });
        var reached = new HashSet<(int x, int y)>(way);
        while (way.TryDequeue(out var at))
            foreach (var next in new[] { (at.x + 1, at.y), (at.x - 1, at.y), (at.x, at.y + 1), (at.x, at.y - 1) })
                if (cells.TryGetValue(next, out var cell) && cells[at].Joins(cell) && (behindDoors ? cell.Type != CellType.Wall : game.IsPassable(cell)) && reached.Add(next))
                    way.Enqueue(next);

        bool Free(MazeMesh.Nook nook) => !ForRiddle(nook) && (diaryPage == null || FrontOf(diaryPage).DistanceTo(nook.Front) > 0.3f) && locks.Keys.All(k => k.Front.DistanceTo(nook.Front) > 0.3f) && lighters.All(l => FrontOf(l).DistanceTo(nook.Front) > 0.3f)
            && (plan != null || reached.Contains(((int)nook.Front.X, (int)nook.Front.Z)));
        var others = lighters.Where(l => l != lighter).Select(FrontOf).Append(new Vector3(x, 0, z)).ToList();
        // The best of a few: spread out, but not the same place every time
        var free = maze.Nooks.Where(Free).ToList();
        if (free.Count == 0) // a tiny maze of one's own
        {
            fronts.Remove(lighter);
            Rest(lighter, new Vector3(x + 0.2f, FloorAt(x, z), z));
            return;
        }
        var nook = Enumerable.Range(0, 6).Select(_ => free[lighterPlaces.Next(free.Count)]).MaxBy(n => others.Min(o => o.DistanceTo(n.Front)))!;
        LayInto(lighter, nook);
    }

    private void LayInto(Node3D lighter, MazeMesh.Nook nook)
    {
        fronts[lighter] = nook.Front;
        lighter.Rotation = nook.Turn.GetEuler() + Vector3.Up * (float)(lighterPlaces.NextDouble() - 0.5);
        Rest(lighter, nook.Place + nook.Turn.Z * 0.02f);
    }

    private static void Rest(Node3D lighter, Vector3 at)
    {
        lighter.Position = at;
        lighter.Scale = Vector3.One;
        var glint = lighter.GetNode<Node3D>("Glint");
        glint.Visible = true;
        lighter.GetNode<Node3D>("Lid").Rotation = Vector3.Zero;
        lighter.GetNode<Node3D>("Flame").Visible = false;
    }

    /// <summary>
    /// The lighter within reach, if the torch has use for it.
    /// </summary>
    private Node3D? LighterNear() => game.PlayerHidden || relight >= 0 || fuel > BurnSeconds * 0.9f ? null
        : lighters.Where(l => AtHand(l.Position, FrontOf(l), LighterReach)).MinBy(Distance);

    private void TakeLighter(Node3D lighter)
    {
        (relight, taken, takenFrom) = (0, lighter, lighter.Position);
        effects.Vary("torch_light");
    }

    /// <summary>
    /// The ghost was faster: the lighter stays where it was.
    /// </summary>
    private void DropLighter()
    {
        if (taken != null)
            Rest(taken, takenFrom);
        (relight, taken, grab.Much, bow, offer, flourish) = (-1, null, 0, 0, 0, 0);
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
                effects.Vary("torch_out");
                notice.Show("Your torch went out", "The dark hides you a little. Find a lighter");
            }
        }
        if (relight < 0 || taken == null)
            return;

        // Bends down and takes it; before the chest the wheel is turned, once for nothing, once for a small flame; the torch is held to it and catches
        float before = relight;
        relight += dt;
        float Part(float from, float to) => Mathf.SmoothStep(from, to, relight);
        // Every part of it starts a little after the one before: the eyes, the knees, the arm, the fingers
        float Swing(float from, float to) { float t = Mathf.Clamp((relight - from) / (to - from), 0, 1); return 1 - Mathf.Exp(-5.5f * t) * Mathf.Cos(7.5f * t) * (1 - t); } // goes beyond and comes back
        bow = Mathf.Clamp(1 - (takenFrom.Y - ground) / 0.5f, 0, 1) * Part(0, 0.38f) * (1 - Part(0.47f, 0.98f));
        bowAside = Mathf.Clamp(Mathf.AngleDifference(yaw, Mathf.Atan2(takenFrom.X - x, z - takenFrom.Z)), -1.3f, 1.3f);
        offer = Part(1.42f, 1.76f) * (1 - Part(2.12f, 2.62f)) + 0.3f * Part(0.6f, 1) * (1 - Part(1.42f, 1.76f));
        flourish = Part(2.14f, 2.4f) * (1 - Part(2.4f, RelightSeconds)); // up with it, now that it burns
        var turn = new Basis(Vector3.Up, -yaw);
        float flick = FlickAt.Max(at => Mathf.SmoothStep(at - 0.1f, at, relight) * (1 - Mathf.SmoothStep(at, at + 0.14f, relight)));
        float shaken = Mathf.Sin(Mathf.Clamp((relight - 1.12f) / 0.17f, 0, 1) * Mathf.Tau) * 0.8f; // did not light: a shake, once more
        Vector3 floor = takenFrom + Vector3.Up * 0.02f, chest = camera.Position + turn * new Vector3(-0.085f + 0.008f * shaken, -0.125f - 0.012f * flick, -0.29f),
            fire, low = camera.Position + turn * new Vector3(-0.2f, -0.45f, -0.2f);
        // The torch bends over the small flame; the hand brings it under the rags from below
        var head = lantern.Position - TorchWay(turn) * 0.05f;
        fire = head + new Vector3(0, -0.118f, 0) + turn * new Vector3(-0.012f, 0, 0.034f);
        fire += turn * new Vector3(Mathf.Sin(relight * 9), 0, Mathf.Cos(relight * 7)) * (0.006f * Part(1.6f, 1.75f)); // along them, so they catch in more than one place
        var hand = low.Lerp(floor, Part(0.08f, 0.38f)).Lerp(chest, Swing(0.47f, 1.02f)).Lerp(fire, Part(1.5f, 1.82f)).Lerp(low, Part(2.24f, RelightSeconds));
        hand += turn * new Vector3(-0.05f, 0.03f, 0.02f) * Mathf.Sin(Mathf.Pi * Mathf.Clamp((relight - 0.47f) / 0.45f, 0, 1)); // in an arc, not along a line
        float up = Part(0.4f, 0.52f);
        lighterCurl = 0.35f + 0.6f * Part(0.3f, 0.42f); // the fingers open on the way and close around it
        lighterThumb = Part(LidOpens - 0.12f, LidOpens) * (1 - Part(LidOpens, LidOpens + 0.1f)) + FlickAt.Max(at => Part(at - 0.14f, at - 0.05f)) * (1 - Part(FlickAt[1] + 0.1f, FlickAt[1] + 0.25f)) - 1.6f * flick;
        taken.Position = takenFrom.Lerp(hand + turn * new Vector3(0.004f, -0.008f, -0.012f), up);
        taken.Rotation = new Vector3((-0.25f * flick + 0.35f * shaken) * up, Mathf.LerpAngle(taken.Rotation.Y, -yaw + 0.5f - 0.5f * Part(1.5f, 1.82f), up), (-0.15f - 0.3f * Mathf.Sin(Mathf.Pi * Mathf.Clamp((relight - LidOpens + 0.1f) / 0.3f, 0, 1)) + 0.5f * Part(1.5f, 1.82f) * (1 - Part(2.05f, 2.2f))) * up);
        taken.GetNode<Node3D>("Wheel").Rotation = new Vector3(0, 0, -FlickAt.Sum(at => Part(at - 0.03f, at + 0.06f)) * 1.9f);
        // A flick of the wrist throws the lid open
        taken.GetNode<Node3D>("Lid").Rotation = new Vector3(0, 0, LidOpen * Swing(LidOpens, LidOpens + 0.35f) * (relight < LidOpens ? 0 : 1) * (1 - Part(LidShuts - 0.07f, LidShuts)));
        taken.Scale = Vector3.One * Mathf.Lerp(1, 0.75f, up);
        grab = (hand, Part(0.02f, 0.2f) * (1 - Part(2.45f, RelightSeconds)));
        taken.GetNode<Node3D>("Glint").Visible = up < 0.5f;

        var small = taken.GetNode<Node3D>("Flame");
        float burns = Part(FlickAt[1], FlickAt[1] + 0.12f) * (1 - Part(LidShuts - 0.05f, LidShuts));
        small.Visible = burns > 0;
        small.GetNode<MeshInstance3D>("Fire").SetInstanceShaderParameter("power", burns);
        small.GetNode<OmniLight3D>("Light").LightEnergy = 0.55f * burns * Flicker(time * 1.7f);
        foreach (float at in FlickAt)
            if (before < at && relight >= at)
                taken.GetNode<CpuParticles3D>("Sparks").Restart();
        if (before < SparkAt && relight >= SparkAt)
        {
            (caughtFire, leftBefore) = (Strength, fuel / BurnSeconds);
            fuel = BurnSeconds;
            run = run with { Relit = true };
            Rumble(0.2f, 0.15f);
        }
        if (relight < RelightSeconds)
            return;
        // ponytail: a used lighter turns up somewhere else, so nobody is left in the dark for good
        Lay(taken);
        (relight, taken, bow, offer, flourish) = (-1, null, 0, 0, 0);
    }

    /// <summary>
    /// Which way the torch points in the world while it is held out to the lighter.
    /// </summary>
    private Vector3 TorchWay(Basis turn) => (turn * StickWay).Normalized();

    private Vector3 StickWay => new Vector3(0.12f + torchTilt.X, 0.9f, -0.4f - torchTilt.Y).Lerp(CrawlStick, crawl) + new Vector3(-1.05f, -0.28f, 0.12f) * offer + new Vector3(0.1f, 0.1f, 0.3f) * flourish;

    /// <summary>
    /// The light of the torch around 1. The weaker, the more it flickers; just lit it flares up.
    /// </summary>
    private float TorchLight()
    {
        float strength = Strength, flare = 0;
        if (relight >= SparkAt)
        {
            float grown = Mathf.SmoothStep(SparkAt, SparkAt + 0.45f, relight); // it creeps up the cloth, then flares
            strength = Mathf.Lerp(caughtFire, strength, grown);
            flare = grown * (1 - Mathf.SmoothStep(SparkAt + 0.35f, RelightSeconds, relight));
        }
        return strength * Mathf.Pow(Flicker(time), 1 + 2.5f * (1 - strength)) * (1 + 0.5f * flare);
    }

    /// <summary>
    /// Without the torch the eyes slowly get used to the dark: just enough to find the way.
    /// </summary>
    private void SeeInTheDark(float dt)
    {
        float dark = 1 - Mathf.SmoothStep(0, 0.45f, Strength);
        eyes = Mathf.MoveToward(eyes, dark, dt * (dark > eyes ? 0.4f : 2));
        environment.AmbientLightEnergy = Mathf.Lerp(Ambient, DarkAmbient, eyes) + 0.5f * StarLight;
        lantern.LightSpecular = heroLight.LightSpecular = 0.5f * (1 - eyes); // what is left helps the eyes, no metal may mirror it
        environment.VolumetricFogDensity = Mathf.Lerp(Mist, DarkMist, eyes); // moonlight in the mist would light up whole corridors
    }
}
