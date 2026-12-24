using Godot;

namespace Labryothek;

/// <summary>
/// The feet of the player: each stays where it came down until its next step, the knees follow. The moves of the figure only give the rest of the body.
/// </summary>
public partial class PlayerFigure
{
    /// <param name="Round">Cells for two steps.</param>
    /// <param name="Stand">Part of the round a foot is on the floor.</param>
    /// <param name="Lift">How high it is swung, in cells.</param>
    /// <param name="Strike">How the foot comes down (- = heel first).</param>
    /// <param name="Push">How far the heel is up when it leaves the floor.</param>
    public readonly record struct Gait(float Round, float Stand, float Lift, float Strike, float Push)
    {
        public Gait To(Gait other, float much) => new(Mathf.Lerp(Round, other.Round, much), Mathf.Lerp(Stand, other.Stand, much), Mathf.Lerp(Lift, other.Lift, much),
                                                      Mathf.Lerp(Strike, other.Strike, much), Mathf.Lerp(Push, other.Push, much));
        public float Reach => Round * Stand / 2;
    }

    public static readonly Gait Walking = new(1.7f, 0.3f, 0.07f, -0.28f, 0.75f), Running = new(2.2f, 0.24f, 0.14f, -0.1f, 1), Sneaking = new(1, 0.5f, 0.05f, 0.05f, 0.6f);

    private sealed class Foot
    {
        public int Thigh, Shin, Ankle, Toe;
        public Vector3 Hip, ToKnee, ToAnkle, Rest; // of the model at rest
        public float ToToe, Side, Round;
        public Vector2 At, From;                   // on the floor of the maze
        public float Yaw, FromYaw, Height, FromHeight, Pitch, Since, Settling, Last, Swung; // Swung: 0..1 on its way through the air
        public bool Up, Walks;
    }

    private Foot[] feet = null!;
    private Vector2 wasAt, heading = Vector2.Up;

    /// <summary>
    /// Where the feet stand on the floor of the maze and whether they do, for the check.
    /// </summary>
    public IEnumerable<(Vector3 Sole, bool Down, bool Toe)> Soles => feet.Select(f => (skeleton.GlobalTransform * (skeleton.GetBoneGlobalPose(f.Ankle) * new Vector3(0, -f.Rest.Y, f.Pitch > 0 ? f.ToToe : -0.075f - f.Rest.Z)), !f.Up, f.Pitch > 0));

    private void FindFeet() => feet = new[] { "L", "R" }.Select(side =>
    {
        int Bone(string name) => skeleton.FindBone(name + side);
        Vector3 At(string name) => skeleton.GetBoneGlobalRest(Bone(name)).Origin;
        return new Foot
        {
            Thigh = Bone("thigh"), Shin = Bone("shin"), Ankle = Bone("foot"), Toe = Bone("toe"), Side = side == "L" ? 1 : -1, Round = side == "L" ? 0 : 0.5f,
            Hip = At("thigh"), ToKnee = At("shin") - At("thigh"), ToAnkle = At("foot") - At("shin"), Rest = At("foot"), ToToe = At("toe").Z - At("foot").Z
        };
    }).ToArray();

