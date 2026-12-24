using Godot;

namespace Labryothek;

/// <summary>
/// The player: a hooded keeper of the library with a mended porcelain mask and a great book on the back. Model and moves come from
/// Figures/spielfigur.glb, sculpted by Sculpting/build.mjs. Seen in the main menu, and from the inside when looking down.
/// </summary>
public partial class PlayerFigure : Figure
{
    /// <summary>
    /// Everything of the figure is on this layer: the lantern in its hand is far too close for it, it gets a softer light.
    /// </summary>
    public const uint Layer = 2;

    private const float Size = 0.545f; // the model is 1.8 m tall, its eyes have to be at 0.9
    private static readonly Vector3 NeckToEyes = new(0, 0.17f * Size, -0.06f * Size);

    private readonly MeshInstance3D head;
    private readonly int spine, neck;
    private float time, turned, going, running;

    /// <summary>
    /// The bones of an arm; a hand at rest points Along, its thumb is at Thumb.
    /// </summary>
    private sealed record Arm(int Upper, int Fore, int Hand, int[] Fingers, Vector3 ThumbFold, Vector3 ToElbow, Vector3 ToWrist, float Side)
    {
        public Vector3 Along => ToWrist.Normalized();
        public Vector3 Thumb => (Vector3.Back - Along * Along.Z).Normalized();
        public Vector3 Grip => Along * 0.06f + Along.Cross(Thumb) * Side * 0.036f; // the middle of the fist, from the wrist
    }

    private readonly Arm left, right;

    /// <summary>
    /// How far the right hand is from the stick it holds, for the check.
    /// </summary>
    public float TorchSlip => (GetChild<Node3D>(0).Transform * (skeleton.GetBoneGlobalPose(right.Hand) * right.Grip)).DistanceTo(torch.Transform * new Vector3(0, TorchGrip, 0));
    private const float TorchGrip = 0.165f, TorchFire = 0.57f; // on the stick, from its lower end
    private readonly Node3D torch;

    /// <summary>
    /// Where the torch is held, in the world. For the checks.
    /// </summary>
    public Vector3 TorchAt => Transform * torch.Position;
    public Transform3D TorchPlace => GlobalTransform * torch.Transform;
    private Vector3 pulled; // towards the shoulder
    public const float TorchLength = (TorchFire - TorchGrip) * Size; // from the fist to the fire
    private const float FireTall = 0.4f; // of the flame, on the scale of the stick
    private readonly ShaderMaterial fire = new() { Shader = GD.Load<Shader>("res://torch.gdshader") }, rags = new() { Shader = GD.Load<Shader>("res://rags.gdshader") };
    private readonly MeshInstance3D flame;

    /// <summary>
    /// Only the space a fire can be in; torch.gdshader does the rest.
    /// </summary>
    public static MeshInstance3D FireIn(Material look, float tall) => new()
    {
        Mesh = new BoxMesh { Size = new Vector3(2.2f, 1, 2.2f), Material = look }, Scale = Vector3.One * tall, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
    };

