using System.Collections.Concurrent;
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

    private const int ShadowTriangles = 40_000; // instead of 100 to 330 thousand: the lantern draws a shadow for up to six sides
    private const int FewTriangles = 80_000, FewShadowTriangles = 10_000; // for weak graphics cards: what is seen of it needs more than its shadow
    private const float ColorDepth = 0.3f;      // m between black and white, for the engine when it looks for triangles to leave out
    private const string Group = "figures";

    /// <param name="Rough">For the shadow of its large parts.</param>
    /// <param name="Simple">For weak graphics cards, only made once they are needed.</param>
    private sealed record Shape(Node3D Model, Dictionary<Node, Task<ArrayMesh>> Rough, Dictionary<Node, Task<ArrayMesh>> Simple);

    private static readonly ConcurrentDictionary<string, Task<Shape>> early = new();
    private static readonly List<(Task<ArrayMesh> Making, Action<ArrayMesh> Use)> coming = new();
    private static bool fine = true;
    private readonly List<(MeshInstance3D Part, ArrayMesh Full)> large = new(); // and their shadows
    private readonly Dictionary<Node, Task<ArrayMesh>> simple = new();

    protected Figure() => AddToGroup(Group);

    public override void _EnterTree() => ShowDetail();

    /// <summary>
    /// All figures with every triangle, or with few of them.
    /// </summary>
    public static void Refine(SceneTree tree, bool detail)
    {
        if (fine == detail)
            return;
        fine = detail;
        foreach (var figure in tree.GetNodesInGroup(Group).Cast<Figure>()) // the others when they come in
            figure.ShowDetail();
    }

    private void ShowDetail()
    {
        foreach (var (part, full) in large)
            ShowDetail(part, full);
    }

    private void ShowDetail(MeshInstance3D part, ArrayMesh full)
    {
        if (fine)
        {
            part.Mesh = full;
            return;
        }
        if (!simple.TryGetValue(part, out var few))
        {
            int most = Throws(part) ? FewShadowTriangles : FewTriangles;
            few = simple[part] = Main.Elsewhere(() => Simple(full, most));
        }
        coming.Add((few, mesh =>
        {
            if (!fine && IsInstanceValid(part))
                part.Mesh = mesh;
        }));
    }

    private static bool Throws(MeshInstance3D part) => part.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;

    /// <summary>
    /// The shapes with few triangles take a second to make, so other cores do that. This puts on those that are done.
    /// </summary>
    /// <returns>Whether none is missing any more.</returns>
    public static bool Settle()
    {
        if (coming.Count == 0)
            return true;
        foreach (var one in coming.Where(c => Main.Done(c.Making, 0)).ToList())
        {
            coming.Remove(one);
            one.Use(one.Making.Result);
        }
        return coming.Count == 0;
    }

    /// <summary>
    /// Reads a figure on another core, for the first one who asks for it.
    /// </summary>
    public static void Prepare(string name) => early[name] = Main.Elsewhere(() => Read(name));

    /// <summary>
    /// Those nobody has asked for.
    /// </summary>
    public static IEnumerable<Node> Unused => early.Values.Where(read => read.IsCompletedSuccessfully).Select(read => read.Result.Model);

    /// <summary>
    /// How many triangles are drawn of its large parts, without the shadow. For the checks.
    /// </summary>
    public int Triangles => large.Where(l => !Throws(l.Part)).Sum(l => Count(l.Part.Mesh));

    private static int Count(Mesh mesh) => Enumerable.Range(0, mesh.GetSurfaceCount()).Sum(((ArrayMesh)mesh).SurfaceGetArrayIndexLen) / 3;

    private static IEnumerable<MeshInstance3D> Parts(Node3D model) => model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>();

    private static Shape Read(string name)
    {
        var model = Sounds.Model($"Figures/{name}.glb");
        Dictionary<Node, Task<ArrayMesh>> Make(int from, Func<ArrayMesh, ArrayMesh> make) =>
            Parts(model).Select(p => (part: p, full: (ArrayMesh)p.Mesh)).Where(p => Count(p.full) > from).ToDictionary(p => (Node)p.part, p => Main.Elsewhere(() => make(p.full)));
        return new(model, Make(ShadowTriangles, Rough), fine ? new() : Make(2 * FewTriangles, mesh => Simple(mesh, FewTriangles)));
    }

    protected Node3D Load(string name, uint layer, Action<BaseMaterial3D> paint)
    {
        var (model, shadows, few) = early.TryRemove(name, out var read) ? Main.Await(read) : Read(name);
        AddChild(model);
        foreach (var part in Parts(model).ToList())
        {
            part.Layers = layer;
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); i++)
                if (part.Mesh.SurfaceGetMaterial(i) is BaseMaterial3D material)
                {
                    (material.VertexColorUseAsAlbedo, material.VertexColorIsSrgb) = (true, false); // the importer leaves some of them grey
                    paint(material);
                }
            if (!shadows.TryGetValue(part, out var rough))
                continue;
            if (Count(part.Mesh) > 2 * FewTriangles) // not the player's head: little to save, and not seen while playing
                large.Add((part, (ArrayMesh)part.Mesh));
            if (few.TryGetValue(part, out var made))
                simple[part] = made;
            part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            var shadow = new MeshInstance3D { Mesh = new ArrayMesh(), Skin = part.Skin, Skeleton = "../" + part.Skeleton, Layers = layer, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly };
            part.AddChild(shadow);
            coming.Add((rough, mesh =>
            {
                if (!IsInstanceValid(shadow))
                    return;
                shadow.Mesh = mesh;
                large.Add((shadow, mesh));
                ShowDetail(shadow, mesh);
            }));
        }
        return model;
    }

    /// <summary>
    /// The shape with few triangles, in one piece and without colours: enough for a shadow.
    /// </summary>
    private static ArrayMesh Rough(ArrayMesh mesh)
    {
        var (points, bones, weights, corners) = (new List<Vector3>(), new List<int>(), new List<float>(), new List<int>());
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            var from = mesh.SurfaceGetArrays(i);
            corners.AddRange(from[(int)Mesh.ArrayType.Index].AsInt32Array().Select(corner => corner + points.Count));
            points.AddRange(from[(int)Mesh.ArrayType.Vertex].AsVector3Array());
            bones.AddRange(from[(int)Mesh.ArrayType.Bones].AsInt32Array());
            weights.AddRange(from[(int)Mesh.ArrayType.Weights].AsFloat32Array());
        }

        // Points at the same place are one now that colours and edges do not matter
        int each = bones.Count / points.Count;
        var (first, place) = (new Dictionary<Vector3, int>(), new List<int>());
        int[] Kept(IEnumerable<int> which) => which.Select(point =>
        {
            if (first.TryAdd(points[point], place.Count))
                place.Add(point);
            return first[points[point]];
        }).ToArray();
        Godot.Collections.Array Arrays(int[] indices)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = place.Select(point => points[point]).ToArray();
            arrays[(int)Mesh.ArrayType.Bones] = place.SelectMany(point => bones.GetRange(point * each, each)).ToArray();
            arrays[(int)Mesh.ArrayType.Weights] = place.SelectMany(point => weights.GetRange(point * each, each)).ToArray();
            arrays[(int)Mesh.ArrayType.Index] = indices;
            return arrays;
        }
        var tool = new SurfaceTool();
        tool.CreateFromArrays(Arrays(Kept(corners)));
