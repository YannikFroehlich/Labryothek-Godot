using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The library ghost: what is left of an archivist, soaked in ink. Four arms; the small pair covers its eyes until it sees you.
/// Where it is and what it wants comes from <see cref="Ghost"/>; this class only makes it look alive (or rather not). Model and
/// moves come from Figures/geist.glb, sculpted by Sculpting/build.mjs.
/// </summary>
public partial class GhostFigure : Figure
{
    /// <summary>
    /// The figure is on this layer: the light of its eyes starts right behind its own hands.
    /// </summary>
    private const uint Layer = 4;

    private const float Size = 0.58f; // the model is 2.3 m tall
    private const float StepWalk = 1.72f * Size, StepHunt = 2.32f * Size; // cells it gets ahead in one round (two steps) of the move
    private static readonly Vector3 Face = new(0, 0.1f, 0.1f); // from the joint of the head

    /// <summary>
    /// The eyes of whom it hunts, in the world: from afar it comes on all fours, close by it gets up, and it never looks away.
    /// </summary>
    public Vector3? Prey { get; set; }

    private bool blind;
    private Color skinTint = Colors.White;

    /// <summary>
    /// The apprentice instead of the archivist (<see cref="Ghost.Blind"/>): paler and smaller, with a higher voice, and no light comes from its eyes.
    /// </summary>
    public bool Blind
    {
        get => blind;
        set
        {
            blind = value;
            sight.Visible = !value;
            skin.SetShaderParameter("tint", value ? new Color(skinTint.R * 1.7f, skinTint.G * 2, skinTint.B * 2.4f) : skinTint);
            whisper.PitchScale = value ? 1.45f : 1;
        }
    }

