using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// Balthasar, the stargazer who built himself of brass: a skull in an armillary sphere, one eye an eyepiece, legs like a pair of dividers. While somebody
/// looks at him nothing moves but his wheels, and those get slower with his spring. His parts come from Figures/sternwarte.glb, made by Sculpting/stargazer.py.
/// </summary>
public partial class BrassFigure : Phantom
{
    private const float Size = 1.1f, M = 1 / 1.8f; // metres
    private const float Thigh = 0.5f, Shin = 0.62f, Hip = 0.03f, StepLength = 0.62f; // the last one in cells
    private static readonly Vector3 Face = new Vector3(0, 0.2f, 0.1f) * M; // from the joint of the head

    private enum Part { Torso, Head, ArmLeft, ArmRight, ForeLeft, ForeRight, HandLeft, HandRight, ThighLeft, ThighRight, ShinLeft, ShinRight }

    // How far each part is turned. He looks along +z here, his left is +x
    private static Vector3[] Stance(Vector3 torso, Vector3 head, Vector3 left, Vector3 right, float foreLeft, float foreRight, float hands, float thighs = -0.06f, float shins = 0.12f) => new[]
    {
        torso, head, left, right, new(foreLeft, 0, 0), new(foreRight, 0, 0), new(hands, 0, 0), new(hands, 0, 0), new(thighs, 0, 0.05f), new(thighs, 0, -0.05f), new(shins, 0, 0), new(shins, 0, 0)
    };

    private static readonly Vector3[]
        Counting = Stance(new(0.05f, -0.12f, 0), new(-0.55f, 0.1f, 0.12f), new(0.12f, 0, 0.16f), new(-2.35f, 0, 0.12f), -0.75f, -0.3f, 0.1f), // points at the stars, one by one
        Stalking = Stance(new(0.38f, 0.1f, 0), new(-0.36f, 0, 0.2f), new(-0.55f, 0, 0.3f), new(-0.95f, 0, -0.24f), -1.45f, -1.15f, 0.65f),
        Reaching = Stance(new(0.3f, 0, 0.04f), new(-0.22f, 0, 0.3f), new(-1.75f, -0.12f, 0.1f), new(-1.5f, 0.16f, -0.06f), -0.22f, -0.5f, -0.35f),
        Gazing = Stance(new(-0.14f, 0, 0), new(-0.85f, 0, 0), new(-0.2f, 0, 0.35f), new(-0.2f, 0, -0.35f), -0.5f, -0.5f, 0.2f), // a star falls
        Slumped = Stance(new(1.28f, 0.1f, 0.08f), new(0.6f, 0.1f, 0.35f), new(-1.32f, 0, 0.12f), new(-1.2f, 0, -0.1f), -0.12f, -0.2f, 0.15f, -0.78f, 1.4f),
        Grabbing = Stance(new(0.2f, 0, 0), new(-0.2f, 0, 0.12f), new(-1.62f, -0.32f, 0.2f), new(-1.62f, 0.32f, -0.2f), -0.25f, -0.25f, -0.5f);

    /// <summary>
    /// How far his spring is still wound, 0 to 1.
    /// </summary>
    public float Wound { get; set; } = 1;

    /// <summary>
    /// A star falls: he looks up, whoever is watching.
    /// </summary>
    public bool StarFalls { get; set; }

    private readonly Node3D model = new() { Rotation = new Vector3(0, Mathf.Pi, 0), Scale = Vector3.One * Size }, body = new();
    private readonly Dictionary<Part, Node3D> joints = new();
    private readonly List<Node3D> wheels = new(), rings = new();
    private readonly Node3D cloak;
    private readonly Vector3[] stance = Stalking.ToArray();
    private readonly StandardMaterial3D lens = new() { AlbedoColor = new Color("3a2208"), Roughness = 0.1f, EmissionEnabled = true };
    private readonly OmniLight3D glow = new() { OmniRange = 1.5f, LightVolumetricFogEnergy = 0.3f, LightSpecular = 0.2f };
    private readonly AudioStreamPlayer3D voice = Speaker(30, 4, 4), feet = Speaker(13, 2, 2.2f), ticking = Speaker(10, 2, 1.8f), clicks = Speaker(7, 0, 1.2f);

    private float stride, alarm, tickIn, lit, spin, speed;
    private Vector2 stare; // how far he turns his head to his prey: left, down
    private Vector3 lastPlace;
    private GhostMood lastMood;
    private bool placed;

