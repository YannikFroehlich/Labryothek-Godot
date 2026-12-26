using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The stairs of a tower on a ground plan (<see cref="Flight"/>): two storeys high, panelled, with a handrail on both sides.
/// </summary>
public partial class MazeMesh
{
    private const int StepsPerFlight = 16;

    private float BaseAt(Vector2 at) => (float)plan!.FloorAt(at.X, at.Y);

    private Vector3 On(Spot at) => new((float)at.X, (float)plan!.FloorAt(at.X, at.Z), (float)at.Z);

    /// <summary>
    /// A wall beside stairs goes from the floor below to the ceiling above; all others stand on their floor.
    /// </summary>
    private static IEnumerable<Piece> OnFloors(Plan plan, Piece piece)
    {
        bool On(Vector2 at) => plan.Flights.Any(f => f.Has(new(at.X, at.Y), -0.02));
        if (plan.Flights.Count == 0)
            return new[] { piece };
        var inside = piece.Middle + Inwards(piece.From, piece.To) * 0.1f;
        // Whichever part of it touches them
        var beside = new[] { 0.02f, 0.25f, 0.5f, 0.75f, 0.98f }.Select(part => piece.From.Lerp(piece.To, part)).FirstOrDefault(On, Vector2.Inf);
        if (beside == Vector2.Inf || piece.Level > 0)
            return new[] { piece with { Base = plan.LevelAt(inside.X, inside.Y) * Height } };
        float from = plan.LevelAt(beside.X, beside.Y) * Height;
        return new[] { piece with { Base = from, Look = Look.Stairs, Outer = false }, piece with { Base = from, Level = 1, Look = Look.Stairs, Outer = false } };
    }

    /// <summary>
    /// Steps of stone with treads of wood, the handrails, and the wall over the lower end, where the ceiling jumps up.
    /// </summary>
    private void Stairs(Flight flight)
    {
        const float nose = 0.012f, over = 0.5f, off = 0.035f;
        var ahead = new Vector3((float)flight.Way.X, 0, (float)flight.Way.Z);
        float wide = (float)flight.Wide, length = (float)Flight.Long, deep = length / StepsPerFlight, rise = Height / StepsPerFlight, edge = wide + 0.06f;
        // Local: x across, z from the lower end to the upper one
        var at = new Transform3D(new Basis(Vector3.Up.Cross(ahead), Vector3.Up, ahead), new Vector3((float)flight.At.X, flight.Level * Height, (float)flight.At.Z) - ahead * length / 2);
        for (int i = 0; i < StepsPerFlight; i++)
        {
            float top = i * rise;
            carpenter.Box(Stone, at, new(-edge, Math.Max(-0.1f, top - 0.5f), i * deep), new(edge, top - 0.02f, (i + 1) * deep + 0.02f), 0, Between(0.6f, 0.85f), 0.006f);
            carpenter.Box(Oak, at, new(-edge, top - 0.022f, i * deep - nose), new(edge, top, (i + 1) * deep + 0.004f), 0, Between(0.8f, 1.05f), 0.006f);
        }
        carpenter.Box(Stone, at, new(-edge, Height - 0.45f, length - 0.004f), new(edge, Height - 0.03f, length + 0.02f), 0, 0.7f, 0.004f); // the last riser
        const int rows = 6;
        for (int row = 0; row < rows; row++) // the wall over the lower end
            for (float x = -edge - row % 2 * 0.25f; x < edge; x += 0.5f)
                if (Math.Max(x, -edge) is var from && Math.Min(x + 0.5f, edge) is var to && to - from > 0.03f)
                    carpenter.Box(Stone, at, new(from + 0.005f, Height + row * Height / rows + 0.005f, -0.1f), new(to - 0.005f, Height + (row + 1) * Height / rows - 0.005f, 0.02f), 0, Between(0.55f, 0.95f), 0.014f);
        carpenter.Box(Timbers, at, new(-edge, Height - 0.13f, -0.14f), new(edge, Height + 0.05f, 0.06f), 0, 0.85f, 0.014f);

        float slope = Mathf.Atan2(Height, length), rail = new Vector2(Height, length).Length();
        foreach (int side in new[] { -1, 1 })
        {
            var along = at * new Transform3D(new Basis(Vector3.Right, -slope), new Vector3(side * (wide - off), over, 0));
            carpenter.Box(Polished, along, new(-0.018f, -0.018f, 0), new(0.018f, 0.018f, rail), 2, 1.15f, 0.011f);
            for (float z = 0.3f; z < rail; z += 0.85f)
                carpenter.Box(Brass, along, new(side > 0 ? -0.01f : -off - 0.01f, -0.03f, z - 0.012f), new(side > 0 ? off + 0.01f : 0.01f, -0.01f, z + 0.012f), 0, 0.7f, 0.004f);
        }
    }
}