    private float low;     // 0..1: on all fours
    private Vector2 stare; // how far it turns its head to its prey: left, down
    private readonly Node3D model;
    private readonly int head;
    private readonly Dictionary<string, float> weights = new(); // how much of each move is in the pose
    private StandardMaterial3D eyes = null!;
    private readonly ShaderMaterial skin = new() { Shader = GD.Load<Shader>("res://ghost.gdshader") }, heart = new() { Shader = GD.Load<Shader>("res://heart.gdshader") };
    private float pulse; // counts the beats of its heart
    private readonly OmniLight3D faceLight = new() { OmniRange = 0.5f, LightVolumetricFogEnergy = 0.2f };
    private readonly OmniLight3D glow = new() { Position = new Vector3(0, 0.9f, -0.6f), OmniRange = 2.5f, LightEnergy = 0.2f };
    private readonly SpotLight3D sight = new()
    {
        LightEnergy = 2.5f, SpotRange = 5, SpotAngle = Mathf.RadToDeg((float)Ghost.SightHalfAngle), ShadowEnabled = true,
        Rotation = new Vector3(-0.25f, 0, 0), LightCullMask = ~Layer, ShadowCasterMask = ~Layer
    };
    private readonly CpuParticles3D embers = new() // sparks torn from it while it hunts
    {
        Emitting = false, Amount = 40, Lifetime = 1.4, LocalCoords = false, Position = new Vector3(0, 0.6f, 0),
        EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(0.2f, 0.5f, 0.2f),
        Direction = Vector3.Up, Spread = 50, Gravity = new Vector3(0, 0.4f, 0), InitialVelocityMin = 0.1f, InitialVelocityMax = 0.5f,
        ScaleAmountMin = 0.4f, ScaleAmountMax = 1.2f,
        Mesh = new SphereMesh
        {
            Radius = 0.004f, Height = 0.008f, RadialSegments = 6, Rings = 3,
            Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(2, 0.45f, 0.1f) }
        }
    };

    // Voice, joints and feet; whisper and breath loop
    private readonly AudioStreamPlayer3D voice = Speaker(30, 6, 4), cracks = Speaker(10, 0, 1.5f), feet = Speaker(14, 4, 2.5f);
    private readonly AudioStreamPlayer3D whisper = Speaker(9, 6, 2), breath = Speaker(9, 0, 2);

    /// <summary>
    /// Raised with every heavy step while it hunts (0..1: how heavy).
    /// </summary>
    public event Action<float>? Stepped;

    private float alarm, alarmSeconds = 1; // standing there screaming because it has just seen you: 1 -> 0
    private float stride;                  // one round of the legs per 1
    private float time, rage, scream, speed, twitchIn, stood, grabbed;
    private float bank;                    // leaning into a turn
    private Vector3 shown;                 // follows the real place softly
    private bool placed, exact;            // exact: right there, without lagging behind
    private Vector3 twitch, headTurn;      // the head slowly falls to one side now and then
    private Vector3 lastPlace;
    private GhostMood lastMood;

    public GhostFigure()
    {
        model = Load("geist", Layer, material =>
        {
            if (material.ResourceName == "eye")
                eyes = (StandardMaterial3D)material;
            else if (material.ResourceName == "skin")
            {
                skin.SetShaderParameter("tint", skinTint = material.AlbedoColor);
                foreach (var (name, picture) in new[] { ("bright", material.AlbedoTexture), ("rough", material.RoughnessTexture), ("bumps", material.NormalTexture), ("veins", material.EmissionTexture) })
                    skin.SetShaderParameter(name, picture);
            }
        });
        foreach (var part in model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); i++)
                if (part.Mesh.SurfaceGetMaterial(i)?.ResourceName is "skin" or "glow")
                    part.SetSurfaceOverrideMaterial(i, part.Mesh.SurfaceGetMaterial(i).ResourceName == "skin" ? skin : heart);
        model.Scale = Vector3.One * Size;
        Rig(model);
        head = skeleton.FindBone("head");
        foreach (string name in moves.Keys)
            weights[name] = 0;
        AddChild(faceLight);
        AddChild(glow);
        AddChild(sight);

        foreach (var speaker in new[] { voice, cracks, feet, whisper, breath })
            AddChild(speaker);
        cracks.MaxPolyphony = feet.MaxPolyphony = 3;
        whisper.Stream = Sounds.Loop("ghost_whisper");
        breath.Stream = Sounds.Loop("ghost_breath");
        whisper.Autoplay = breath.Autoplay = true;
        AddChild(embers);
    }

    private static AudioStreamPlayer3D Speaker(float reach, float volume, float size) =>
        new() { MaxDistance = reach, VolumeDb = volume, UnitSize = size, Bus = Sounds.Ghost, Position = new Vector3(0, 1.2f, 0) };

    /// <summary>
    /// It has seen you: tears its hands from its eyes, arms spread, and screams for that long.
    /// </summary>
    public void Scream(float seconds)
    {
        alarm = scream = 1;
        alarmSeconds = seconds;
        voice.Play("ghost_scream", (float)GD.RandRange(0.92, 1.05) * (blind ? 1.3f : 1));
    }

    /// <summary>
    /// For a new maze: calm, and wherever it is put next.
    /// </summary>
    public void Forget()
    {
        alarm = scream = rage = speed = low = 0;
        stare = Vector2.Zero;
        placed = false;
        lastMood = GhostMood.Wandering;
        foreach (string name in moves.Keys)
            weights[name] = 0;
    }

    /// <summary>
    /// One frame: put the figure where the ghost is and move it according to its mood.
    /// </summary>
    /// <param name="facing">As in the core: 0 = north (-Z), clockwise.</param>
    public void Animate(float dt, Vector3 place, float facing, GhostMood mood)
    {
        time += dt;
        bool hunting = mood == GhostMood.Hunting;
        if (mood != lastMood)
            cracks.Play($"ghost_crack{GD.RandRange(1, 4)}", 0.8f); // it pulls itself together
        lastMood = mood;
        float screamed = (1 - alarm) * alarmSeconds;
        alarm = Mathf.MoveToward(alarm, 0, dt / alarmSeconds);
        scream = Mathf.MoveToward(scream, 0, dt * 0.8f);
        rage = Mathf.Lerp(rage, hunting ? 1 : mood == GhostMood.Wandering ? 0 : 0.35f, Math.Min(1, 3 * dt));

        // The core moves it from cell to cell with sharp corners; the picture swings round them
        bool jump = exact || !placed || Position.DistanceTo(place) > 1.5f;
        shown = jump ? place : shown.Lerp(place, 1 - Mathf.Exp(-14 * dt));
        float turned = jump ? -facing : Mathf.LerpAngle(Rotation.Y, -facing, 1 - Mathf.Exp(-7 * dt));
        float turning = dt > 0 ? Mathf.Clamp(Mathf.AngleDifference(Rotation.Y, turned) / dt, -3, 3) : 0;
        bank = Mathf.Lerp(bank, jump ? 0 : 0.09f * turning, Math.Min(1, 5 * dt));
        float went = jump ? 0 : Math.Min(3 * dt, shown.DistanceTo(lastPlace));
        speed = Mathf.Lerp(speed, dt > 0 ? went / dt : 0, Math.Min(1, 4 * dt));
        lastPlace = shown;
        Position = shown;
        Rotation = new Vector3(0, turned, 0);

        // The legs go as far as it does. Hunting, every step is a thud
        bool running = hunting && alarm <= 0 && !exact;
        float before = stride;
        stride += running ? Math.Max(went, 0.8f * dt) / StepHunt : went / StepWalk;
        if (running && (int)(stride * 2) != (int)(before * 2))
        {
            feet.Play($"ghost_step{GD.RandRange(1, 3)}", (float)GD.RandRange(0.9, 1.1));
            Stepped?.Invoke(0.3f);
        }
        whisper.VolumeDb = 6 - 20 * rage;
        breath.VolumeDb = Mathf.LinearToDb(Math.Max(0.0001f, rage * 2 * (1 - alarm)));
        breath.PitchScale = 1 + 0.35f * rage;
        embers.Emitting = rage > 0.5f;

        float moving = Mathf.Clamp((speed - 0.15f) / 0.4f, 0, 1);
        float away = Prey is { } prey ? Position.DistanceTo(prey with { Y = Position.Y }) : 0;
        low = Mathf.MoveToward(low, running && away > (low > 0.5f ? 1.9f : 2.6f) ? 1 : 0, dt * (away < 1.9f ? 3.2f : 2));
        float bent = Mathf.SmoothStep(0, 1, low);
        stood = moving > 0.9f ? 0 : stood + dt;
        string still = mood == GhostMood.Listening ? "Lauschen" : mood == GhostMood.Searching ? "Suchen" : "Dastehen";
        foreach (string name in moves.Keys)
        {
            float goal = exact ? name == "Packen" ? 1 : 0
                       : alarm > 0 ? name == "Entdeckt" ? 1 : 0
                       : hunting ? name == "Jagen" ? 1 - bent : name == "Rasen" ? bent : 0
                       : name == "Schreiten" ? moving : name == still ? 1 - moving : 0;
            weights[name] = placed ? Mathf.Lerp(weights[name], goal, 1 - Mathf.Exp((exact || alarm > 0 ? -25 : -8) * dt)) : goal;
        }
        placed = true;
        Twitch(dt);
        if (Visible)
            Show(dt, name => name switch
            {
                "Schreiten" or "Jagen" or "Rasen" => stride,
                "Lauschen" => (0.4f + stood * 1.2f) / moves[name].Length,
                "Entdeckt" => (0.42f + screamed) / moves[name].Length,
                "Packen" => (grabbed < 0.9f ? 0.7f + grabbed : 1 + (grabbed - 0.9f) % 0.6f) / moves[name].Length, // holds on
                _ => time / moves[name].Length
            });

        float flare = 1 + rage * (1.5f + 0.4f * Mathf.Sin(time * 5)) + scream * 3;
        var color = blind ? new Color(0.62f, 0.55f, 1).Lerp(new Color(0.85f, 0.35f, 1), rage) : new Color(0.35f, 0.8f, 1).Lerp(new Color(1, 0.16f, 0.05f), rage); // cold eyes turn red when it hunts
        eyes.Emission = color;
        eyes.EmissionEnergyMultiplier = blind ? 0.05f : 1.4f * flare;
        pulse = Mathf.PosMod(pulse + dt * (0.8f + 1.4f * rage), 1);
        foreach (var flesh in new[] { skin, heart })
        {
            flesh.SetShaderParameter("pulse", pulse);
            flesh.SetShaderParameter("rage", Mathf.Clamp(rage + 0.5f * scream, 0, 1.4f));
        }
        foreach (var light in new Light3D[] { faceLight, glow, sight })
            light.LightColor = color.Lerp(Colors.White, 0.15f);
        faceLight.LightEnergy = 0.035f * flare;
    }

    /// <summary>
    /// Mixes the moves and puts the lights to the face.
    /// </summary>
    /// <param name="at">How far each move is, 1 = once through.</param>
    private void Show(float step, Func<string, float> at)
    {
        Array.Clear(pose);
        var place = Vector3.Zero;
        foreach (var (name, weight) in weights)
            Mix(name, at(name), weight, ref place);
        pose[head] = pose[head].Normalized() * Quaternion.FromEuler(headTurn);
        Loose(step);
        Pose(place);
        Stare(step);
        model.Basis = new Basis(Vector3.Back, bank) * new Basis(Vector3.Up, Mathf.Pi).Scaled(Vector3.One * Size * (blind ? 0.9f : 1)); // it looks along +z, the game along -z
        sight.Position = FacePlace + new Vector3(0, 0, -0.08f);
        faceLight.Position = FacePlace + new Vector3(0, 0.02f, -0.15f);
    }

    /// <summary>
    /// Hunting, its face follows the prey, wherever the body goes.
    /// </summary>
    private void Stare(float dt)
    {
        var goal = Vector2.Zero;
        if (Prey is { } prey && !exact && rage > 0.4f)
        {
            var way = Transform.AffineInverse() * prey - FacePlace; // the figure looks along -z
            goal = new Vector2(Mathf.Clamp(Mathf.Atan2(-way.X, -way.Z), -1.1f, 1.1f), Mathf.Clamp(Mathf.Atan2(-way.Y, new Vector2(way.X, way.Z).Length()), -0.5f, 0.5f));
        }
        stare = stare.Lerp(goal, 1 - Mathf.Exp(-9 * dt));
        if (stare.LengthSquared() < 0.0001f)
            return;
        foreach (string name in new[] { "neck", "head" })
        {
            int bone = skeleton.FindBone(name);
            var parent = skeleton.GetBoneGlobalPose(skeleton.GetBoneParent(bone)).Basis.GetRotationQuaternion();
            var turn = Quaternion.FromEuler(new Vector3(stare.Y, stare.X, 0) * 0.5f);
            skeleton.SetBonePoseRotation(bone, parent.Inverse() * turn * parent * skeleton.GetBonePoseRotation(bone));
        }
    }

    private Vector3 FacePlace => model.Transform * (skeleton.GetBoneGlobalPose(head) * Face);

    /// <summary>
    /// It has you: throws itself at the camera, screaming, and grabs your head.
    /// </summary>
    /// <param name="progress">0 = where it stood, 1 = right in your face.</param>
    public void Lunge(float dt, Vector3 from, Vector3 camera, float progress)
    {
        var away = (from - camera) with { Y = 0 };
        away = away.LengthSquared() < 0.0001f ? Vector3.Forward : away.Normalized();
        float close = progress * progress;
        scream = 1;
        alarm = 0;
        grabbed = progress < 1 ? progress * 0.22f : grabbed + dt;
        (exact, Visible) = (true, true);
        Animate(dt, from, Mathf.Atan2(-away.X, away.Z), GhostMood.Hunting);
        exact = false;
        // Its face right in front of yours
        Position += (camera + away * 0.19f + new Vector3(0, 0.01f, 0) - Transform * FacePlace) * close;
    }

    /// <summary>
    /// Mostly the head only moves a little, sometimes it sinks onto its shoulder.
    /// </summary>
    private void Twitch(float dt)
    {
        twitchIn -= dt;
        if (twitchIn <= 0)
        {
            bool hard = GD.Randf() < 0.3f;
            twitch = new Vector3((float)GD.RandRange(-0.1, 0.1), (float)GD.RandRange(-0.25, 0.25), (float)GD.RandRange(-1.0, 1.0) * (hard ? 0.5f : 0.15f) * (1 - 0.5f * rage));
            if (hard || rage < 0.5f && GD.Randf() < 0.5f)
                cracks.Play($"ghost_crack{GD.RandRange(1, 4)}", (float)GD.RandRange(0.85, 1.15));
            twitchIn = (float)GD.RandRange(0.6, 1.4) * Mathf.Lerp(3, 1.2f, rage);
        }
        headTurn = headTurn.Lerp(exact ? Vector3.Zero : twitch, Math.Min(1, Mathf.Lerp(2.5f, 6, rage) * dt));
    }
}