    /// <summary>
    /// Where the fire was: what rises from it still hangs there when the hand has long moved on.
    /// </summary>
    private readonly Vector3[] drag = new Vector3[5]; // how fast it is carried, as each fifth of the fire feels it
    private Vector3 flameWas;
    private readonly CpuParticles3D sparks = new()
    {
        Amount = 9, Lifetime = 0.9, LocalCoords = false, Position = new Vector3(0, TorchFire, 0), Layers = Layer, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.03f, Direction = Vector3.Up, Spread = 25,
        Gravity = new Vector3(0, 0.35f, 0), InitialVelocityMin = 0.08f, InitialVelocityMax = 0.3f, ScaleAmountMin = 0.4f,
        Mesh = new SphereMesh
        {
            Radius = 0.0016f, Height = 0.0032f, RadialSegments = 6, Rings = 3,
            Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(2, 0.7f, 0.15f) }
        }
    };

    /// <summary>
    /// Where the fire of the torch burns and which way the stick points, relative to the figure; the right hand holds it there.
    /// </summary>
    public (Vector3 Fire, Vector3 Way) Torch { get; set; } = (new Vector3(0.23f, 0.86f, -0.22f), new Vector3(0.15f, 0.95f, -0.25f));

    /// <summary>
    /// What the left hand grips, relative to the figure, how much it does so (0..1), how far it is turned clockwise and which way it points.
    /// </summary>
    public (Vector3 At, float Much, float Turn, Vector3 Along) Reach { get; set; }

    /// <summary>
    /// How far the fingers of the left hand are closed then, and how far its thumb is lifted (+) or pressed down (-).
    /// </summary>
    public (float Curl, float Thumb) Hold { get; set; } = (0.95f, 0);

    /// <summary>
    /// How far the left hand is from what it grips, for the check.
    /// </summary>
    public float ReachSlip => (GetChild<Node3D>(0).Transform * (skeleton.GetBoneGlobalPose(left.Hand) * left.Grip)).DistanceTo(Reach.At);

    /// <summary>
    /// How much it is on all fours (0..1), and where in the round of its hands (see <see cref="CrawlRound"/>).
    /// </summary>
    public (float Much, float Round) Crawl { get; set; }

    /// <summary>
    /// Where the hands are on the floor while crawling, relative to the figure.
    /// </summary>
    public static Vector3 CrawlHand(bool left, float round, Vector3 eyes)
    {
        var (ahead, height) = Crawling(round + (left ? 0 : 0.5f));
        return new Vector3(eyes.X + (left ? -0.12f : 0.12f), 0.03f + height, eyes.Z - 0.13f - ahead);
    }

    private readonly CpuParticles3D fumes = new()
    {
        Amount = 22, Lifetime = 1.7, LocalCoords = false, Emitting = false, Position = new Vector3(0, TorchFire - 0.03f, 0), Layers = Layer, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.015f, Direction = Vector3.Up, Spread = 9, Gravity = new Vector3(0, 0.05f, 0), InitialVelocityMin = 0.1f, InitialVelocityMax = 0.17f,
        ScaleAmountMin = 0.7f, ScaleAmountCurve = Grows(), ColorRamp = new Gradient { Offsets = new[] { 0f, 0.15f, 1f }, Colors = new[] { new Color(1, 1, 1, 0), new Color(1, 1, 1, 0.2f), new Color(1, 1, 1, 0) } },
        Mesh = new QuadMesh
        {
            Size = Vector2.One * 0.075f, Material = new StandardMaterial3D
            {
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, BillboardKeepScale = true, VertexColorUseAsAlbedo = true, AlbedoColor = new Color(0.42f, 0.41f, 0.4f), Roughness = 1, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                AlbedoTexture = new GradientTexture2D { Fill = GradientTexture2D.FillEnum.Radial, FillFrom = Vector2.One * 0.5f, FillTo = new Vector2(1, 0.5f), Gradient = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { Colors.White, new Color(1, 1, 1, 0) } } }
            }
        }
    };

    private static Curve Grows()
    {
        var curve = new Curve();
        curve.AddPoint(new Vector2(0, 0.2f));
        curve.AddPoint(new Vector2(1, 1));
        return curve;
    }

    /// <summary>
    /// The rags smoke.
    /// </summary>
    public bool Fumes { set => fumes.Emitting = value; }

    /// <param name="power">0..1, goes with its light.</param>
    /// <param name="left">0..1: how much there is left to burn. The rags shrink in their cage and the fire gets smaller.</param>
    public void Burn(float power, float left, float dt)
    {
        // It leans against the way it is carried, not against every shake of the hand: the higher, the later and the more
        const float steadies = 0.16f, follows = 0.055f, blown = 0.2f, most = 0.55f; // seconds, seconds from one fifth to the next, seconds of the way it stays behind, heights
        var at = flame.GlobalPosition;
        if (at.DistanceTo(flameWas) > 0.5f) // put somewhere else
            flameWas = at;
        var speed = dt > 0 ? ((at - flameWas) / dt).LimitLength(4) : Vector3.Zero;
        flameWas = at;
        for (float rest = dt; rest > 0; rest -= 0.008f)
            for (int i = 0; i < drag.Length; i++)
                drag[i] = drag[i].Lerp(i == 0 ? speed : drag[i - 1], 1 - Mathf.Exp(-Math.Min(rest, 0.008f) / (i == 0 ? steadies : follows)));
        float tall = flame.GlobalBasis.Y.Length();
        var trail = drag.Select((s, i) => s * -blown / tall * Mathf.Pow(i / 4f, 1.4f)).Select(t => t * most / (most + t.Length())).ToArray(); // the harder it is blown, the less it gives way
        fire.SetShaderParameter("trail", trail);
        flame.SetInstanceShaderParameter("power", Mathf.Clamp(power, 0, 1.1f));
        flame.Scale = Vector3.One * FireTall * Mathf.Lerp(0.6f, 1, left);
        flame.Position = new Vector3(0, Mathf.Lerp(TorchFire - 0.155f, TorchFire - 0.095f, left), 0);
        rags.SetShaderParameter("left", left);
        rags.SetShaderParameter("heat", Mathf.Clamp(power, 0, 1));
        sparks.Emitting = power > 0.5f;
    }

    /// <summary>
    /// Glows on for a while after it went out.
    /// </summary>
    public float Embers { set => rags.SetShaderParameter("embers", value); }

    /// <summary>
    /// Without the head: seen through its own eyes.
    /// </summary>
    public bool FirstPerson { set => head.Visible = !value; }

    public PlayerFigure()
    {
        var model = Load("spielfigur", Layer, Paint);
        model.Scale = Vector3.One * Size;
        model.RotateY(Mathf.Pi); // it looks along +z, the game along -z
        head = (MeshInstance3D)model.FindChild("Kopf", true, false);
        Rig(model);
        (spine, neck) = (skeleton.FindBone("spine"), skeleton.FindBone("neck"));

        Arm Find(string side)
        {
            int Bone(string name) => skeleton.FindBone(name + side);
            // The thumb folds across the palm
            Vector3 rest = skeleton.GetBoneRest(Bone("hand")).Origin.Normalized(), up = (Vector3.Back - rest * rest.Z).Normalized();
            var fold = skeleton.GetBoneRest(Bone("f4b")).Origin.Cross(rest.Cross(up) * (side == "L" ? 1 : -1) - 0.7f * up).Normalized();
            return new Arm(Bone("arm"), Bone("fore"), Bone("hand"), Enumerable.Range(0, 10).Select(i => Bone($"f{i / 2}{"ab"[i % 2]}")).ToArray(), fold, skeleton.GetBoneRest(Bone("fore")).Origin, skeleton.GetBoneRest(Bone("hand")).Origin, side == "L" ? 1 : -1);
        }
        (left, right) = (Find("L"), Find("R"));
        FindFeet();

        torch = Load("fackel", Layer, Paint);
        foreach (var part in torch.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
        {
            part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; // its own light is far too close
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); i++)
                if (part.Mesh.SurfaceGetMaterial(i).ResourceName == "cloth")
                    part.SetSurfaceOverrideMaterial(i, rags);
        }
        flame = FireIn(fire, FireTall);
        flame.Layers = Layer;
        torch.AddChild(flame);
        torch.AddChild(sparks);
        torch.AddChild(fumes);
    }

    private static void Paint(BaseMaterial3D paint)
    {
        if (paint.ResourceName != "ceramic") // the maze is darker than the studio it was made in, and has no sky for brass to mirror
            (paint.AlbedoColor, paint.Metallic) = (paint.AlbedoColor * 1.2f, paint.Metallic * 0.7f);
        if (paint.ResourceName == "cloth") // fibres catch the light at the edges
            (paint.RimEnabled, paint.Rim, paint.RimTint) = (true, 0.35f, 0.7f);
        if (paint.ResourceName == "feather")
            paint.MetallicSpecular = 0.3f;
    }

    /// <param name="eyes">Where the eyes are, relative to the figure's place on the floor; null = just stands there.</param>
    /// <param name="lean">-1 = left round the corner, 1 = right.</param>
    /// <param name="stride">One step per PI.</param>
    /// <param name="walk">0 = stands, 1 = walks.</param>
    /// <param name="way">Where it goes, relative to where it looks: x = right, y = forward.</param>
    public void Animate(float dt, Vector3? eyes, float crouch, float lean, float stride, float walk, bool sprinting, Vector2 way)
    {
        time += dt;
        // Backwards the legs run the other way round, sideways the hips turn
        bool back = way.Y < -0.01f;
        float aside = way == Vector2.Zero ? 0 : Mathf.Clamp(Mathf.Atan2(back ? -way.X : way.X, Mathf.Abs(way.Y)), -0.9f, 0.9f);
        float soft = 1 - Mathf.Exp(-10 * dt);
        going = Mathf.Lerp(going, walk, soft);
        running = Mathf.Lerp(running, sprinting ? 1 : 0.3f, soft); // even its walk is quick
        turned = Mathf.Lerp(turned, aside * going, soft);

        Array.Clear(pose);
        var place = Vector3.Zero;
        float cycle = (back ? -stride : stride) / Mathf.Tau, stand = (1 - going) * (1 - crouch);
        Mix("Stehen", time / moves["Stehen"].Length, stand, ref place);
        Mix("Ducken", 1.15f / moves["Ducken"].Length, (1 - going) * crouch, ref place);
        Mix("Schleichen", cycle, going * crouch, ref place);
        Mix("Gehen", cycle, going * (1 - crouch) * (1 - running), ref place);
        Mix("Rennen", cycle, going * (1 - crouch) * running, ref place);
        var hip = pose[hips].Normalized();
        var twist = new Quaternion(Vector3.Up, -turned);
        pose[spine] = hip.Inverse() * twist.Inverse() * hip * pose[spine].Normalized(); // the chest stays where it looks
        pose[hips] = twist * hip;
        if (Crawl.Much > 0)
        {
            // The back level, the head up
            pose[hips] = pose[hips].Normalized().Slerp(new Quaternion(Vector3.Right, 1.5f) * new Quaternion(Vector3.Back, 0.07f * Mathf.Sin(Crawl.Round * Mathf.Tau)), Crawl.Much);
            foreach (int bone in new[] { spine, skeleton.FindBone("chest") })
                pose[bone] = pose[bone].Normalized().Slerp(new Quaternion(Vector3.Right, 0.06f), Crawl.Much);
            pose[neck] = pose[neck].Normalized().Slerp(new Quaternion(Vector3.Right, -0.9f), Crawl.Much);
        }
        if (idle)
            Enliven(ref place);
        Loose(dt);
        Pose(place);

        // The head has to be where the player looks from: the body tilts just as much as the view, or a shoulder gets into it; the rest is a step
        var model = GetChild<Node3D>(0);
        (model.Position, model.Rotation) = (Vector3.Zero, new Vector3(0, Mathf.Pi, 0));
        model.Scale = Vector3.One * Size;
        if (eyes is { } goal)
        {
            Vector3 Neck() => model.Transform * skeleton.GetBoneGlobalPose(neck).Origin;
            goal -= NeckToEyes.Lerp(new Vector3(0, 0.1f, -0.17f) * Size, Crawl.Much);
            var at = Neck();
            model.Transform = new Transform3D(new Basis(Vector3.Back, -Main.LeanRoll * lean), Vector3.Zero) * model.Transform;
            at = Neck();
            model.Position += new Vector3(goal.X - at.X, 0, goal.Z - at.Z);
            skeleton.SetBonePosePosition(hips, skeleton.GetBonePosePosition(hips) + Vector3.Up * Mathf.Clamp((goal.Y - at.Y) / Size, -0.6f, 0.05f)); // the knees bend as far as the eyes are down
        }
        if (Crawl.Much > 0.5f)
            Kneel(Crawl.Round);
        else
        {
            Step(dt, stride / Mathf.Tau, Walking.To(Running, sprinting ? running : 0).To(Sneaking, crouch), back);
            Stand();
        }

        var stick = Torch.Way.Normalized();
        torch.Transform = new Transform3D((Frame(stick, Vector3.Forward) * TorchUpright).Scaled(Vector3.One * Size), Torch.Fire - stick * TorchFire * Size);
        // Never farther away than the arm is long: looking down or crouching the shoulder is behind the eyes
        Vector3 shoulder = GetChild<Node3D>(0).Transform * skeleton.GetBoneGlobalPose(right.Upper).Origin, hold = torch.Transform * new Vector3(0, TorchGrip, 0);
        float arm = (right.ToElbow.Length() + right.ToWrist.Length() * 1.12f) * Size;
        // softly, so the shoulder does not tug at it with every step; the arm stretches for the rest
        pulled = pulled.Lerp((shoulder - hold).LimitLength(Math.Max(0, shoulder.DistanceTo(hold) - arm)), 1 - Mathf.Exp(-9 * dt));
        torch.Position += pulled;
        Grip(right, torch.Transform * new Vector3(0, TorchGrip, 0), new Vector3(-0.35f, 0, -1).Lerp(new Vector3(-0.8f, -0.5f, -0.2f), Crawl.Much), stick, 1.25f, 1);
        if (Crawl.Much > 0.01f && eyes is { } from)
            Grip(left, CrawlHand(true, Crawl.Round, from), new Vector3(0.12f, -0.12f, -1), new Vector3(1, 0, 0), 0.12f, Crawl.Much); // flat on the floor
        else
            Grip(left, Reach.At, Reach.Along, Vector3.Up.Rotated(Vector3.Back, -Reach.Turn), Hold.Curl, Reach.Much);
    }

    private static readonly Basis TorchUpright = Frame(Vector3.Up, Vector3.Forward).Transposed();

    /// <summary>
    /// A turned frame: its first axis is a, its second as close to b as possible.
    /// </summary>
    private static Basis Frame(Vector3 a, Vector3 b)
    {
        a = a.Normalized();
        b = (b - a * a.Dot(b)).Normalized();
        return new Basis(a, b, a.Cross(b));
    }

    /// <summary>
    /// Puts the fist of an arm around a point: shoulder and elbow follow. All of it relative to the figure.
    /// </summary>
    private void Grip(Arm arm, Vector3 point, Vector3 along, Vector3 thumb, float curl, float much)
    {
        float stretch = 1;
        if (much > 0.001f)
        {
            var inside = GetChild<Node3D>(0).Transform.AffineInverse();
            var turned = inside.Basis.Orthonormalized();
            var hand = Frame(turned * along, turned * thumb) * Frame(arm.Along, arm.Thumb).Transposed();
            Vector3 shoulder = skeleton.GetBoneGlobalPose(arm.Upper).Origin, way = inside * point - hand * arm.Grip - shoulder;
            float upper = arm.ToElbow.Length(), fore = arm.ToWrist.Length(), far = Mathf.Max(way.Length(), 0.1f);
            stretch = Mathf.Clamp(far / (upper + fore) * 1.002f, 1, 1.25f); // cheats a little where the arm is too short
            (upper, fore) = (upper * stretch, fore * stretch);
            far = Math.Min(far, (upper + fore) * 0.999f);
            var straight = way.Normalized();
            var elbow = new Vector3(arm.Side * 0.55f, -1, -0.35f).Lerp(new Vector3(arm.Side, 0.2f, -0.7f), Crawl.Much);
            elbow = (elbow - straight * straight.Dot(elbow)).Normalized();
            float near = Mathf.Clamp((upper * upper + far * far - fore * fore) / (2 * upper * far), -1, 1);
            Vector3 one = straight * near + elbow * Mathf.Sqrt(1 - near * near), two = straight * far - one * upper;
            Turn(arm.Upper, Frame(one, -elbow) * Frame(arm.ToElbow, Vector3.Back).Transposed());
            Turn(arm.Fore, Frame(two, -elbow) * Frame(arm.ToWrist, Vector3.Back).Transposed());
            Turn(arm.Hand, hand);
            for (int i = 0; i < 10; i++)
            {
                float bend = curl * (1 + 0.05f * Mathf.Sin(time * 0.9f + i * 1.3f)); // never quite still
                var fist = i >= 8 ? new Quaternion(arm.ThumbFold, bend * 0.45f - (arm == left ? Hold.Thumb * 0.5f : 0)) : new Quaternion(arm.Thumb, -arm.Side * bend * (i % 2 == 0 ? 0.8f : 1.1f));
                skeleton.SetBonePoseRotation(arm.Fingers[i], skeleton.GetBonePoseRotation(arm.Fingers[i]).Slerp(fist, much));
            }
        }
        stretch = Mathf.Lerp(1, stretch, much);
        skeleton.SetBonePosePosition(arm.Fore, arm.ToElbow * stretch);
        skeleton.SetBonePosePosition(arm.Hand, arm.ToWrist * stretch);

        void Turn(int bone, Basis goal)
        {
            var parent = skeleton.GetBoneGlobalPose(skeleton.GetBoneParent(bone)).Basis.GetRotationQuaternion();
            skeleton.SetBonePoseRotation(bone, skeleton.GetBonePoseRotation(bone).Slerp(parent.Inverse() * goal.GetRotationQuaternion(), much));
        }
    }
}
