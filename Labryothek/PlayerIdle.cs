using Godot;

namespace Labryothek;

/// <summary>
/// The player's figure while nobody plays it, in the main menu: it breathes, shifts its weight and looks around. First the head turns, then the chest, then the feet
/// follow; the torch comes after. Nothing of it is a loop.
/// </summary>
public partial class PlayerFigure
{
    /// <summary>
    /// Comes to its goal softly; with less than 1 for "firm" it swings a little beyond.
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

    private enum Sight { Viewer, Aside, Behind, Flame, Floor, Above }

    private readonly Random mind = new();
    private bool idle;
    private Spring gaze, trunk, feetTurn, weight, reaching, fear, hand = new() { At = new Vector3(0.22f, 0.86f, -0.22f) }, tilt = new() { At = new Vector3(0.12f, 0.95f, -0.22f) }; // gaze, trunk, feetTurn: x = to the right, y = up
    private Vector3 looksAt, aim, dart, leans = Vector3.Right * 0.6f;
    private float looksFor, dartsIn, leansFor = 3, gestureIn = 5, gesture = -1, breath;
    private Sight sight;
    private bool atScarf;

    /// <summary>
    /// How far it has turned on the spot, clockwise.
    /// </summary>
    public float TurnedAway => feetTurn.At.X;

