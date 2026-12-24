using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// A small couch and a round side table against a wall, only to look at.
/// </summary>
public partial class MazeMesh
{
    private static readonly StandardMaterial3D Velvet = Grained("16301f", "1f4029", "2a5135", new Vector3(3, 3, 1), 0.05f, 0.95f, 1.2f);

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
        // Built by Sculpting/furniture.py like the pieces of the free ground plans
        const float from = -0.46f, to = 0.2f, middle = (from + to) / 2;
        level.AddChild(new MeshInstance3D { Mesh = Pieces()["loveseat"].Mesh, Transform = at.TranslatedLocal(new Vector3(X(middle), 0, wall + deep / 2)) });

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