    /// <summary>
    /// Moves the feet on.
    /// </summary>
    /// <param name="round">Where in the two steps it is, in rounds.</param>
    private void Step(float dt, float round, Gait gait, bool back)
    {
        var here = GlobalTransform;
        var hip = here * (GetChild<Node3D>(0).Transform * skeleton.GetBoneGlobalPose(hips).Origin);
        var moved = new Vector2(here.Origin.X, here.Origin.Z) - wasAt;
        wasAt += moved;
        bool walks = going > 0.05f && moved.Length() > 0.00001f && moved.Length() < 0.5f;
        if (walks)
            heading = heading.Dot(moved) < 0 ? moved.Normalized() : (heading + moved.Normalized() * Math.Min(1, 14 * dt)).Normalized(); // turns back at once
        Vector2 ahead = new(-here.Basis.Z.X, -here.Basis.Z.Z), right = new(here.Basis.X.X, here.Basis.X.Z);
        ahead = ahead.Rotated(turned);
        right = right.Rotated(turned);
        float facing = Mathf.Atan2(ahead.X, -ahead.Y);

        foreach (var foot in feet)
        {
            var home = new Vector2(hip.X, hip.Z) - right * foot.Side * 0.062f + ahead * (0.015f - foot.Side * 0.025f * (1 - going));
            float p = Mathf.PosMod(round + foot.Round, 1), way = facing - foot.Side * 0.12f;
            if (foot.At.DistanceTo(home) > 0.9f) // put somewhere else
                (foot.At, foot.Yaw, foot.Up, foot.Height, foot.Pitch, foot.Last) = (home, way, false, 0, 0, p);
            void Rise()
            {
                (foot.From, foot.FromYaw, foot.FromHeight) = (foot.At, foot.Yaw, foot.Height);
                (foot.Up, foot.Since, foot.Settling) = (true, p, 0);
            }
            if (walks)
            {
                if (!foot.Walks && foot.Up) // was just coming to rest
                    Rise();
                var landing = home + heading * (gait.Round * (1 - p) + gait.Reach);
                if (foot.Up && p < foot.Last - 0.5f)
                    (foot.Up, foot.At) = (false, home + heading * (gait.Reach - gait.Round * p));
                else if (!foot.Up && (p >= gait.Stand || (home - foot.At).Dot(heading) > gait.Reach + 0.03f && p < 0.9f))
                    Rise();
                if (foot.Up)
                {
                    float t = foot.Swung = Mathf.Clamp((p - foot.Since) / Math.Max(1 - foot.Since, 0.05f), 0, 1);
                    foot.At = foot.From.Lerp(landing, 0.75f * Mathf.SmoothStep(0, 1, t) + 0.25f * t);
                    foot.Yaw = Mathf.LerpAngle(foot.FromYaw, way, t);
                    foot.Height = foot.FromHeight * (1 - t) + gait.Lift * Mathf.Sin(Mathf.Pi * Mathf.Pow(t, 0.85f));
                    foot.Pitch = back ? gait.Push * 0.6f * t : Mathf.Lerp(gait.Push, gait.Strike, Mathf.SmoothStep(0, 0.85f, t)) + gait.Push * 0.3f * Mathf.Sin(Mathf.Pi * Math.Min(1, t * 1.8f));
                }
                else
                {
                    float t = Math.Min(1, p / gait.Stand);
                    foot.Height = Mathf.MoveToward(foot.Height, 0, dt);
                    foot.Pitch = back ? gait.Push * 0.6f * (1 - Mathf.SmoothStep(0, 0.4f, t))
                                      : gait.Strike * (1 - Mathf.SmoothStep(0, 0.22f, t)) + gait.Push * Mathf.Pow(Mathf.SmoothStep(0.45f, 1, t), 1.5f);
                }
            }
            else
            {
                if (foot.Walks && foot.Up)
                    Rise();
                bool other = feet.Any(f => f != foot && f.Up);
                // While it turns on the spot a foot waits until the twist is felt; at last both stand straight again
                float twisted = !idle ? 0.45f : feetTurn.Rests ? 0.14f : 0.5f;
                if (!foot.Up && !other && (foot.At.DistanceTo(home) > (idle ? 0.045f : 0.06f) || Mathf.Abs(Mathf.AngleDifference(foot.Yaw, way)) > twisted))
                    Rise();
                if (foot.Up)
                {
                    foot.Settling = Math.Min(1, foot.Settling + dt / (idle ? 0.46f : 0.24f));
                    float t = foot.Swung = Mathf.SmoothStep(0, 1, foot.Settling);
                    (foot.At, foot.Yaw) = (foot.From.Lerp(home, t), Mathf.LerpAngle(foot.FromYaw, way, t));
                    foot.Height = foot.FromHeight * (1 - t) + 0.025f * Mathf.Sin(Mathf.Pi * t);
                    foot.Up = foot.Settling < 1;
                }
                else
                    foot.Height = Mathf.MoveToward(foot.Height, 0, dt);
                foot.Pitch = Mathf.MoveToward(foot.Pitch, foot.Up && idle ? 0.35f * Mathf.Sin(Mathf.Pi * Math.Min(1, 1.5f * foot.Settling)) : 0, 5 * dt);
            }
            (foot.Last, foot.Walks) = (p, walks);
        }
    }