    public BrassFigure()
    {
        Node3D Hang(Node3D from, string? piece, float x, float y, float z)
        {
            var joint = new Node3D { Position = new Vector3(x, y, z) * M };
            from.AddChild(joint);
            if (piece != null)
                joint.AddChild(MazeMesh.Model(piece));
            return joint;
        }
        AddChild(model);
        model.AddChild(body);
        body.AddChild(MazeMesh.Model("b_pelvis"));
        var torso = joints[Part.Torso] = Hang(body, "b_torso", 0, 0.05f, 0);
        cloak = Hang(torso, "b_cloak", 0, 0, 0);
        foreach (var (x, y, z) in new[] { (-0.085f, 0.3f, 0.06f), (0.09f, 0.29f, 0.045f), (0.01f, 0.43f, 0.03f) })
            wheels.Add(Hang(torso, "b_gear", x, y, z));
        var head = joints[Part.Head] = Hang(torso, "b_head", 0, 0.56f, -0.01f);
        for (int i = 0; i < 3; i++)
        {
            rings.Add(Hang(head, "b_ring", 0, 0.215f, -0.01f));
            rings[i].Scale = Vector3.One * (1.08f - 0.1f * i);
        }
        var eye = Hang(head, "b_lens", 0.034f, 0.211f, 0.19f);
        eye.GetChild<MeshInstance3D>(0).MaterialOverride = lens;
        glow.Position = new Vector3(0, 0, 0.05f);
        eye.AddChild(glow);
        foreach (int side in new[] { 1, -1 })
        {
            Part On(Part left) => side > 0 ? left : left + 1;
            var arm = joints[On(Part.ArmLeft)] = Hang(torso, "b_arm", 0.235f * side, 0.485f, 0);
            var fore = joints[On(Part.ForeLeft)] = Hang(arm, "b_forearm", 0, -0.42f, 0);
            var hand = joints[On(Part.HandLeft)] = Hang(fore, "b_hand", 0, -0.44f, 0);
            hand.GetChild<Node3D>(0).Scale = new Vector3(-side, 1, 1); // the thumb is on the inner side
            var thigh = joints[On(Part.ThighLeft)] = Hang(body, "b_thigh", 0.11f * side, -Hip, 0);
            joints[On(Part.ShinLeft)] = Hang(thigh, "b_shin", 0, -Thigh, 0);
        }
        foreach (var speaker in new[] { voice, feet, ticking, clicks })
            AddChild(speaker);
        feet.MaxPolyphony = 3;
        ticking.Stream = Sounds.Loop("brass_tick");
        ticking.Autoplay = true;
        ticking.VolumeDb = -80;
    }

    private static bool Moves(GhostMood mood) => mood is not (GhostMood.Watched or GhostMood.RunDown);

    public override string? Murmur => Moves(lastMood) ? "brass_tick" : null;

    public override void Scream(float seconds)
    {
        alarm = seconds;
        voice.Play("brass_spot");
    }

    public override void Forget()
    {
        alarm = speed = 0;
        stare = Vector2.Zero;
        (placed, StarFalls, Wound, lastMood) = (false, false, 1, GhostMood.Wandering);
    }

    public override void Animate(float dt, Vector3 place, float facing, GhostMood mood)
    {
        bool moves = Moves(mood), frozen = mood == GhostMood.Watched && !StarFalls;
        if (mood != lastMood)
        {
            if (mood == GhostMood.RunDown)
                voice.Play("brass_down");
            else if (lastMood == GhostMood.RunDown)
                voice.Play("brass_wind");
            else if (mood == GhostMood.Watched)
                voice.Play("brass_halt");
            lastMood = mood;
        }
        alarm -= dt;
        bool jump = !placed || Position.DistanceTo(place) > 1.5f;
        Position = jump ? place : Position.Lerp(place, 1 - Mathf.Exp(-14 * dt));
        if (!frozen)
            Rotation = new Vector3(0, jump ? -facing : Mathf.LerpAngle(Rotation.Y, -facing, 1 - Mathf.Exp(-8 * dt)), 0);
        float went = jump ? 0 : Math.Min(4 * dt, Position.DistanceTo(lastPlace));
        speed = Mathf.Lerp(speed, dt > 0 ? went / dt : 0, Math.Min(1, 8 * dt));
        lastPlace = Position;
        float before = stride;
        stride += went / StepLength;
        if ((int)stride != (int)before && moves)
        {
            feet.Vary("brass_step", 3, (float)GD.RandRange(0.94, 1.06));
            Step(0.1f);
        }

        // The wheels turn as long as the spring has something left; it can be heard getting slower
        float turns = mood == GhostMood.RunDown ? 0 : mood == GhostMood.Watched ? 0.15f + 0.85f * Wound : 1.6f;
        spin = Mathf.Lerp(spin, alarm > 0 ? 7 : turns, 1 - Mathf.Exp(-6 * dt));
        ticking.VolumeDb = moves ? 2 : -80;
        ticking.PitchScale = mood == GhostMood.Hunting ? 1.5f : 1;
        tickIn -= dt;
        if (mood == GhostMood.Watched && tickIn <= 0)
        {
            tickIn = 0.28f + 0.8f * (1 - Wound);
            clicks.Vary("brass_click", 0, 0.75f + 0.35f * Wound);
        }

        if (!frozen)
        {
            float away = Prey is { } prey ? Position.DistanceTo(prey with { Y = Position.Y }) : 9;
            var goal = mood switch
            {
                GhostMood.RunDown => Slumped, GhostMood.Watched => Gazing, GhostMood.Hunting => away < 3.2f ? Reaching : Stalking, GhostMood.Wandering => Counting, _ => Stalking
            };
            Take(goal, placed ? 1 - Mathf.Exp((mood is GhostMood.RunDown or GhostMood.Watched ? -7 : -9) * dt) : 1);
            LookAt(mood == GhostMood.Hunting ? Prey : null, dt);
        }
        placed = true;
        Show(dt, moves ? Mathf.Clamp(speed / 0.8f, 0, 1) : frozen ? null : 0);
        lit = Mathf.Lerp(lit, mood == GhostMood.RunDown ? 0 : 0.35f + 0.65f * Wound, 1 - Mathf.Exp(-5 * dt));
        Shine(mood == GhostMood.Hunting || alarm > 0 ? new Color(1, 0.36f, 0.08f) : new Color(1, 0.68f, 0.28f));
    }