    /// <param name="viewer">Who looks at it, in the world.</param>
    /// <param name="noise">Where something moves behind it.</param>
    public void Idle(float dt, Vector3 viewer, Vector3? noise)
    {
        idle = true;
        float Between(float low, float high) => low + (high - low) * (float)mind.NextDouble();
        // Where a point is, as seen by it before it turned
        Vector3 Way(Vector3 at)
        {
            var way = new Basis(Vector3.Up, TurnedAway) * (GlobalTransform.AffineInverse() * at - Vector3.Up * 0.9f);
            return new Vector3(Mathf.Atan2(way.X, -way.Z), Mathf.Atan2(way.Y, new Vector2(way.X, way.Z).Length()), 0);
        }

        looksFor -= dt;
        if (looksFor <= 0)
        {
            var before = sight;
            do
                sight = mind.Next(12) switch { < 3 => Sight.Viewer, < 7 => Sight.Aside, < 9 => Sight.Behind, 9 => Sight.Flame, 10 => Sight.Floor, _ => Sight.Above };
            while (sight == before && sight != Sight.Aside || sight == Sight.Behind && noise == null);
            looksAt = sight switch
            {
                Sight.Aside => new Vector3((looksAt.X > 0 ? -1 : 1) * Between(0.35f, 1.05f), Between(-0.12f, 0.12f), 0),
                Sight.Flame => new Vector3(0.6f, 0.05f, 0),
                Sight.Floor => new Vector3(Between(-0.4f, 0.4f), -0.55f, 0),
                Sight.Above => new Vector3(Between(-0.5f, 0.5f), 0.4f, 0),
                _ => looksAt
            };
            looksFor = sight == Sight.Behind ? Between(2.6f, 3.8f) : sight == Sight.Viewer ? Between(2.5f, 5) : Between(1.3f, 3.2f);
            dart = Vector3.Zero;
            dartsIn = Between(0.7f, 1.5f);
        }
        if (sight == Sight.Viewer)
            looksAt = Way(viewer);
        else if (sight == Sight.Behind && noise is { } there)
            looksAt = Way(there) is var way && way.X > 0 ? way : way + Vector3.Right * Mathf.Tau; // over the shoulder with the torch
        dartsIn -= dt;
        if (dartsIn <= 0) // the eyes never rest on one point
            (dart, dartsIn) = (new Vector3(Between(-0.13f, 0.13f), Between(-0.05f, 0.05f), 0), Between(0.5f, 1.8f));

        bool scared = sight == Sight.Behind;
        float far = Mathf.Abs(looksAt.X);
        fear.To(Vector3.Right * (scared ? 1 : 0), scared ? 7 : 1.3f, dt);
        aim = aim.Lerp(looksAt + dart, 1 - Mathf.Exp(-13 * dt)); // even a fright takes a moment to reach the neck
        gaze.To(aim, scared ? 6.5f : 5.2f, dt, 0.9f);
        trunk.To(aim * new Vector3(far > 0.5f ? 0.8f : 0.45f, 0.5f, 0), scared ? 4.2f : 3.1f, dt);
        feetTurn.To(Vector3.Right * (far > 0.8f ? Mathf.Clamp(looksAt.X, -2.6f, 2.6f) * 0.52f : 0), scared ? 3 : 2, dt);

        leansFor -= dt;
        if (leansFor <= 0)
            (leans, leansFor) = (Vector3.Right * -Mathf.Sign(leans.X) * Between(0.45f, 1), Between(4, 9));
        weight.To(leans, 2.1f, dt);
        breath += dt * (1.5f + 1.7f * fear.At.X);

        // The torch goes where it looks, higher when it wants to see far; its weight pulls behind
        float turnedTo = trunk.At.X - TurnedAway, wave = Mathf.Sin(breath);
        var hold = new Vector3(0.22f, 0.86f, -0.22f) + new Vector3(0.01f * Mathf.Sin(time * 0.7f), 0.006f * wave + 0.007f * Mathf.Sin(time * 1.13f), 0.008f * Mathf.Sin(time * 0.53f));
        if (sight == Sight.Flame)
            hold += new Vector3(-0.05f, -0.03f, -0.02f);
        else if (sight is Sight.Aside or Sight.Behind)
            hold += new Vector3(0.01f, 0.045f, -0.035f);
        else if (sight == Sight.Floor)
            hold += new Vector3(-0.04f, -0.1f, -0.05f);
        hand.To(hold.Rotated(Vector3.Up, -0.55f * turnedTo), 4.6f, dt, 0.7f);
        tilt.To(new Vector3(0.12f, 0.95f, -0.22f).Rotated(Vector3.Up, -0.6f * turnedTo) - 0.45f * hand.Speed, 7, dt, 0.55f);
        Torch = (hand.At, tilt.At);

        // Now and then the free hand pulls the scarf up, or feels whether the vials are still there
        gestureIn -= dt;
        if (gestureIn <= 0 && !scared && gesture < 0)
            (gesture, gestureIn, atScarf) = (0, Between(9, 17), mind.Next(2) == 0);
        if (gesture >= 0)
            gesture = scared && gesture < 2 || gesture > 2.8f ? -1 : gesture + dt;
        float much = gesture < 0 ? 0 : Mathf.SmoothStep(0, 0.75f, gesture) * (1 - Mathf.SmoothStep(1.9f, 2.7f, gesture)), tug = Mathf.Sin(Mathf.Clamp((gesture - 0.8f) / 1.1f, 0, 1) * Mathf.Tau * 1.5f);
        reaching.To(Vector3.Right * much, 9, dt);
        var goal = atScarf ? new Vector3(-0.03f, 0.785f + 0.012f * tug, -0.1f) : new Vector3(-0.028f + 0.008f * tug, 0.645f, -0.1f);
        Reach = (goal.Rotated(Vector3.Up, -0.8f * turnedTo), Mathf.Clamp(reaching.At.X, 0, 1), 0.25f, new Vector3(0.9f, atScarf ? 0.5f : 0.15f, -0.25f).Rotated(Vector3.Up, -0.8f * turnedTo));

        Animate(dt, null, 0, 0, 0, 0, false, Vector2.Zero);
        idle = false;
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
        float side = weight.At.X, scared = fear.At.X, wave = Mathf.Sin(breath) + 0.25f * Mathf.Sin(2 * breath + 0.6f), body = -(trunk.At.X - TurnedAway), head = -(gaze.At.X - trunk.At.X);
        head = 1.05f * Mathf.Tanh(head / 1.05f); // nobody turns it all the way round
        place += new Vector3(0.034f * side, -0.008f * Mathf.Abs(side) - 0.025f * scared + 0.0025f * wave, -0.015f * scared);
        Turn("hips", 0.05f * scared, 0.12f * body + 0.05f * side, -0.055f * side);
        Turn("spine", 0.05f * scared - 0.01f * wave, 0.35f * body, 0.05f * side - 0.03f * body);
        Turn("chest", 0.04f * scared - 0.028f * wave - 0.25f * trunk.At.Y, 0.5f * body - 0.04f * side, 0.035f * side);
        Turn("clavL", 0, 0, 0.035f * wave + 0.1f * scared);
        Turn("clavR", 0, 0, -0.035f * wave - 0.1f * scared);
        Turn("neck", -0.3f * gaze.At.Y + 0.015f * wave, 0.38f * head, -0.05f * head - 0.02f * side);
        // Turning it goes down a little and over to the side, as heads do
        Turn("head", -0.45f * gaze.At.Y + 0.012f * wave - 0.03f * scared + 0.02f * Mathf.Abs(gaze.Speed.X), 0.62f * head, -0.1f * head + 0.015f * Mathf.Sin(time * 0.61f));
    }
}