    /// <summary>
    /// Bends the legs so the feet are where they have to be; the hips come down as far as that takes.
    /// </summary>
    private void Stand()
    {
        var inside = (GlobalTransform * GetChild<Node3D>(0).Transform).AffineInverse();
        var goals = feet.Select(foot =>
        {
            var turn = new Basis(Vector3.Up, inside.Basis.Orthonormalized().GetEuler().Y - foot.Yaw + Mathf.Pi);
            var rock = turn * new Basis(Vector3.Right, foot.Pitch);
            var pivot = new Vector3(0, 0, foot.Pitch > 0 ? foot.ToToe : -0.075f - foot.Rest.Z);
            return (turn, rock, ankle: inside * new Vector3(foot.At.X, foot.Height, foot.At.Y) + turn * pivot + rock * (new Vector3(0, foot.Rest.Y, 0) - pivot));
        }).ToList();

        Vector3 Hip(Foot foot) => skeleton.GetBoneGlobalPose(foot.Thigh).Origin;
        float drop = 0;
        foreach (var (foot, goal) in feet.Zip(goals))
            {
                // A foot that just left the floor or is about to come down counts in part, or the whole body would drop from one frame to the next
                float counts = foot.Up ? Math.Max(1 - Mathf.SmoothStep(0, 0.35f, foot.Swung), Mathf.SmoothStep(0.65f, 1, foot.Swung)) : 1;
                var way = Hip(foot) - goal.ankle;
                float far = (foot.ToKnee.Length() + foot.ToAnkle.Length()) * 0.997f, aside = way.X * way.X + way.Z * way.Z;
                drop = Math.Max(drop, counts * (way.Y - Mathf.Sqrt(Math.Max(0, far * far - aside))));
            }
        skeleton.SetBonePosePosition(hips, skeleton.GetBonePosePosition(hips) + Vector3.Down * Math.Min(drop, 0.3f));

        foreach (var (foot, goal) in feet.Zip(goals))
        {
            Leg(foot, goal.ankle, goal.turn * Vector3.Back);
            Face(foot.Ankle, goal.rock);
            Face(foot.Toe, goal.turn * new Basis(Vector3.Right, foot.Pitch > 0 ? foot.Pitch * (foot.Up ? 0.6f : 0.12f) : foot.Pitch));
        }
    }

    private void Leg(Foot foot, Vector3 ankle, Vector3 knee)
    {
        float upper = foot.ToKnee.Length(), lower = foot.ToAnkle.Length();
        var way = ankle - skeleton.GetBoneGlobalPose(foot.Thigh).Origin;
        float far = Mathf.Clamp(way.Length(), 0.15f, (upper + lower) * 0.999f);
        way = way.Normalized();
        knee = (knee - way * way.Dot(knee)).Normalized();
        float near = Mathf.Clamp((upper * upper + far * far - lower * lower) / (2 * upper * far), -1, 1);
        Vector3 one = way * near + knee * Mathf.Sqrt(1 - near * near), two = way * far - one * upper;
        Face(foot.Thigh, Frame(one, knee) * Frame(foot.ToKnee, Vector3.Back).Transposed());
        Face(foot.Shin, Frame(two, knee) * Frame(foot.ToAnkle, Vector3.Back).Transposed());
    }

    /// <summary>
    /// Turns a bone, in the space of the model.
    /// </summary>
    private void Face(int bone, Basis goal) =>
        skeleton.SetBonePoseRotation(bone, skeleton.GetBoneGlobalPose(skeleton.GetBoneParent(bone)).Basis.GetRotationQuaternion().Inverse() * goal.GetRotationQuaternion());

    // ---- On all fours ----

    public const float CrawlRound = 0.52f; // cells for one step of each hand
    private const float CrawlStand = 0.6f;

    /// <summary>
    /// A hand or knee while crawling: how far ahead of its middle place, and how high. On the floor it stays where it is.
    /// </summary>
    public static (float Ahead, float Height) Crawling(float round)
    {
        float p = Mathf.PosMod(round, 1), reach = CrawlRound * CrawlStand / 2;
        if (p < CrawlStand)
            return (Mathf.Lerp(reach, -reach, p / CrawlStand), 0);
        float t = (p - CrawlStand) / (1 - CrawlStand);
        return (Mathf.Lerp(-reach, reach, Mathf.SmoothStep(0, 1, t)), 0.055f * Mathf.Sin(Mathf.Pi * t));
    }

    /// <summary>
    /// Kneels: the thighs down to the floor, the shins flat behind them, opposite to the hands.
    /// </summary>
    private void Kneel(float round)
    {
        foreach (var foot in feet)
        {
            var (ahead, height) = Crawling(round + (foot.Side > 0 ? 0.5f : 0));
            var hip = skeleton.GetBoneGlobalPose(foot.Thigh).Origin;
            var knee = new Vector3(hip.X + foot.Side * 0.03f, 0.07f + height / Size * 0.5f, hip.Z + ahead / Size * 0.8f);
            var down = (knee - hip).Normalized();
            Face(foot.Thigh, Frame(down, Vector3.Back) * Frame(foot.ToKnee, Vector3.Back).Transposed());
            Face(foot.Shin, Frame(new Vector3(0, -0.02f, -1), Vector3.Down) * Frame(foot.ToAnkle, Vector3.Back).Transposed());
            Face(foot.Ankle, new Basis(Vector3.Right, 1.45f));
            Face(foot.Toe, new Basis(Vector3.Right, 1.3f));
            foot.At = Vector2.One * -99; // stands up anew
        }
    }
}
