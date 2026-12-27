using Godot;

namespace Labryothek;

/// <summary>
/// Many books drawn in one go: every book is the same little model (round spine, two covers, pages) with its own size,
/// place, colour and gilding.
/// </summary>
public class Books
{
    private static readonly Color[] Leather =
    {
        new("6b2522"), new("7a3a33"), new("2b4160"), new("2f4a35"), new("4a6049"), new("8f6c38"), new("463049"),
        new("3a5358"), new("503423"), new("6b4a32"), new("a89872"), new("353030"), new("7a4027")
    };
    private static readonly ArrayMesh Model = CreateModel(false), Whole = CreateModel(true); // in a shelf nobody sees three of its sides
    private readonly bool lying;
    private readonly List<(Transform3D place, Color color, Color style)> all = new();

    public int Count => all.Count;

    /// <param name="lying">Seen from all sides, not in a shelf.</param>
    public Books(bool lying = false) => this.lying = lying;

    /// <summary>
    /// Adds a book of the given size. Its origin is the bottom left corner of the spine; x = thickness, y = height,
    /// and it reaches back along -z.
    /// </summary>
    public void Add(Transform3D place, Vector3 size, Random random)
    {
        var leather = Leather[random.Next(Leather.Length)].SrgbToLinear() * (0.7f + 0.6f * random.NextSingle());
        all.Add((place.ScaledLocal(size), leather, new Color(random.NextSingle(), random.NextSingle(), random.NextSingle())));
    }

    public static MultiMesh Create(int count, bool lying) => new()
    {
        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = lying ? Whole : Model, InstanceCount = count
    };

    public MultiMeshInstance3D Build()
    {
        var many = Create(all.Count, lying);
        for (int i = 0; i < all.Count; i++)
        {
            many.SetInstanceTransform(i, all[i].place);
            many.SetInstanceColor(i, all[i].color);
            many.SetInstanceCustomData(i, all[i].style);
        }
        return new MultiMeshInstance3D { Multimesh = many };
    }

    private static ArrayMesh CreateModel(bool whole)
    {
        var cover = new SurfaceTool();
        cover.Begin(Mesh.PrimitiveType.Triangles);
        var pages = new SurfaceTool();
        pages.Begin(Mesh.PrimitiveType.Triangles);

        // Corners as seen from the front: bottom left, bottom right, top right, top left. u < 0 = no gilding there.
        static void Quad(SurfaceTool tool, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 leftNormal, Vector3 rightNormal, float u0, float u1)
        {
            var corners = new[] { (a, leftNormal, u0, 0f), (b, rightNormal, u1, 0f), (c, rightNormal, u1, 1f), (d, leftNormal, u0, 1f) };
            foreach (int i in new[] { 0, 2, 1, 0, 3, 2 })
            {
                tool.SetNormal(corners[i].Item2);
                tool.SetUV(new Vector2(corners[i].Item3, corners[i].Item4));
                tool.AddVertex(corners[i].Item1);
            }
        }

        const int segments = 4;
        const float round = 0.07f, board = 0.12f, pageTop = 0.97f; // shares of depth, thickness and height
        static Vector3 Spine(float t, float y) => new(t, y, -round * (2 * t - 1) * (2 * t - 1));
        static Vector3 SpineNormal(float t) => new Vector3((2 * t - 1) * 0.8f, 0, 1).Normalized();
        for (int i = 0; i < segments; i++)
        {
            float t0 = i / (float)segments, t1 = (i + 1) / (float)segments;
            Quad(cover, Spine(t0, 0), Spine(t1, 0), Spine(t1, 1), Spine(t0, 1), SpineNormal(t0), SpineNormal(t1), t0, t1);
            Quad(cover, Spine(t0, 1), Spine(t1, 1), new(t1, 1, -round * 2), new(t0, 1, -round * 2), Vector3.Up, Vector3.Up, -1, -1);
        }
        Quad(cover, new(0, 0, -1), new(0, 0, -round), new(0, 1, -round), new(0, 1, -1), Vector3.Left, Vector3.Left, -1, -1);
        Quad(cover, new(1, 0, -round), new(1, 0, -1), new(1, 1, -1), new(1, 1, -round), Vector3.Right, Vector3.Right, -1, -1);
        foreach (float left in new[] { 0, 1 - board })
            Quad(cover, new(left, 1, -round), new(left + board, 1, -round), new(left + board, 1, -1), new(left, 1, -1), Vector3.Up, Vector3.Up, -1, -1);
        Quad(pages, new(board, pageTop, -round), new(1 - board, pageTop, -round), new(1 - board, pageTop, -1), new(board, pageTop, -1),
             Vector3.Up, Vector3.Up, 0, 1);

        if (whole)
        {
            const float pageEnd = 1 - pageTop;
            for (int i = 0; i < segments; i++)
            {
                float t0 = i / (float)segments, t1 = (i + 1) / (float)segments;
                Quad(cover, new(t0, 0, -round * 2), new(t1, 0, -round * 2), Spine(t1, 0), Spine(t0, 0), Vector3.Down, Vector3.Down, -1, -1);
            }
            foreach (float left in new[] { 0, 1 - board })
            {
                Quad(cover, new(left, 0, -1), new(left + board, 0, -1), new(left + board, 0, -round), new(left, 0, -round), Vector3.Down, Vector3.Down, -1, -1);
                Quad(cover, new(left + board, 0, -1), new(left, 0, -1), new(left, 1, -1), new(left + board, 1, -1), Vector3.Forward, Vector3.Forward, -1, -1);
            }
            // The insides of the covers, where they stand out over the pages
            Quad(cover, new(board, 0, -round), new(board, 0, -1), new(board, 1, -1), new(board, 1, -round), Vector3.Right, Vector3.Right, -1, -1);
            Quad(cover, new(1 - board, 0, -1), new(1 - board, 0, -round), new(1 - board, 1, -round), new(1 - board, 1, -1), Vector3.Left, Vector3.Left, -1, -1);
            Quad(pages, new(board, pageEnd, -pageTop), new(1 - board, pageEnd, -pageTop), new(1 - board, pageEnd, -round), new(board, pageEnd, -round), Vector3.Down, Vector3.Down, 0, 1);
            Quad(pages, new(1 - board, pageEnd, -pageTop), new(board, pageEnd, -pageTop), new(board, pageTop, -pageTop), new(1 - board, pageTop, -pageTop), Vector3.Forward, Vector3.Forward, 0, 1);
        }

        cover.SetMaterial(new ShaderMaterial { Shader = GD.Load<Shader>("res://book.gdshader") });
        pages.SetMaterial(new StandardMaterial3D { AlbedoColor = new Color("b9a67c"), Roughness = 0.95f });
        cover.Index(); // the graphics card then works out each corner once and not for each triangle
        pages.Index();
        var mesh = new ArrayMesh();
        cover.Commit(mesh);
        pages.Commit(mesh);
        return mesh;
    }
}
