namespace Labryothek.Core
{
    /// <summary>
    /// One floor of a tower on a ground plan: a square of it that lies this many levels up.
    /// </summary>
    public sealed record Storey(Spot Corner, double Size, int Level);

    /// <summary>
    /// Stairs, straight between two walls.
    /// </summary>
    /// <param name="At">Their middle.</param>
    /// <param name="Turn">The way up: (cos, sin).</param>
    /// <param name="Wide">To each side.</param>
    /// <param name="Level">Where they begin.</param>
    public sealed record Flight(Spot At, double Turn, double Wide, int Level)
    {
        public const double Long = 4;

        public Spot Way { get; } = new(Math.Round(Math.Cos(Turn)), Math.Round(Math.Sin(Turn))); // always along an axis

        /// <summary>
        /// How far up a place is, 0..1 on the stairs.
        /// </summary>
        public double Along(Spot at) => (at - At).Dot(Way) / Long + 0.5;

        /// <summary>
        /// Whether a place is on the stairs or in the walls beside them.
        /// </summary>
        /// <param name="more">So far around them as well.</param>
        public bool Has(Spot at, double more = 0) => Math.Abs((at - At).Dot(Way)) < Long / 2 + more && Math.Abs((at - At).Cross(Way)) < Wide + 0.5 + more;
    }

    public sealed partial class Plan
    {
        /// <summary>
        /// The floors of a tower, from the lowest one; empty = everything lies on one level.
        /// </summary>
        public IReadOnlyList<Storey> Storeys { get; init; } = Array.Empty<Storey>();
        public IReadOnlyList<Flight> Flights { get; init; } = Array.Empty<Flight>();

        /// <summary>
        /// The level a place lies on; for stairs the one they begin on.
        /// </summary>
        public int LevelAt(double x, double z)
        {
            if (Storeys.Count == 0)
                return 0;
            if (FlightAt(x, z) is { } flight)
                return flight.Level;
            var (level, nearest) = (0, double.MaxValue);
            for (int i = 0; i < Storeys.Count; i++) // asked for many times in every frame
            {
                var storey = Storeys[i];
                double away = Math.Max(Math.Abs(x - storey.Corner.X - storey.Size / 2), Math.Abs(z - storey.Corner.Z - storey.Size / 2));
                if (away < nearest)
                    (level, nearest) = (storey.Level, away);
            }
            return level;
        }

        public Flight? FlightAt(double x, double z)
        {
            for (int i = 0; i < Flights.Count; i++)
                if (Flights[i].Has(new(x, z)))
                    return Flights[i];
            return null;
        }

        /// <summary>
        /// How high the floor is at this place.
        /// </summary>
        public double FloorAt(double x, double z) => Storeys.Count == 0 ? 0
            : (FlightAt(x, z) is { } flight ? flight.Level + flight.Along(new(x, z)) : LevelAt(x, z)) * Cell.LevelHeight;

        private bool OnStairs(Spot at, double near) => Flights.Any(f => f.Has(at, near));
    }

    public sealed partial class PlanGenerator
    {
        private readonly List<Spot> ports = new(); // where the stairs begin and end; the first crossings

        /// <summary>
        /// A tower whose floors are ground plans of free shapes. They lie beside each other round a corner, each one level higher than the one
        /// before and never above it, so a tower is still a flat map (as in <see cref="Tower"/>); the stairs fill the gaps between them.
        /// </summary>
        /// <param name="floors">2 to 4.</param>
        /// <param name="size">Of each side of a floor, 20 or more.</param>
        public static Plan GenerateTower(int floors, int size, int keys, Random random)
        {
            if (floors is < 2 or > 4)
                throw new ArgumentOutOfRangeException(nameof(floors), floors, "A tower has 2 to 4 floors.");
            for (int tries = 0; ; tries++)
            {
                var plan = Pile(floors, size, random);
                if (plan.Furnish(keys, random) || tries > 60)
                    return plan;
            }
        }

