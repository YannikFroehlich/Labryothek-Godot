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

    /// <param name="way">The cells after the one the player stands on; null hides the path.</param>
    public void Lay(Player player, List<Cell>? way)
    {
        Multimesh.InstanceCount = (way?.Count ?? 0) * ArrowsPerCell;
        var from = new Vector3(player.X + 0.5f, 0.02f, player.Y + 0.5f);
        for (int i = 0; i < Multimesh.InstanceCount; i++)
        {
            var cell = way![i / ArrowsPerCell];
            var to = new Vector3(cell.X + 0.5f, from.Y, cell.Y + 0.5f);
            float along = (i % ArrowsPerCell + 0.5f) / ArrowsPerCell;
            var turn = new Basis(Vector3.Up, -Mathf.Atan2(to.X - from.X, from.Z - to.Z));
            Multimesh.SetInstanceTransform(i, new Transform3D(turn, from.Lerp(to, along)));
            Multimesh.SetInstanceCustomData(i, new Color(i / ArrowsPerCell + along, 0, 0));
            if (i % ArrowsPerCell == ArrowsPerCell - 1)
                from = to;
        }
    }
}
