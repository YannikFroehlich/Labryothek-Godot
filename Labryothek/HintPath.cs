using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The hint path: golden arrows on the floor along the shortest way to the next key or the goal.
/// </summary>
public partial class HintPath : MultiMeshInstance3D
{
    private const int ArrowsPerCell = 2;

    public HintPath()
    {
        CastShadow = ShadowCastingSetting.Off;
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true,
            Mesh = new PlaneMesh { Size = Vector2.One * 0.3f, Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://hint.gdshader") } }
        };
    }

    /// <summary>
    /// Along any line.
    /// </summary>
    /// <param name="high">How high the floor is at a place.</param>
    public void Lay(IReadOnlyList<Vector2> line, Func<float, float, float> high)
    {
        var arrows = new List<(Vector2 at, Vector2 way, float far)>();
        float gone = 0, next = 0.6f;
        for (int i = 1; i < line.Count; i++)
        {
            Vector2 a = line[i - 1], b = line[i];
            float length = a.DistanceTo(b);
            for (; next < gone + length; next += 1f / ArrowsPerCell)
                arrows.Add((a.Lerp(b, (next - gone) / length), b - a, next));
            gone += length;
        }
        Multimesh.InstanceCount = arrows.Count;
        for (int i = 0; i < arrows.Count; i++)
        {
            var (at, way, far) = arrows[i];
            Vector2 ahead = at + way.Normalized() * 0.1f, behind = at - way.Normalized() * 0.1f;
            var turn = new Basis(Vector3.Up, -Mathf.Atan2(way.X, -way.Y)) * new Basis(Vector3.Right, Mathf.Atan2(high(ahead.X, ahead.Y) - high(behind.X, behind.Y), 0.2f));
            // On stairs over the edges of the steps
            Multimesh.SetInstanceTransform(i, new Transform3D(turn, new Vector3(at.X, high(at.X, at.Y) + 0.02f, at.Y)));
            Multimesh.SetInstanceCustomData(i, new Color(far, 0, 0));
        }
    }

    /// <param name="cell">Where the player stands.</param>
    /// <param name="way">The cells after the one the player stands on; null hides the path.</param>
    public void Lay(Cell cell, List<Cell>? way)
    {
        Multimesh.InstanceCount = (way?.Count ?? 0) * ArrowsPerCell;
        var from = new Vector3(cell.X + 0.5f, 0, cell.Y + 0.5f);
        for (int i = 0; i < Multimesh.InstanceCount; i++)
        {
            var next = way![i / ArrowsPerCell];
            var to = new Vector3(next.X + 0.5f, 0, next.Y + 0.5f);
            float along = (i % ArrowsPerCell + 0.5f) / ArrowsPerCell;
            var turn = new Basis(Vector3.Up, -Mathf.Atan2(to.X - from.X, from.Z - to.Z));
            // Up and down the stairs, too
            var at = from.Lerp(to, along);
            var on = along < 0.5f ? cell : next;
            float High(float ahead) => (float)on.FloorAt(at.X + (to.X - from.X) * ahead, at.Z + (to.Z - from.Z) * ahead);
            turn *= new Basis(Vector3.Right, Mathf.Atan2(High(0.1f) - High(-0.1f), 0.2f));
            Multimesh.SetInstanceTransform(i, new Transform3D(turn, at with { Y = High(0) + 0.02f }));
            Multimesh.SetInstanceCustomData(i, new Color(i / ArrowsPerCell + along, 0, 0));
            if (i % ArrowsPerCell == ArrowsPerCell - 1)
                (from, cell) = (to, next);
        }
    }
}
