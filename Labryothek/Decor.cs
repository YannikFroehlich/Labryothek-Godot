using Godot;

namespace Labryothek;

/// <summary>
/// What makes the library look abandoned, or rather not quite: candles somebody must have lit, cobwebs, and books that fall
/// out of the shelves by themselves. <see cref="MazeMesh"/> says where; this class keeps it alive.
/// </summary>
public partial class Decor : Node3D
{
    private const float CandleSpace = 3.2f; // cells between two places with candles
    private const float LightReach = 1.3f, Seen = 11, Gravity = 5.4f; // cells; the light ends before the next corridor: it throws no shadows
    private const int MostFallen = 60;

    private static readonly StandardMaterial3D Wax = new()
    {
        AlbedoColor = new Color("b7a37a"), Roughness = 0.5f, EmissionEnabled = true, Emission = new Color(0.5f, 0.2f, 0.05f), EmissionEnergyMultiplier = 0.15f
    };
    private static readonly StandardMaterial3D Wick = new() { AlbedoColor = new Color("15100c") };
    private readonly CylinderMesh wax = new() { TopRadius = 0.017f, BottomRadius = 0.019f, Height = 1, RadialSegments = 12, Rings = 1, Material = Wax };
    private readonly CylinderMesh puddle = new() { TopRadius = 0.022f, BottomRadius = 0.034f, Height = 0.008f, RadialSegments = 14, Rings = 1, Material = Wax };
    private readonly CylinderMesh wick = new() { TopRadius = 0.0015f, BottomRadius = 0.0015f, Height = 0.02f, RadialSegments = 5, Rings = 1, Material = Wick };
    private readonly QuadMesh flame = new() { Size = new Vector2(0.036f, 0.078f), CenterOffset = new Vector3(0, 0.039f, 0), Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://flame.gdshader") } };

    private readonly List<(OmniLight3D light, List<MeshInstance3D> flames, float own)> candles = new();
    private readonly List<(Transform3D place, float own)> webs = new();
    private readonly FastNoiseLite unrest = new() { Frequency = 1 };
    private float time;

    // ---- Candles ----

    /// <summary>
    /// For the level builder: candles are seen from any distance.
    /// </summary>
    public bool FromAfar { get; init; }

    /// <summary>
    /// How high the floor is there.
    /// </summary>
    public Func<float, float, float> Ground { get; init; } = (_, _) => 0;

    public bool HasCandles => candles.Count > 0;

    public bool RoomForCandles(Vector3 at) => candles.All(c => c.light.Position.DistanceTo(at) > CandleSpace);

    public bool LightNear(Vector3 at, float near) => candles.Any(c => new Vector2(c.light.Position.X - at.X, c.light.Position.Z - at.Z).Length() < near);

    public bool LightIn(int x, int y) => candles.Any(c => ((int)c.light.Position.X, (int)c.light.Position.Z) == (x, y));

    /// <param name="spots">Foot of each candle and its height.</param>
    /// <param name="light">Where their common light hangs: a little out in the corridor.</param>
    /// <param name="reach">How far it shines, in cells. It goes through walls.</param>
    public void Candles(IEnumerable<(Vector3 Foot, float Height)> spots, Vector3 light, float reach = LightReach)
    {
        var flames = new List<MeshInstance3D>();
        MeshInstance3D Put(Mesh mesh, Vector3 at, float high = 1)
        {
            var part = new MeshInstance3D { Mesh = mesh, Position = at, Scale = new Vector3(1, high, 1), VisibilityRangeEnd = FromAfar ? 0 : Seen + 4 };
            AddChild(part);
            return part;
        }
        foreach (var (foot, height) in spots)
        {
            Put(wax, foot + Vector3.Up * height / 2, height);
            Put(puddle, foot + Vector3.Up * 0.004f);
            Put(wick, foot + Vector3.Up * (height + 0.008f)).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            flames.Add(Put(flame, foot + Vector3.Up * (height + 0.006f)));
            flames[^1].CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        Light(light, reach, flames);
    }

    private readonly QuadMesh blaze = new() { Size = new Vector2(0.13f, 0.27f), CenterOffset = new Vector3(0, 0.135f, 0), Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://flame.gdshader") } };

    /// <summary>
    /// The fire of a torch on a wall. It flickers like the candles.
    /// </summary>
    public void Fire(Vector3 at, Vector3 light, float reach)
    {
        var fire = new MeshInstance3D { Mesh = blaze, Position = at, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(fire);
        Light(light, reach, new() { fire });
    }

    /// <summary>
    /// Flames on candles that are there already.
    /// </summary>
    public void Lit(IEnumerable<Vector3> wicks, Vector3 light, float reach) => Burn(wicks, flame, light, reach);

    private readonly QuadMesh hearth = new() { Size = new Vector2(0.26f, 0.32f), CenterOffset = new Vector3(0, 0.14f, 0), Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://flame.gdshader") } };

    /// <summary>
    /// The fire in a fireplace.
    /// </summary>
    public void Hearth(IEnumerable<Vector3> logs, Vector3 light, float reach) => Burn(logs, hearth, light, reach);

    private void Burn(IEnumerable<Vector3> places, Mesh mesh, Vector3 light, float reach)
    {
        var flames = places.Select(at => new MeshInstance3D { Mesh = mesh, Position = at, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = Seen + 9 }).ToList();
        flames.ForEach(f => AddChild(f));
        Light(light, reach, flames);
    }

    private void Light(Vector3 light, float reach, List<MeshInstance3D> flames)
    {
        var lamp = new OmniLight3D
        {
            Position = light, LightColor = new Color(1, 0.7f, 0.4f), OmniRange = reach, OmniAttenuation = 1.1f,
            DistanceFadeEnabled = !FromAfar, DistanceFadeBegin = Seen, DistanceFadeLength = 3
        };
        AddChild(lamp);
        candles.Add((lamp, flames, candles.Count * 17.3f));
    }

    // ---- Moonlight ----

    private const float MoonSpace = 2.5f;
    private readonly List<Vector3> moons = new();

    public bool RoomForMoon(Vector3 at) => moons.All(m => m.DistanceTo(at) > MoonSpace);

    /// <summary>
    /// The moon shines through a window: from far outside, steeply down, so its panes lie on the floor as a pattern of light and shadow.
    /// </summary>
    /// <param name="window">Its middle, with z pointing into the room.</param>
    /// <param name="fall">How far the floor lies below the window.</param>
    public void Moon(Transform3D window, float fall)
    {
        const float steep = 1.45f, back = 1.8f; // down per cell into the room; how far outside it hangs
        moons.Add(window.Origin);
        Vector3 from = window * new Vector3(0, back * steep, -back), way = window.Basis * new Vector3(0, -steep, 1).Normalized();
        AddChild(new SpotLight3D
        {
            Transform = new Transform3D(Basis.LookingAt(way, Vector3.Up), from), LightColor = new Color(0.6f, 0.75f, 1), LightEnergy = 14, LightVolumetricFogEnergy = 1,
            SpotRange = (back + fall / steep) * Mathf.Sqrt(1 + steep * steep) + 1.2f, SpotAngle = 13, SpotAngleAttenuation = 0.2f, SpotAttenuation = 0.3f, ShadowEnabled = true, ShadowBlur = 0.6f, ShadowBias = 0.02f,
            DistanceFadeEnabled = true, DistanceFadeBegin = Seen + 3, DistanceFadeLength = 3, DistanceFadeShadow = Seen
        });
        AddChild(new OmniLight3D // what the floor and the glass throw back
        {
            Position = window * new Vector3(0, -0.2f, 0.35f), LightColor = new Color(0.45f, 0.6f, 1), LightEnergy = 0.35f, OmniRange = 1.6f, LightVolumetricFogEnergy = 0.3f,
            DistanceFadeEnabled = true, DistanceFadeBegin = Seen, DistanceFadeLength = 3
        });
    }

    // ---- Leaves and scrolls ----

    private readonly List<(Transform3D place, float own)> leaves = new(), scrolls = new();

    public void Leaf(Transform3D place, float own) => leaves.Add((place, own));

    /// <param name="place">Its middle; y runs along it and is as long as it is, x and z are its thickness.</param>
    public void Scroll(Transform3D place, float own) => scrolls.Add((place, own));

    private void Many(List<(Transform3D place, float own)> all, Mesh mesh)
    {
        if (all.Count == 0)
            return;
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, InstanceCount = all.Count, Mesh = mesh };
        for (int i = 0; i < all.Count; i++)
        {
            many.SetInstanceTransform(i, all[i].place);
            many.SetInstanceCustomData(i, new Color(all[i].own, 0, 0));
        }
        AddChild(new MultiMeshInstance3D { Multimesh = many, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    // ---- Cobwebs ----

    /// <param name="corner">Where the threads meet.</param>
    /// <param name="one">From there along one edge, <paramref name="other"/> along the other.</param>
    /// <param name="sag">How far and which way the middle hangs.</param>
    public void Web(Vector3 corner, Vector3 one, Vector3 other, Vector3 sag, float own) =>
        webs.Add((new Transform3D(new Basis(one, other, sag), corner), own));

    // ---- Books ----

    private readonly List<(MultiMesh Shelf, int Index)> loose = new(); // could fall, in the order they stand
    private readonly List<Vector3> places = new(); // of the loose ones, in front of the shelf
    private readonly List<Fall> falls = new();
    private MultiMesh fallen = null!;
    private int dropped;
    private float nextFall = 12;
    private AudioStreamPlayer3D[] thuds = null!;
    private static AudioStreamPlayer3D[] Thuds() => Enumerable.Range(0, 3).Select(_ => new AudioStreamPlayer3D { Bus = Sounds.Effects, MaxDistance = 12, UnitSize = 2.5f }).ToArray();

    /// <summary>
    /// A book on its way down. Everything is about its middle.
    /// </summary>
    private sealed class Fall
    {
        public int Slot;
        public Vector3 Size, From, Out, Land;
        public Quaternion Stood, Lies;
        public float Age, Drop;
        public bool Hit;
    }

    // For the checks
    public int Fallen => dropped - falls.Count;
    public bool Falling => falls.Count > 0;
    public Transform3D LastFallen => fallen.GetInstanceTransform((dropped - 1) % MostFallen);
    public (Vector3 Low, Vector3 High, Vector3 Web) Sights(Vector3 near) =>
        (candles.Select(c => c.light.Position).Where(c => c.Y < 0.5f).MinBy(c => c.DistanceTo(near)), candles.Select(c => c.light.Position).Where(c => c.Y > 0.5f).MinBy(c => c.DistanceTo(near)), webs.Select(w => w.place * new Vector3(0.4f, 0.4f, 0)).MinBy(w => w.DistanceTo(near + Vector3.Up * 2)));

    /// <summary>
    /// The books of one chunk that may fall: index in its MultiMesh, and a point in front of them.
    /// </summary>
    public void Loose(MultiMesh shelf, IEnumerable<(int Index, Vector3 At)> books)
    {
        foreach (var (index, at) in books)
        {
            loose.Add((shelf, index));
            places.Add(at);
        }
    }

    public override void _Ready()
    {
        fallen = Books.Create(MostFallen, lying: true);
        fallen.VisibleInstanceCount = 0;
        AddChild(new MultiMeshInstance3D { Multimesh = fallen });
        carried.VisibleInstanceCount = 0;
        AddChild(new MultiMeshInstance3D { Multimesh = carried, CustomAabb = new Aabb(Vector3.One * -500, Vector3.One * 1000) });
        thuds = Thuds();
        foreach (var thud in thuds)
            AddChild(thud);

        Many(webs, new PlaneMesh
        {
            Size = Vector2.One, Orientation = PlaneMesh.OrientationEnum.Z, CenterOffset = new Vector3(0.5f, 0.5f, 0), SubdivideWidth = 6, SubdivideDepth = 6,
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://cobweb.gdshader") }
        });
        Many(leaves, new QuadMesh { Size = Vector2.One, CenterOffset = new Vector3(0, 0.5f, 0), Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://leaf.gdshader") } });
        Many(scrolls, new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1, RadialSegments = 14, Rings = 1, Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://scroll.gdshader") } });
    }

    /// <summary>
    /// Lets one to three neighbours fall that stand near the player, if there are any in sight.
    /// </summary>
    /// <param name="ahead">Where the player looks.</param>
    public bool DropBooks(Vector3 player, Vector3 ahead, Func<Vector3, bool> inSight)
    {
        var near = Enumerable.Range(0, places.Count).Where(i =>
        {
            var way = places[i] - player with { Y = places[i].Y };
            return way.Length() is > 0.9f and < 3.6f && way.Normalized().Dot(ahead) > 0.4f && Mathf.Abs(places[i].Y - player.Y - 1) < 3 && inSight(places[i]);
        }).ToList();
        if (near.Count == 0)
            return false;
        int first = near[GD.RandRange(0, near.Count - 1)];
        for (int n = GD.RandRange(1, 3); n > 0 && first < places.Count; n--)
        {
            Drop(first, falls.Count == 0 ? 0 : falls[^1].Age - (float)GD.RandRange(0.1, 0.35));
            var last = places[first];
            loose.RemoveAt(first);
            places.RemoveAt(first);
            if (first < places.Count && places[first].DistanceTo(last) > 0.12f) // the next one stands somewhere else
                break;
        }
        return true;
    }

    private void Drop(int index, float age)
    {
        var (shelf, book) = loose[index];
        var place = shelf.GetInstanceTransform(book);
        var size = place.Basis.Scale;
        var stood = place.Basis.Orthonormalized();
        int slot = dropped++ % MostFallen; // the oldest one is tidied away
        falls.RemoveAll(f => f.Slot == slot);
        fallen.SetInstanceColor(slot, shelf.GetInstanceColor(book));
        fallen.SetInstanceCustomData(slot, shelf.GetInstanceCustomData(book));
        shelf.SetInstanceTransform(book, new Transform3D(Basis.FromScale(Vector3.One * 0.0001f), place.Origin));

        // It tips over its spine and ends up on one of its covers
        var from = place * new Vector3(0.5f, 0.5f, -0.5f);
        var flat = new Basis(Vector3.Up, (float)GD.RandRange(-1.2, 1.2)) * stood * new Basis(Vector3.Right, Mathf.Pi / 2) * new Basis(Vector3.Up, GD.Randf() < 0.5f ? Mathf.Pi / 2 : -Mathf.Pi / 2);
        flat = Flat(flat); // whichever way it turned
        var fall = new Fall
        {
            Slot = slot, Size = size, From = from, Out = stood.Z, Stood = stood.GetRotationQuaternion(), Lies = flat.GetRotationQuaternion(), Age = age,
            Land = (from + stood.Z * (float)GD.RandRange(0.28, 0.4)) with { Y = size.X / 2 + 0.003f }
        };
        fall.Land.Y += Ground(fall.Land.X, fall.Land.Z);
        fall.Drop = Mathf.Sqrt(2 * Math.Max(0.05f, from.Y - fall.Land.Y) / Gravity);
        falls.Add(fall);
        Show(fall);
        fallen.VisibleInstanceCount = Math.Min(dropped, MostFallen);
        if (age >= 0)
            Sound(from, "book_slide");
    }

    // ---- A book in the hand, and thrown ----

    /// <summary>
    /// A book the player could take: a loose one in a shelf, or one that lies on the floor.
    /// </summary>
    public readonly record struct Reachable(int Index, bool OnFloor);

    private const float BookReach = 1.15f, ThrowGravity = 7, SettleSeconds = 0.2f;
    private readonly MultiMesh carried = Books.Create(1, lying: true);
    private Vector3 carriedSize;
    private Vector3? speed; // of the thrown one; null = none flies
    private Vector3 at, tumbles;
    private Basis turned = Basis.Identity;
    private Quaternion rests;
    private float grown = 1, settles = -1;
    private bool hit;
    private Func<Vector3, bool> air = _ => true;

    public bool Carries { get; private set; }
    public bool Flies => speed != null;
    public Transform3D LastThrown { get; private set; } // for the checks

    /// <summary>
    /// A thrown book hit something for the first time: how loud it is, everybody can hear.
    /// </summary>
    public event Action<Vector3>? Struck;

    /// <summary>
    /// The book the player looks at from close by.
    /// </summary>
    public Reachable? BookNear(Vector3 eye, Vector3 ahead, Func<Vector3, bool> inSight)
    {
        if (Flies) // there is one model for it
            return null;
        Reachable? best = null;
        float straight = 0.94f;
        void Try(Vector3 place, Reachable book)
        {
            var way = place - eye;
            float far = way.Length();
            if (far < BookReach && way.Dot(ahead) > straight * far && inSight(place))
                (best, straight) = (book, way.Dot(ahead) / far);
        }
        for (int i = 0; i < places.Count; i++)
            if (Mathf.Abs(places[i].X - eye.X) < BookReach && Mathf.Abs(places[i].Z - eye.Z) < BookReach)
                Try(places[i] + Vector3.Up * 0.15f, new(i, false));
        for (int i = 0; i < fallen.VisibleInstanceCount; i++)
            if (fallen.GetInstanceTransform(i) is var place && place.Basis.Scale.Y > 0.01f && falls.All(f => f.Slot != i))
                Try(place * new Vector3(0.5f, 0.5f, -0.5f), new(i, true));
        return best;
    }

    /// <returns>Where its middle was, and how it was turned.</returns>
    public Transform3D Take(Reachable book)
    {
        var (from, index) = book.OnFloor ? (fallen, book.Index) : loose[book.Index];
        var place = from.GetInstanceTransform(index);
        carriedSize = place.Basis.Scale;
        carried.SetInstanceColor(0, from.GetInstanceColor(index));
        carried.SetInstanceCustomData(0, from.GetInstanceCustomData(index));
        from.SetInstanceTransform(index, new Transform3D(Basis.FromScale(Vector3.One * 0.0001f), place.Origin));
        if (!book.OnFloor)
        {
            loose.RemoveAt(book.Index);
            places.RemoveAt(book.Index);
        }
        Carries = true;
        return new Transform3D(place.Basis.Orthonormalized(), place * new Vector3(0.5f, 0.5f, -0.5f));
    }

    /// <param name="middle">Where the hand holds it; null = out of sight.</param>
    public void Carry(Transform3D? middle, float size = 1)
    {
        carried.VisibleInstanceCount = middle == null ? 0 : 1;
        if (middle is { } place)
            Put(place.Origin, turned = place.Basis, grown = size);
    }

    private void Put(Vector3 middle, Basis turn, float size) =>
        carried.SetInstanceTransform(0, new Transform3D(turn, middle - turn * (carriedSize * size * new Vector3(0.5f, 0.5f, -0.5f))).ScaledLocal(carriedSize * size));

    /// <param name="air">Whether a book can be at a place, or hits something there.</param>
    public void Throw(Vector3 from, Vector3 speed, Func<Vector3, bool> air)
    {
        (at, this.speed, this.air, Carries, hit, settles) = (from, speed, air, false, false, -1);
        carried.VisibleInstanceCount = 1;
        tumbles = speed.Length() < 0.1f ? Vector3.Zero : Vector3.Up.Cross(speed).Normalized() * -9;
    }

    private void Fly(float dt)
    {
        if (speed is not { } fast)
            return;
        grown = Mathf.MoveToward(grown, 1, 3 * dt);
        if (settles >= 0) // slaps down flat and slides a little
        {
            settles += dt;
            float down = Mathf.Clamp(settles / SettleSeconds, 0, 1);
            var next = at + fast * (1 - down) * dt;
            if (air(next + fast.Normalized() * 0.12f))
                at = next;
            float lies = Ground(at.X, at.Z) + carriedSize.X / 2 + 0.003f;
            var turn = new Basis(turned.GetRotationQuaternion().Slerp(rests, down));
            Put(at with { Y = Mathf.Lerp(at.Y, lies, down) + 0.03f * Mathf.Sin(Mathf.Pi * down) }, turn, grown = Mathf.Lerp(grown, 1, down));
            if (down < 1)
                return;
            int slot = dropped++ % MostFallen; // from now on one of those on the floor
            falls.RemoveAll(f => f.Slot == slot);
            fallen.SetInstanceColor(slot, carried.GetInstanceColor(0));
            fallen.SetInstanceCustomData(slot, carried.GetInstanceCustomData(0));
            fallen.SetInstanceTransform(slot, carried.GetInstanceTransform(0));
            fallen.VisibleInstanceCount = Math.Min(dropped, MostFallen);
            LastThrown = carried.GetInstanceTransform(0);
            carried.VisibleInstanceCount = 0;
            speed = null;
            return;
        }

        void Strike(float loud)
        {
            if (loud > 0.8f)
                Sound(at, $"book_fall{GD.RandRange(1, 3)}");
            if (!hit)
                Struck?.Invoke(at);
            hit = true;
        }
        for (float left = dt; left > 0 && settles < 0; left -= 0.01f) // small steps, or it would be through a wall
        {
            float step = Math.Min(left, 0.01f);
            fast.Y -= ThrowGravity * step;
            foreach (var axis in new[] { Vector3.Axis.X, Vector3.Axis.Z, Vector3.Axis.Y })
            {
                var next = at;
                next[(int)axis] += fast[(int)axis] * step;
                var edge = next;
                edge[(int)axis] += Mathf.Sign(fast[(int)axis]) * (axis == Vector3.Axis.Y ? 0 : 0.1f);
                if (axis == Vector3.Axis.Y && fast.Y < 0 ? next.Y > Ground(at.X, at.Z) + 0.06f : air(edge))
                {
                    at = next;
                    continue;
                }
                float loud = Mathf.Abs(fast[(int)axis]);
                if (axis == Vector3.Axis.Y && fast.Y < 0) // the floor
                {
                    Strike(Math.Max(1, loud));
                    (settles, rests) = (0, Flat(turned).GetRotationQuaternion());
                    fast = fast with { Y = 0 } * 0.35f;
                    break;
                }
                Strike(loud);
                fast *= 0.7f;
                fast[(int)axis] *= -0.35f;
                tumbles *= -0.6f;
            }
        }
        speed = fast;
        if (settles >= 0)
            return;
        if (tumbles != Vector3.Zero)
            turned = new Basis(tumbles.Normalized(), tumbles.Length() * dt) * turned;
        Put(at, turned, grown);
    }

    /// <summary>
    /// The same book on one of its covers: its thickness has to point upwards or downwards.
    /// </summary>
    private static Basis Flat(Basis turn)
    {
        var up = turn.X.Normalized();
        return new Basis(new Quaternion(up, up.Y >= 0 ? Vector3.Up : Vector3.Down)) * turn;
    }

    private void Sound(Vector3 at, string name)
    {
        var free = thuds.FirstOrDefault(t => !t.Playing) ?? thuds[0];
        free.Position = at;
        free.Play(name, (float)GD.RandRange(0.88, 1.1));
    }

    private const float SlideSeconds = 0.7f, SlideFar = 0.15f, HopSeconds = 0.16f;

    private void Show(Fall fall)
    {
        float slid = Mathf.Clamp(fall.Age / SlideSeconds, 0, 1), down = Mathf.Clamp((fall.Age - SlideSeconds) / fall.Drop, 0, 1);
        float hop = Mathf.Clamp((fall.Age - SlideSeconds - fall.Drop) / HopSeconds, 0, 1);
        // Pushed out from behind, in jerks; then it tips and drops
        var edge = fall.From + fall.Out * SlideFar * (slid * slid + 0.06f * Mathf.Sin(slid * 26) * slid * (1 - slid));
        var at = edge.Lerp(fall.Land, down) with { Y = Mathf.Lerp(edge.Y, fall.Land.Y, down * down) + 0.03f * Mathf.Sin(Mathf.Pi * hop) };
        var turn = fall.Stood.Slerp(fall.Lies, Mathf.SmoothStep(0, 1, down));
        var basis = new Basis(turn) * new Basis(Vector3.Back, 0.12f * Mathf.Sin(Mathf.Pi * hop));
        fallen.SetInstanceTransform(fall.Slot, new Transform3D(basis, at - basis * (fall.Size * new Vector3(0.5f, 0.5f, -0.5f))).ScaledLocal(fall.Size));
    }

    // ---- Every frame ----

    /// <param name="ghost">Where the ghost is, if there is one: candles nearly go out beside it, and books fall more often.</param>
    public void Animate(float dt, Vector3 player, Vector3 ahead, Vector3? ghost, Func<Vector3, bool> inSight)
    {
        time += dt;
        foreach (var (light, flames, own) in candles)
        {
            if (light.Position.DistanceTo(player) > Seen + 3)
                continue;
            float power = Math.Max(0.35f, 1 + 0.55f * unrest.GetNoise1D(time * 2.2f + own) + 0.45f * unrest.GetNoise1D(time * 7 + own));
            power *= 1 - 0.6f * Mathf.SmoothStep(0.3f, 0.6f, unrest.GetNoise1D(time * 0.6f + own + 500)); // a draught
            if (ghost is { } it)
                power *= Mathf.Lerp(0.12f, 1, Mathf.SmoothStep(0.6f, 2.6f, (light.Position - it - Vector3.Up * Mathf.Clamp(light.Position.Y - it.Y, 0, 2)).Length()));
            light.LightEnergy = 1.3f * power;
            foreach (var one in flames)
                one.SetInstanceShaderParameter("power", Mathf.Clamp(power, 0.2f, 1.2f));
        }

        Fly(dt);
        nextFall -= dt * (ghost is { } close && close.DistanceTo(player) < 5 ? 3 : 1);
        if (nextFall <= 0)
            nextFall = DropBooks(player, ahead, inSight) ? (float)GD.RandRange(18.0, 45.0) : 1.5f;

        for (int i = falls.Count - 1; i >= 0; i--)
        {
            var fall = falls[i];
            bool waited = fall.Age < 0;
            fall.Age += dt;
            if (waited && fall.Age >= 0)
                Sound(fall.From, "book_slide");
            if (!fall.Hit && fall.Age > SlideSeconds + fall.Drop - 0.02f)
            {
                fall.Hit = true;
                Sound(fall.Land, $"book_fall{GD.RandRange(1, 3)}");
            }
            Show(fall);
            if (fall.Age > SlideSeconds + fall.Drop + HopSeconds)
                falls.RemoveAt(i);
        }
    }
}