#pragma warning disable CS0618 // its reason, "does not preserve normals or UVs", does not matter for a shadow
        var few = tool.GenerateLod(1, ShadowTriangles * 3).Select(i => place[i]).ToArray();
#pragma warning restore CS0618
        (first, place) = (new(), new()); // and only the points that are left: every one of them has to follow the bones
        var rough = new ArrayMesh();
        rough.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, Arrays(Kept(few)));
        return rough;
    }

    /// <summary>
    /// The shape with few triangles, with its colours and materials. The parts of the mesh stay as they are, unlike in <see cref="Rough"/>.
    /// </summary>
    private static ArrayMesh Simple(ArrayMesh mesh, int most)
    {
        var simple = new ArrayMesh();
        float share = (float)most / Count(mesh);
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            var (tool, arrays) = (new SurfaceTool(), mesh.SurfaceGetArrays(i));
            // It only looks at the shape and would smear what is painted on smooth cloth: so every colour lies a little elsewhere for it
            var (points, colors) = (arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(), arrays[(int)Mesh.ArrayType.Color].AsColorArray());
            arrays[(int)Mesh.ArrayType.Vertex] = points.Select((point, p) => colors.Length == 0 ? point : point + new Vector3(colors[p].R, colors[p].G, colors[p].B) * ColorDepth).ToArray();
            tool.CreateFromArrays(arrays);
            arrays[(int)Mesh.ArrayType.Vertex] = points;
#pragma warning disable CS0618 // it only leaves triangles out: the points that stay keep their normals and UVs
            var few = tool.GenerateLod(1, (int)(mesh.SurfaceGetArrayIndexLen(i) * share) / 3 * 3);
#pragma warning restore CS0618
            if (few.Length > 0)
                arrays[(int)Mesh.ArrayType.Index] = few;
            tool.CreateFromArrays(arrays);
            tool.Deindex(); // and back: without the points nobody needs now, or they would follow the bones all the same
            tool.Index();
            tool.SetMaterial(mesh.SurfaceGetMaterial(i));
            tool.Commit(simple);
        }
        return simple;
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
        int count = Math.Clamp(Mathf.RoundToInt(animation.Length * 30), 1, 1800);
        var move = new Move((float)animation.Length, count, new Vector3[count], new Quaternion[count * pose.Length]);
        Array.Fill(move.Turns, Quaternion.Identity);
        for (int track = 0; track < animation.GetTrackCount(); track++)
        {
            int bone = skeleton.FindBone(animation.TrackGetPath(track).GetConcatenatedSubNames());
            if (bone < 0)
                continue; // something else that moves, in the figure of a mod
            for (int i = 0; i < count; i++)
                if (animation.TrackGetType(track) == Animation.TrackType.Rotation3D)
                    move.Turns[i * pose.Length + bone] = animation.RotationTrackInterpolate(track, i * animation.Length / count);
                else if (animation.TrackGetType(track) == Animation.TrackType.Position3D && bone == hips)
                    move.Hips[i] = animation.PositionTrackInterpolate(track, i * animation.Length / count);
        }
        return move;
    }

    private (int Bone, int Depth)[]? loose;
    private Vector3 lastAt, lastGoing, swing, swingSpeed; // swing: x = forward, y = round it, z = to its right
    private float lastTurn, lastTurning;

    /// <summary>
    /// Cloth, hair and paper stay behind when the figure starts, stops or turns, and swing on a little.
    /// </summary>
    protected void Loose(float dt)
    {
        loose ??= Enumerable.Range(0, pose.Length).Select(bone => (bone, name: skeleton.GetBoneName(bone)))
            .Where(b => new[] { "skirt", "panel", "scarf", "hair", "strip", "sleeve", "page" }.Any(kind => b.name.StartsWith(kind))).Select(b => (b.bone, b.name[^1] - '0')).ToArray();
        var at = GlobalPosition;
        float turn = GlobalRotation.Y;
        if (dt > 0 && at.DistanceTo(lastAt) < 0.5f)
        {
            var going = lastGoing.Lerp(GlobalBasis.Orthonormalized().Inverse() * (at - lastAt) / dt, 1 - Mathf.Exp(-18 * dt));
            float turning = Mathf.Lerp(lastTurning, Mathf.Clamp(Mathf.AngleDifference(lastTurn, turn) / dt, -8, 8), 1 - Mathf.Exp(-18 * dt));
            // It looks along -z, its bones along +z
            swingSpeed += new Vector3(lastGoing.Z - going.Z, lastTurning - turning, lastGoing.X - going.X) * new Vector3(-0.9f, 0.35f, -0.9f);
            for (float left = dt; left > 0; left -= 0.01f)
            {
                float step = Math.Min(left, 0.01f);
                swingSpeed += (-60 * swing - 6 * swingSpeed) * step;
                swing = (swing + swingSpeed * step).Clamp(Vector3.One * -0.35f, Vector3.One * 0.35f);
            }
            (lastGoing, lastTurning) = (going, turning);
        }
        (lastAt, lastTurn) = (at, turn);
        if (swing.LengthSquared() < 0.000001f)
            return;
        Quaternion root = Quaternion.FromEuler(swing * new Vector3(0.5f, 1, 0.5f)), on = Quaternion.FromEuler(swing * new Vector3(0.45f, 0.2f, 0.45f));
        foreach (var (bone, depth) in loose)
            pose[bone] = (depth == 0 ? root : on) * pose[bone].Normalized();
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
