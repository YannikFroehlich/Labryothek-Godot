using Godot;

namespace Labryothek;

/// <summary>
/// The player's figure while nobody plays it, in the main menu: somebody who stands there and waits. It rests more than it moves; when it looks somewhere,
/// the head goes first, the chest follows, then the hips, and only for a long way the feet. What it holds goes along with the body. Nothing of it is a loop.
/// </summary>
public partial class PlayerFigure
{
    /// <summary>
    /// Comes to its goal softly; with less than 1 for "firm" it swings a little beyond. For what has weight and hangs on something else.
    /// </summary>
    private struct Spring
    {
        public Vector3 At, Speed;

        public void To(Vector3 goal, float quick, float dt, float firm = 1)
        {
            for (float left = dt; left > 0; left -= 0.01f)
            {
                float step = Math.Min(left, 0.01f);
                Speed += ((goal - At) * quick - 2 * firm * Speed) * quick * step;
                At += Speed * step;
            }
        }
    }

    /// <summary>
    /// How people move on purpose: after a moment it sets off, is fastest in the middle and arrives without a jolt, in a time that was clear from the start
    /// (the way with the least jerk). A new goal takes over in full motion.
    /// </summary>
    private struct Glide
    {
        public Vector3 At, Speed;
        private Vector3 push, next, c0, c1, c2, c3, c4, c5;
        private float waits, wanted, takes, since;
        private bool waiting;

        public bool Rests => !waiting && since >= takes;

        public void Go(Vector3 goal, float seconds, float after = 0) => (next, wanted, waits, waiting) = (goal, Math.Max(seconds, 0.1f), after, true);

        public void Move(float dt)
        {
            if (waiting && (waits -= dt) <= 0)
            {
                (waiting, takes, since) = (false, wanted, 0);
                float t = takes, t2 = t * t, t3 = t2 * t;
                var way = next - At;
                (c0, c1, c2) = (At, Speed, push / 2);
                c3 = (20 * way - 12 * t * Speed - 3 * t2 * push) / (2 * t3);
                c4 = (-30 * way + 16 * t * Speed + 3 * t2 * push) / (2 * t3 * t);
                c5 = (12 * way - 6 * t * Speed - t2 * push) / (2 * t3 * t2);
            }
            if (since >= takes)
            {
                (Speed, push) = (Vector3.Zero, Vector3.Zero);
                return;
            }
            float s = since = Math.Min(since + dt, takes);
            At = c0 + s * (c1 + s * (c2 + s * (c3 + s * (c4 + s * c5))));
            Speed = c1 + s * (2 * c2 + s * (3 * c3 + s * (4 * c4 + s * 5 * c5)));
            push = 2 * c2 + s * (6 * c3 + s * (12 * c4 + s * 20 * c5));
        }
    }

    private enum Sight { Ahead, Viewer, Aside, Behind, Flame, Floor, Above }
    private enum Habit { Scarf, Vials, Neck }