    private void Take(Vector3[] goal, float much)
    {
        for (int i = 0; i < stance.Length; i++)
            stance[i] = stance[i].Lerp(goal[i], much);
    }

    private void LookAt(Vector3? prey, float dt)
    {
        var goal = Vector2.Zero;
        if (prey is { } at)
        {
            var way = Transform.AffineInverse() * at - new Vector3(0, 1.75f * M * Size, 0); // the figure looks along -z
            goal = new Vector2(Mathf.Clamp(Mathf.Atan2(-way.X, -way.Z), -1.3f, 1.3f), Mathf.Clamp(Mathf.Atan2(-way.Y, new Vector2(way.X, way.Z).Length()), -0.4f, 0.7f));
        }
        stare = stare.Lerp(goal, 1 - Mathf.Exp(-10 * dt));
    }

    private float walking;

    /// <param name="walks">How much his legs walk; null = he stands as he stood when somebody looked.</param>
    private void Show(float dt, float? walks)
    {
        if (!Visible)
            return;
        walking = walks is { } now ? Mathf.Lerp(walking, now, 1 - Mathf.Exp(-10 * dt)) : walking;
        float round = stride * Mathf.Pi, longest = 0;
        foreach (var (part, joint) in joints)
        {
            var turn = stance[(int)part];
            float phase = part is Part.ThighLeft or Part.ShinLeft or Part.ArmRight ? round : round + Mathf.Pi;
            turn.X += walking * part switch
            {
                Part.ThighLeft or Part.ThighRight => -0.5f * Mathf.Sin(phase) - 0.1f,
                Part.ShinLeft or Part.ShinRight => 0.1f + 0.75f * Math.Max(0, Mathf.Cos(phase)),
                Part.ArmLeft or Part.ArmRight => -0.16f * Mathf.Sin(phase),
                _ => 0
            };
            if (part == Part.Head)
                turn += new Vector3(stare.Y, stare.X, 0);
            joint.Rotation = turn;
        }
        foreach (var (thigh, shin) in new[] { (joints[Part.ThighLeft], joints[Part.ShinLeft]), (joints[Part.ThighRight], joints[Part.ShinRight]) }) // he stands on the longer leg
            longest = Math.Max(longest, Thigh * Mathf.Cos(thigh.Rotation.X) + Shin * Mathf.Cos(thigh.Rotation.X + shin.Rotation.X));
        body.Position = new Vector3(0, (longest + Hip) * M, 0);
        cloak.Rotation = new Vector3(-0.55f * joints[Part.Torso].Rotation.X * 0.5f + 0.05f * walking * Mathf.Sin(round * 2), 0, 0.03f * walking * Mathf.Sin(round));

        for (int i = 0; i < wheels.Count; i++)
            wheels[i].Rotation += new Vector3(0, 0, dt * spin * (i % 2 == 0 ? 1.6f : -1.6f));
        for (int i = 0; i < rings.Count; i++)
            rings[i].Basis = (new Basis(new Vector3(i == 0 ? 1 : 0.3f, i == 1 ? 1 : 0.2f, i == 2 ? 1 : 0.4f).Normalized(), dt * spin * (0.5f + 0.23f * i)) * rings[i].Basis.Orthonormalized()).Scaled(Vector3.One * (1.08f - 0.1f * i));
    }

    private void Shine(Color color)
    {
        lens.Emission = glow.LightColor = color;
        lens.EmissionEnergyMultiplier = 3.5f * lit;
        glow.LightEnergy = 0.3f * lit;
    }

    public override void Lunge(float dt, Vector3 from, Vector3 camera, float progress)
    {
        var away = (from - camera) with { Y = 0 };
        away = away.LengthSquared() < 0.0001f ? Vector3.Forward : away.Normalized();
        (Visible, placed, lastMood, stare, spin, lit) = (true, false, GhostMood.Wandering, Vector2.Zero, 9, 1.4f);
        (Position, Rotation) = (from, new Vector3(0, -Mathf.Atan2(-away.X, away.Z), 0));
        Take(Grabbing, 1 - Mathf.Exp(-25 * dt));
        Show(dt, 0);
        Shine(new Color(1, 0.3f, 0.05f));
        Position += (camera + away * 0.25f + Vector3.Up * 0.01f - joints[Part.Head].ToGlobal(Face)) * progress * progress;
    }
}
