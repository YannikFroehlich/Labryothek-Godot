using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// A small couch and a round side table against a wall, only to look at.
/// </summary>
public partial class MazeMesh
{
    private static readonly StandardMaterial3D Velvet = Grained("16301f", "1f4029", "2a5135", new Vector3(3, 3, 1), 0.05f, 0.95f, 1.2f);
    private static readonly StandardMaterial3D Wine = Grained("3d0f13", "511419", "691d22", new Vector3(3, 3, 1), 0.05f, 0.95f, 1.2f);

    /// <summary>
    /// The floor space of each couch with its table, by its cell. One can walk past in front of it.
    /// </summary>
    public Dictionary<(int, int), Rect2> Couches { get; } = new();

    private void Couch(Cell cell, (int dx, int dy) back)
    {
        const float deep = 0.36f, seat = 0.24f, wall = 0.05f; // the back stands a little off the panelling
        var outwards = new Vector3(-back.dx, 0, -back.dy);
        var right = Vector3.Up.Cross(outwards);
        // Local: x across, z from the wall into the room
        var at = new Transform3D(new Basis(right, Vector3.Up, outwards), new Vector3(cell.X + 0.5f, Base(cell), cell.Y + 0.5f) - outwards * 0.5f);
        Vector3 one = at * new Vector3(-0.47f, 0, 0), other = at * new Vector3(0.47f, 0, wall + deep);
        Couches[(cell.X, cell.Y)] = new Rect2(Math.Min(one.X, other.X), Math.Min(one.Z, other.Z), Math.Abs(one.X - other.X), Math.Abs(one.Z - other.Z));

        bool mirrored = random.Next(2) == 0;
        float X(float x) => mirrored ? -x : x;
        void Box(Material material, float x0, float x1, float y0, float y1, float z0, float z1, float shade, float bevel, int grain = 0) =>
            carpenter.Box(material, at, new(Math.Min(X(x0), X(x1)), y0, wall + z0), new(Math.Max(X(x0), X(x1)), y1, wall + z1), grain, shade, bevel);

        const float from = -0.46f, to = 0.2f, arm = 0.075f;
        foreach (float x in new[] { from + 0.012f, to - 0.047f })
            foreach (float z in new[] { 0.012f, deep - 0.047f })
                Box(Wood, x, x + 0.035f, 0, 0.07f, z, z + 0.035f, 0.7f, 0.009f, 1);
        Box(Wood, from, to, 0.065f, 0.105f, 0, deep, 0.75f, 0.01f);
        Box(Velvet, from + 0.01f, to - 0.01f, 0.1f, 0.165f, 0.01f, deep - 0.008f, 0.8f, 0.012f);
        float middle = (from + to) / 2;
        foreach (var (x0, x1) in new[] { (from + arm, middle), (middle, to - arm) })
        {
            Box(Velvet, x0 + 0.002f, x1 - 0.002f, 0.16f, seat, 0.07f, deep + 0.004f, Between(0.95f, 1.1f), 0.024f);
            Box(Velvet, x0 + 0.004f, x1 - 0.004f, seat - 0.01f, 0.45f, 0.035f, 0.115f, Between(0.9f, 1.05f), 0.03f);
        }
        Box(Velvet, from + 0.02f, to - 0.02f, 0.1f, 0.47f, 0, 0.06f, 0.75f, 0.02f);
        Box(Wood, from + 0.01f, to - 0.01f, 0.465f, 0.495f, 0.002f, 0.062f, 0.85f, 0.012f);
        foreach (float x in new[] { from, to - arm })
        {
            Box(Velvet, x, x + arm, 0.1f, 0.33f, 0.02f, deep - 0.004f, 0.85f, 0.028f);
            Box(Wood, x + 0.018f, x + arm - 0.018f, 0.12f, 0.3f, deep - 0.01f, deep + 0.004f, 0.8f, 0.007f, 1);
        }
        var pillow = at * new Transform3D(new Basis(Vector3.Right, -0.35f) * new Basis(Vector3.Back, X(0.25f)), new Vector3(X(from + arm + 0.09f), seat + 0.075f, wall + 0.165f));
        carpenter.Box(Wine, pillow, new(-0.08f, -0.08f, -0.028f), new(0.08f, 0.08f, 0.028f), 0, 1, 0.026f);

        // The side table: a candle, books, one of them left open on the couch
        const float table = 0.345f, high = 0.3f;
        var place = at * new Vector3(X(table), 0, wall + 0.17f);
        void Turned(float radius, float below, float y0, float y1) => level.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = below, Height = y1 - y0, RadialSegments = 28, Rings = 1, Material = Wood }, Position = place + Vector3.Up * (y0 + y1) / 2
        });
        Turned(0.115f, 0.108f, high - 0.02f, high);
        Turned(0.014f, 0.02f, 0.05f, high - 0.02f);
        Turned(0.03f, 0.075f, 0.012f, 0.05f);
        Turned(0.08f, 0.08f, 0, 0.012f);
        var top = place + Vector3.Up * high;
        Lying(top + new Vector3(0.02f, 0, 0.01f), Between(0, Mathf.Tau), new Vector3(0.026f, 0.15f, 0.11f));
        Lying(at * new Vector3(X(middle + 0.09f), seat, wall + 0.25f), Between(0, Mathf.Tau), new Vector3(0.022f, 0.16f, 0.12f));
        var candle = top - outwards * 0.055f - right * X(0.045f);
        Decor.Candles(new[] { (candle, Between(0.07f, 0.12f)) }, candle + Vector3.Up * 0.25f + outwards * 0.12f, 1.8f);
    }
}