        private static Plan Pile(int floors, int size, Random random)
        {
            const int gap = (int)Flight.Long;
            int pitch = size + gap;
            // Round the corner, beginning anywhere and either way
            var round = new[] { (x: 0, z: 0), (x: 1, z: 0), (x: 1, z: 1), (x: 0, z: 1) };
            int begin = random.Next(4), turn = random.Next(2) * 2 - 1;
            var tiles = Enumerable.Range(0, floors).Select(i => round[((begin + turn * i) % 4 + 4) % 4]).ToList();
            if (floors == 2) // no empty half
            {
                int leastX = tiles.Min(t => t.x), leastZ = tiles.Min(t => t.z);
                tiles = tiles.Select(t => (t.x - leastX, t.z - leastZ)).ToList();
            }
            Spot Corner(int floor) => new(tiles[floor].x * pitch, tiles[floor].z * pitch);

            // The stairs lie towards the outside: so the ones up and the ones down of a floor are far apart
            var aside = Enumerable.Range(0, floors - 1).Select(_ => Rim + 3 + (size / 2.0 - Rim - 4) * random.NextDouble()).ToList();
            Spot Port(int floor, bool up)
            {
                int stairs = up ? floor : floor - 1, other = up ? floor + 1 : floor - 1;
                var (dx, dz) = (tiles[other].x - tiles[floor].x, tiles[other].z - tiles[floor].z);
                double Edge(int way) => way > 0 ? size - Rim : Rim;
                double Outer(int at) => at == 0 ? aside[stairs] : size - aside[stairs];
                return dx != 0 ? new(Edge(dx), Outer(tiles[floor].z)) : new(Outer(tiles[floor].x), Edge(dz));
            }

            var styles = Styles.OrderBy(_ => random.Next()).ToList(); // no two floors alike
            var made = new List<(PlanGenerator Floor, List<int> Keep)>();
            for (int floor = 0; floor < floors; floor++)
                for (int tries = 0; ; tries++)
                {
                    var one = new PlanGenerator(size, random);
                    if (floor > 0)
                        one.ports.Add(Port(floor, up: false));
                    if (floor < floors - 1)
                        one.ports.Add(Port(floor, up: true));
                    one.Lay(styles[(floor + tries / 12) % styles.Count]); // some places do not suit a style
                    var keep = one.Largest();
                    if (tries < 200 && (Enumerable.Range(0, one.ports.Count).Any(p => !keep.Contains(1000 + p)) || keep.Count(n => n < 1000) < 2 || keep.Count < size * size / 30 || !one.PortsFree()))
                        continue;
                    made.Add((one, keep));
                    break;
                }

            // All in one plan: rooms first, then crossings
            var number = new Dictionary<(int floor, int node), int>();
            foreach (bool rooms in new[] { true, false })
                for (int floor = 0; floor < floors; floor++)
                    foreach (int node in made[floor].Keep.Where(n => n < 1000 == rooms))
                        number[(floor, node)] = number.Count;
            var corridors = new List<Corridor>();
            var flights = new List<Flight>();
            for (int floor = 0; floor < floors; floor++)
            {
                var (one, keep) = made[floor];
                var corner = Corner(floor);
                corridors.AddRange(one.corridors.Where(c => keep.Contains(c.from)).Select(c => new Corridor(number[(floor, c.from)], number[(floor, c.to)], c.line.Select(s => s + corner).ToList(), c.half)));
                if (floor == floors - 1)
                    continue;
                const double half = 0.8;
                Spot from = corner + Port(floor, up: true), to = Corner(floor + 1) + Port(floor + 1, up: false), way = to - from;
                int count = (int)(way.Length / 0.4);
                corridors.Add(new(number[(floor, 1000 + (floor > 0 ? 1 : 0))], number[(floor + 1, 1000)], Enumerable.Range(0, count + 1).Select(i => from + way * ((double)i / count)).ToList(), Enumerable.Repeat(half, count + 1).ToList()));
                flights.Add(new((from + to) * 0.5, Math.Atan2(way.Z, way.X), half, floor));
            }
            // From the farthest corner of the lowest floor to the farthest room of the highest one
            var ways = made[0].Floor.Steps(1000);
            var start = made[0].Floor.Place(ways.MaxBy(n => n.Value + (n.Key < 1000 ? -100 : 0)).Key) + Corner(0);
            var top = made[^1].Floor;
            var goal = top.Place(top.Steps(1000).MaxBy(n => n.Value + (n.Key < 1000 ? top.rooms[n.Key].Tall ? 14 : 8 : 0)).Key) + Corner(floors - 1);
            return new Plan("tower", (tiles.Max(t => t.x) + 1) * pitch - gap, (tiles.Max(t => t.z) + 1) * pitch - gap,
                made.SelectMany((m, floor) => m.Keep.Where(n => n < 1000).Select(n => m.Floor.rooms[n] with { Middle = m.Floor.rooms[n].Middle + Corner(floor) })).ToList(),
                made.SelectMany((m, floor) => m.Keep.Where(n => n >= 1000).Select(n => m.Floor.Place(n) + Corner(floor))).ToList(), corridors, start, goal)
            {
                Storeys = Enumerable.Range(0, floors).Select(i => new Storey(Corner(i), size, i)).ToList(), Flights = flights
            };
        }

        /// <summary>
        /// Nothing lies between the stairs and the edge of the floor.
        /// </summary>
        private bool PortsFree() => ports.All(port =>
        {
            var way = port.X < Rim + 0.1 ? new Spot(-1, 0) : port.X > size - Rim - 0.1 ? new Spot(1, 0) : port.Z < Rim + 0.1 ? new Spot(0, -1) : new Spot(0, 1);
            return Enumerable.Range(0, 6).All(i => rooms.All(r => r.Distance(port + way * (i * 0.42)) > 1.6));
        });
    }
}