    private readonly Random mind = new();
    private readonly FastNoiseLite sways = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 1, FractalOctaves = 2 };
    private bool idle, sighs; // sighs: with the next breath
    private Glide gaze, trunk, pelvis, feetTurn, weight, fear, reaching, tires; // gaze to feetTurn: x = to the right, y = up. weight: 1 = all of it on the left leg
    private Spring hand = new() { At = new Vector3(0.195f, 0.815f, -0.165f) }, tilt = new() { At = new Vector3(0.12f, 0.95f, -0.22f) }, dangle;
    private Vector3 looksAt, sunk; // sunk: how far the chest is from where it stands at rest, relative to the figure
    private float looksFor = 1.5f, settlesIn = 9, leansFor = 2, tiresIn = 6, gestureIn = 7, gesture = -1, stretch;
    private float breath, breathes = 4.2f, deep = 1, held, air = -1; // air: -1 = out, 1 = in
    private Sight sight;
    private Habit habit;

    /// <summary>
    /// How far it has turned on the spot, clockwise.
    /// </summary>
    public float TurnedAway => feetTurn.At.X;

    private float Between(float low, float high) => low + (high - low) * (float)mind.NextDouble();

    /// <summary>
    /// Never still, never the same, and never fast: -1..1.
    /// </summary>
    private float Sway(int which, float pace) => 1.6f * sways.GetNoise2D(time * pace, which * 37.7f);

    /// <param name="viewer">Who looks at it, in the world.</param>
    /// <param name="noise">Where something moves behind it.</param>
    public void Idle(float dt, Vector3 viewer, Vector3? noise)
    {
        idle = true;
        // Where a point is, as seen by it before it turned
        Vector3 Way(Vector3 at)
        {
            var way = new Basis(Vector3.Up, TurnedAway) * (GlobalTransform.AffineInverse() * at - Vector3.Up * 0.9f);
            return new Vector3(Mathf.Atan2(way.X, -way.Z), Mathf.Atan2(way.Y, new Vector2(way.X, way.Z).Length()), 0);
        }

        looksFor -= dt;
        if (looksFor <= 0 && gesture < 0)
            LookElsewhere(Way(viewer), noise is { } there ? Way(there) : null);
        settlesIn -= dt;
        if (settlesIn <= 0 && gaze.Rests) // now and then the head finds a more comfortable place
        {
            gaze.Go(looksAt + new Vector3(Between(-0.07f, 0.07f), Between(-0.04f, 0.04f), 0), Between(0.5f, 0.9f));
            settlesIn = Between(1.8f, 4.5f);
        }
        gaze.Move(dt);
        trunk.Move(dt);
        pelvis.Move(dt);
        feetTurn.Move(dt);
        fear.Move(dt);

        // Nobody stands on both legs alike for long. Before a foot is lifted, the weight goes over to the other one
        leansFor -= dt;
        var lifted = feet.FirstOrDefault(f => f.Up);
        if (lifted != null)
        {
            if (leansFor < 90)
                weight.Go(Vector3.Right * -lifted.Side * 0.75f, 0.4f);
            leansFor = 99;
        }
        else if (leansFor > 90)
            leansFor = 0.15f; // and comes to rest again
        else if (leansFor <= 0)
        {
            float to = Between(0.45f, 1) * (weight.At.X > 0 ? -1 : 1);
            if (mind.Next(4) == 0)
                to *= -0.6f; // only a little easier on the same leg
            weight.Go(Vector3.Right * to, Between(1.3f, 2.2f));
            leansFor = Between(5, 13);
        }
        weight.Move(dt);
        Breathe(dt);

        // The torch hangs on the body: it goes where that goes, with its own weight a little later. The arm tires, sinks and is lifted again
        tiresIn -= dt;
        if (tiresIn <= 0)
        {
            bool sinks = tires.At.Y > -0.02f;
            tires.Go(new Vector3(Between(-0.012f, 0.012f), sinks ? Between(-0.055f, -0.03f) : Between(-0.005f, 0.02f), Between(-0.015f, 0.01f)), sinks ? Between(3, 6) : Between(0.7f, 1.1f));
            tiresIn = Between(7, 14);
        }
        tires.Move(dt);
        float turnedTo = trunk.At.X - TurnedAway, scared = fear.At.X, far = Mathf.Clamp(Mathf.Abs(gaze.At.X - TurnedAway) - 0.3f, 0, 1);
        var hold = new Vector3(0.195f, 0.815f, -0.165f) + tires.At + new Vector3(0.004f * Sway(1, 0.35f), 0.005f * Sway(2, 0.3f) + 0.0045f * air, 0.004f * Sway(3, 0.3f));
        hold += new Vector3(0.01f, 0.04f, -0.03f) * far + new Vector3(-0.02f, 0.05f, -0.03f) * scared; // up, to see farther
        if (gaze.At.Y < -0.3f && sight == Sight.Floor)
            hold += new Vector3(-0.03f, -0.07f, -0.04f) * Mathf.SmoothStep(-0.3f, -0.5f, gaze.At.Y);
        hand.To(hold.Rotated(Vector3.Up, -0.62f * turnedTo) + sunk, 6.5f, dt, 0.85f);
        var upright = new Vector3(0.14f + 0.02f * Sway(4, 0.4f), 0.95f, -0.22f + 0.02f * Sway(5, 0.4f) - 0.5f * tires.At.Y);
        tilt.To(upright.Rotated(Vector3.Up, -0.7f * turnedTo) - 0.4f * hand.Speed, 7, dt, 0.7f);
        Torch = (hand.At, tilt.At);
        // The free arm hangs from the shoulder: it stays behind and swings out
        dangle.To(new Vector3(-1.1f * weight.Speed.X * 0.05f, 0, -0.1f * trunk.Speed.X), 5, dt, 0.35f);

        Gesture(dt, scared, turnedTo);
        Animate(dt, null, 0, 0, 0, 0, false, Vector2.Zero);
        idle = false;
    }

    /// <summary>
    /// Finds something else to look at. Most of the time nothing special.
    /// </summary>
    private void LookElsewhere(Vector3 viewer, Vector3? noise)
    {
        var before = sight;
        if (before == Sight.Behind)
            sight = Sight.Ahead; // it was nothing
        else
            do
                sight = mind.Next(16) switch { < 5 => Sight.Ahead, < 8 => Sight.Viewer, < 12 => Sight.Aside, 12 => Sight.Behind, 13 => Sight.Flame, 14 => Sight.Floor, _ => Sight.Above };
            while (sight == before && sight != Sight.Aside || sight == Sight.Behind && noise == null);
        looksAt = sight switch
        {
            Sight.Viewer => viewer,
            Sight.Aside => new Vector3((looksAt.X > 0 ? -1 : 1) * Between(0.3f, 1), Between(-0.12f, 0.08f), 0),
            Sight.Behind => noise!.Value.X > 0 ? noise.Value : noise.Value + Vector3.Right * Mathf.Tau, // over the shoulder with the torch
            Sight.Flame => new Vector3(0.55f, 0.02f, 0),
            Sight.Floor => new Vector3(Between(-0.35f, 0.35f), -0.5f, 0),
            Sight.Above => new Vector3(Between(-0.45f, 0.45f), 0.36f, 0),
            _ => new Vector3(Between(-0.2f, 0.2f), Between(-0.16f, -0.05f), 0)
        };
        looksFor = sight switch { Sight.Ahead => Between(3.5f, 7), Sight.Viewer => Between(3, 6), Sight.Behind => Between(3.4f, 4.6f), Sight.Aside => Between(2.4f, 5.5f), _ => Between(2, 3.6f) };

        bool scared = sight == Sight.Behind;
        float way = gaze.At.DistanceTo(looksAt), far = Mathf.Abs(looksAt.X);
        float seconds = scared ? 0.32f + 0.2f * way : (0.5f + 0.5f * way) * Between(0.9f, 1.25f); // a longer way takes longer, but not as much longer
        gaze.Go(looksAt, seconds);
        settlesIn = seconds + Between(1.5f, 4);
        // The rest of the body follows, each part later, slower and less far
        float along = far > 0.5f ? Mathf.Lerp(0.5f, 0.82f, Mathf.Clamp(2 * far - 1, 0, 1)) : 0.35f;
        trunk.Go(new Vector3(looksAt.X * along, looksAt.Y * 0.45f, 0), seconds * 1.45f, scared ? 0.09f : Between(0.12f, 0.22f));
        pelvis.Go(new Vector3(looksAt.X * along * 0.75f, 0, 0), seconds * 1.75f, scared ? 0.18f : Between(0.25f, 0.4f));
        feetTurn.Go(Vector3.Right * (far > 0.8f ? Mathf.Clamp(looksAt.X, -2.6f, 2.6f) * 0.52f : 0), scared ? 1 : 1.5f + 0.4f * Mathf.Abs(TurnedAway), scared ? 0.22f : Between(0.4f, 0.6f));
        if (scared)
        {
            fear.Go(Vector3.Right, 0.35f);
            held = Between(0.8f, 1.3f);
        }
        else if (before == Sight.Behind)
        {
            fear.Go(Vector3.Zero, 2.6f, 0.3f);
            sighs = true;
        }
    }

    /// <summary>
    /// In, more slowly out, and a rest. No breath is like the last, and in a fright it stops.
    /// </summary>
    private void Breathe(float dt)
    {
        held -= dt;
        if (held > 0)
            return;
        breath += dt / Mathf.Lerp(breathes, 1.9f, fear.At.X);
        if (breath >= 1)
        {
            breath -= 1;
            breathes = Between(3.6f, 4.9f);
            deep = sighs || mind.Next(9) == 0 ? 1.9f : Between(0.75f, 1.2f);
            sighs = false;
        }
        float full = breath < 0.4f ? Mathf.SmoothStep(0, 0.4f, breath) : Mathf.Pow(1 - Mathf.SmoothStep(0.4f, 0.92f, breath), 1.35f);
        air = Mathf.Lerp(air, 2 * full * Mathf.Lerp(deep, 1.4f, fear.At.X) - 1, 1 - Mathf.Exp(-9 * dt)); // softly: after a fright it is another breath
    }

    /// <summary>
    /// Now and then the free hand pulls the scarf up or feels whether the vials are still there, or it stretches its neck.
    /// </summary>
    private void Gesture(float dt, float scared, float turnedTo)
    {
        gestureIn -= dt;
        if (gestureIn <= 0 && scared < 0.05f && gesture < 0 && gaze.Rests && Mathf.Abs(gaze.At.X) < 0.7f)
        {
            habit = (Habit)(((int)habit + 1 + mind.Next(2)) % 3);
            (gesture, gestureIn) = (0, Between(10, 20));
            looksFor = Math.Max(looksFor, 0.4f);
            if (habit == Habit.Vials) // it looks what the hand does there
            {
                gaze.Go(new Vector3(-0.22f, -0.5f, 0), 0.7f, 0.1f);
                looksAt = new Vector3(-0.22f, -0.5f, 0);
            }
            if (habit != Habit.Neck)
                reaching.Go(Vector3.Right, 0.95f);
            stretch = Between(0.8f, 1) * (mind.Next(2) * 2 - 1);
        }
        if (gesture >= 0)
        {
            float was = gesture;
            gesture += dt;
            if (was < 2.1f && gesture >= 2.1f)
                reaching.Go(Vector3.Zero, 1.15f);
            if (gesture > 3.4f)
                gesture = -1;
        }
        reaching.Move(dt);
        // Two tugs, the second one weaker
        float tug = gesture < 0 ? 0 : Mathf.Exp(-Mathf.Pow((gesture - 1.2f) / 0.16f, 2)) + 0.6f * Mathf.Exp(-Mathf.Pow((gesture - 1.75f) / 0.17f, 2));
        bool scarf = habit == Habit.Scarf;
        var goal = scarf ? new Vector3(-0.03f, 0.78f + 0.016f * tug, -0.1f) : new Vector3(-0.034f + 0.014f * tug, 0.645f - 0.004f * tug, -0.1f);
        Reach = (goal.Rotated(Vector3.Up, -0.8f * turnedTo) + sunk, reaching.At.X, 0.25f, new Vector3(0.9f, scarf ? 0.5f : 0.15f, -0.25f).Rotated(Vector3.Up, -0.8f * turnedTo));
    }

    /// <summary>
    /// What <see cref="Idle"/> adds to the pose. A bone turns within the one it hangs on: x = forward, y = to its left, z = over to its right.
    /// </summary>
    private void Enliven(ref Vector3 place)
    {
        void Turn(string bone, float x, float y, float z)
        {
            int at = skeleton.FindBone(bone);
            pose[at] = Quaternion.FromEuler(new Vector3(x, y, z)) * pose[at].Normalized();
        }
        float side = weight.At.X, scared = fear.At.X, low = -(pelvis.At.X - TurnedAway), body = -(trunk.At.X - TurnedAway), head = -(gaze.At.X - trunk.At.X);
        head = 1.05f * Mathf.Tanh(head / 1.05f); // nobody turns it all the way round
        // It keeps its balance all the time, over the ankles
        float ahead = 0.009f * Sway(6, 0.28f) + 0.003f * Sway(7, 1.1f), over = 0.007f * Sway(8, 0.24f) + 0.002f * Sway(9, 1.2f);
        var shift = new Vector3(0.05f * side + over, -0.01f * side * side - 0.022f * scared + 0.0015f * air, ahead - 0.018f * scared - 0.004f * air);
        place += shift;
        // The hip rises over the leg that carries, the shoulders go the other way to stay above it
        Turn("hips", 0.04f * scared + 0.4f * ahead, 0.3f * low + 0.05f * side, -0.075f * side);
        Turn("spine", 0.05f * scared - 0.008f * air, 0.35f * (body - 0.3f * low), 0.075f * side - 0.03f * body);
        Turn("chest", 0.05f * scared - 0.03f * air - 0.25f * trunk.At.Y, 0.65f * (body - 0.3f * low) - 0.05f * side, 0.045f * side - 0.5f * over);
        // The shoulders rise with the breath, most of all with a deep one
        float lift = 0.03f * air + 0.11f * scared, loosen = gesture >= 0 && habit == Habit.Neck ? Mathf.SmoothStep(0, 1.1f, gesture) * (1 - Mathf.SmoothStep(1.9f, 3.3f, gesture)) : 0;
        Turn("clavL", 0, 0.02f * air, lift + 0.05f * loosen * (1 - stretch) + 0.012f * Sway(10, 0.2f));
        Turn("clavR", 0, -0.02f * air, -lift - 0.05f * loosen * (1 + stretch));
        Turn("armL", 0.02f * Sway(11, 0.25f) + dangle.At.Z * 0.6f, 0, dangle.At.X + 0.012f * Sway(12, 0.22f) + 0.03f * side);
        Turn("foreL", -0.03f * Sway(13, 0.2f) - 0.05f - 0.25f * Mathf.Abs(dangle.At.Z), 0, 0);
        for (int i = 0; i < 8; i++) // the fingers are half open, each for itself
            pose[left.Fingers[i]] = new Quaternion(left.Thumb, -left.Side * (0.1f + 0.09f * Sway(20 + i / 2, 0.17f))) * pose[left.Fingers[i]].Normalized();
        // Turning it the head goes down a little and over to the side; then it is held a little askew
        float nod = 0.045f * Mathf.Min(1.5f, Mathf.Abs(gaze.Speed.X)), askew = 0.05f * Sway(14, 0.09f);
        Turn("neck", -0.35f * gaze.At.Y + 0.02f * air + 0.4f * nod + 0.06f * loosen, 0.4f * head + 0.012f * Sway(15, 0.2f), -0.06f * head - 0.03f * side + 0.13f * stretch * loosen);
        Turn("head", -0.5f * gaze.At.Y + 0.012f * air - 0.03f * scared + 0.6f * nod + 0.012f * Sway(16, 0.23f) + 0.07f * loosen, 0.6f * head + 0.014f * Sway(17, 0.19f), -0.1f * head + askew + 0.2f * stretch * loosen);
        // For the hands: the figure looks along -z, its model along +z
        sunk = new Vector3(-0.8f * shift.X, shift.Y + 0.006f * air, -shift.Z) * Size;
    }
}
