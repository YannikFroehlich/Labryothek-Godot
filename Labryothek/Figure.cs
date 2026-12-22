using Godot;

namespace Labryothek;

/// <summary>
/// A sculpted figure with its moves, as Sculpting/build.mjs writes them to Figures/.
/// </summary>
public abstract partial class Figure : Node3D
{
    /// <summary>
    /// One move, a turn per picture and bone: mixing them here is less work than asking the engine for every track.
    /// </summary>
    protected sealed record Move(float Length, int Count, Vector3[] Hips, Quaternion[] Turns);

    protected readonly Dictionary<string, Move> moves = new();
    protected Skeleton3D skeleton = null!;
    protected Quaternion[] pose = null!; // the sum of all moves at work, by weight
    protected int hips;

    protected Node3D Load(string name, uint layer, Action<BaseMaterial3D> paint)
    {
        var (file, state) = (new GltfDocument(), new GltfState());
        if (file.AppendFromBuffer(Sounds.Asset($"Figures/{name}.glb"), "", state) != Error.Ok)
            throw new InvalidDataException($"The figure {name} is damaged");
        var model = (Node3D)file.GenerateScene(state);
        AddChild(model);
        foreach (var part in model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
        {
            part.Layers = layer;
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); i++)
                if (part.Mesh.SurfaceGetMaterial(i) is BaseMaterial3D material)
                {
                    (material.VertexColorUseAsAlbedo, material.VertexColorIsSrgb) = (true, false); // the importer leaves some of them grey
                    paint(material);
                }
        }
        return model;
    }

    protected void Rig(Node3D model)
    {
        skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        hips = skeleton.FindBone("hips");
        pose = new Quaternion[skeleton.GetBoneCount()];
        var player = (AnimationPlayer)model.FindChildren("*", "AnimationPlayer", true, false)[0];
        foreach (string name in player.GetAnimationList())
            moves[name] = Read(player.GetAnimation(name));
        player.Free(); // would pose the bones, too
    }

    private Move Read(Animation animation)
    {
        int count = Mathf.RoundToInt(animation.Length * 30);
        var move = new Move((float)animation.Length, count, new Vector3[count], new Quaternion[count * pose.Length]);
        Array.Fill(move.Turns, Quaternion.Identity);
        for (int track = 0; track < animation.GetTrackCount(); track++)
        {
            int bone = skeleton.FindBone(animation.TrackGetPath(track).GetConcatenatedSubNames());
            for (int i = 0; i < count; i++)
                if (animation.TrackGetType(track) == Animation.TrackType.Rotation3D)
                    move.Turns[i * pose.Length + bone] = animation.RotationTrackInterpolate(track, i * animation.Length / count);
                else if (animation.TrackGetType(track) == Animation.TrackType.Position3D && bone == hips)
                    move.Hips[i] = animation.PositionTrackInterpolate(track, i * animation.Length / count);
        }
        return move;
    }

    protected void Pose(Vector3 place)
    {
        for (int bone = 0; bone < pose.Length; bone++)
            skeleton.SetBonePoseRotation(bone, pose[bone].Normalized());
        skeleton.SetBonePosePosition(hips, place);
    }

    protected void Mix(string name, float cycle, float weight, ref Vector3 place)
    {
        if (weight < 0.001f)
            return;
        var move = moves[name];
        float at = Mathf.PosMod(cycle, 1) * move.Count, part = at - (int)at;
        int one = (int)at % move.Count, two = (one + 1) % move.Count;
        place += weight * move.Hips[one].Lerp(move.Hips[two], part);
        for (int bone = 0; bone < pose.Length; bone++)
        {
            Quaternion a = move.Turns[one * pose.Length + bone], b = move.Turns[two * pose.Length + bone];
            var turn = a * (1 - part) + b * (a.Dot(b) < 0 ? -part : part);
            pose[bone] += turn * (pose[bone].Dot(turn) < 0 ? -weight : weight);
        }
    }
}
