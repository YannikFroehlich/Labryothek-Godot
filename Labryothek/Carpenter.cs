using Godot;

namespace Labryothek;

/// <summary>
/// Collects boxes with rounded edges (boards, beams, stone slabs) and turns them into one mesh with one surface per material.
/// </summary>
public class Carpenter
{
    private sealed class Part
    {
        public readonly List<Vector3> Points = new(), Normals = new();
        public readonly List<Vector2> Uvs = new();
        public readonly List<float> Tangents = new();
        public readonly List<Color> Tints = new();
        public readonly List<int> Indices = new();
    }

    private static readonly int[] BoxIndices = CreateBoxIndices(false), PlainIndices = CreateBoxIndices(true);
    private static readonly int[] SharpIndices = Enumerable.Range(0, 3).SelectMany(axis => BoxIndices.Skip(axis * 36).Take(12)).ToArray(); // only the 6 faces, each with its own light

    /// <summary>
    /// Without the round edges, for weak graphics cards: a quarter of the triangles. Counts for what is built from then on.
    /// </summary>
    public static bool Sharp;
    private readonly Dictionary<Material, Part> parts = new();
    private readonly Random random;

    public Carpenter(Random random) => this.random = random;

    /// <summary>
    /// Adds a box. The edges look round: each corner is cut by <paramref name="bevel"/>, and the light runs smoothly across the cut.
    /// </summary>
    /// <param name="at">Where the piece of furniture stands; <paramref name="from"/> and <paramref name="to"/> are relative to it.</param>
    /// <param name="grain">The axis (0 = x, 1 = y, 2 = z) the wood grain runs along.</param>
    /// <param name="shade">Brightness of this piece, so no two boards look the same.</param>
    public void Box(Material material, Transform3D at, Vector3 from, Vector3 to, int grain, float shade = 1, float bevel = 0.004f)
    {
        if (!parts.TryGetValue(material, out var part))
            parts[material] = part = new Part();

        if (Sharp)
            bevel = 0;
        Vector3 middle = (from + to) / 2, half = (to - from) / 2;
        int first = part.Points.Count;
        var offset = new Vector2(random.NextSingle(), random.NextSingle()) * 7; // another piece of the texture for every box
        var tint = new Color(shade, shade, shade);

        for (int corner = 0; corner < 8; corner++)
            for (int axis = 0; axis < 3; axis++) // each corner once for each of the three faces that meet there
            {
                Vector3 point = default, normal = default, u = default, v = default;
                for (int i = 0; i < 3; i++)
                    point[i] = ((corner >> i & 1) * 2 - 1) * (half[i] - (i == axis ? 0 : bevel));
                normal[axis] = (corner >> axis & 1) * 2 - 1;
                int uAxis = grain != axis ? grain : (axis + 1) % 3, vAxis = 3 - axis - uAxis;
                u[uAxis] = 1;
                v[vAxis] = 1;

                part.Points.Add(at * (middle + point));
                part.Normals.Add(at.Basis * normal);
                part.Uvs.Add(new Vector2(point[uAxis], point[vAxis]) + offset);
                var tangent = at.Basis * u;
                part.Tangents.AddRange(new[] { tangent.X, tangent.Y, tangent.Z, -Mathf.Sign(normal.Cross(u).Dot(v)) });
                part.Tints.Add(tint);
            }
        foreach (int index in Sharp ? SharpIndices : BoxIndices)
            part.Indices.Add(first + index);
    }

    public ArrayMesh Build()
    {
        var mesh = new ArrayMesh();
        foreach (var (material, part) in parts)
        {
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = part.Points.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = part.Normals.ToArray();
            arrays[(int)Mesh.ArrayType.Tangent] = part.Tangents.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = part.Tints.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = part.Uvs.ToArray();
            arrays[(int)Mesh.ArrayType.Index] = part.Indices.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);

        }
        return mesh;
    }

    /// <summary>
    /// The pieces, and a second shape that only throws their shadow: one for all materials and without the round edges, a quarter of the triangles.
    /// (Not as the mesh's own ShadowMesh: the engine takes that one for the depth of the picture too, where both have to be exactly alike.)
    /// </summary>
    public void Place(Node3D parent)
    {
        parent.AddChild(new MeshInstance3D { Mesh = Build(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var points = parts.Values.SelectMany(part => part.Points).Where((_, i) => i % 3 == 0).ToArray();
        if (points.Length == 0)
            return;
        var simple = new Godot.Collections.Array();
        simple.Resize((int)Mesh.ArrayType.Max);
        simple[(int)Mesh.ArrayType.Vertex] = points;
        simple[(int)Mesh.ArrayType.Index] = Enumerable.Range(0, points.Length / 8).SelectMany(box => PlainIndices.Select(i => box * 8 + i)).ToArray();
        var plain = new ArrayMesh();
        plain.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, simple);
        parent.AddChild(new MeshInstance3D { Mesh = plain, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly, GIMode = GeometryInstance3D.GIModeEnum.Disabled });
    }

    /// <summary>
    /// 6 faces, 12 cut edges and 8 cut corners. Vertex = corner * 3 + axis of the face it belongs to.
    /// </summary>
    /// <param name="plain">Only the 6 faces, between the 8 points that belong to the first axis, and vertex = corner. This box lies inside the round one, so it never hides it.</param>
    private static int[] CreateBoxIndices(bool plain)
    {
        var indices = new List<int>();
        static Vector3 Corner(int c) => new((c & 1) * 2 - 1, (c >> 1 & 1) * 2 - 1, (c >> 2 & 1) * 2 - 1);
        static Vector3 Point(int i)
        {
            var point = Corner(i / 3) * 0.9f;
            point[i % 3] /= 0.9f;
            return point;
        }
        void Triangle(int a, int b, int c)
        {
            // Clockwise seen from outside is Godot's front
            bool counterClockwise = (Point(b) - Point(a)).Cross(Point(c) - Point(a)).Dot(Point(a) + Point(b) + Point(c)) > 0;
            indices.AddRange(counterClockwise ? new[] { a, c, b } : new[] { a, b, c });
        }
        void Quad(int a, int b, int c, int d)
        {
            Triangle(a, b, c);
            Triangle(a, c, d);
        }

        for (int axis = 0; axis < 3; axis++)
        {
            int p = 1 << (axis + 1) % 3, q = 1 << (axis + 2) % 3;
            int own = plain ? 0 : axis;
            foreach (int side in new[] { 0, 1 << axis })
                Quad(side * 3 + own, (side | p) * 3 + own, (side | p | q) * 3 + own, (side | q) * 3 + own);
            if (plain)
                continue;
            foreach (int edge in new[] { 0, p, q, p | q }) // the four edges along this axis
            {
                int end = edge | 1 << axis, one = (axis + 1) % 3, two = (axis + 2) % 3;
                Quad(edge * 3 + one, end * 3 + one, end * 3 + two, edge * 3 + two);
            }
        }
        for (int corner = 0; corner < 8 && !plain; corner++)
            Triangle(corner * 3, corner * 3 + 1, corner * 3 + 2);
        return plain ? indices.Select(i => i / 3).ToArray() : indices.ToArray();
    }
}
