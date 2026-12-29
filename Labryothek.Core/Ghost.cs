namespace Labryothek.Core
{
    /// <summary>
    /// What the ghost is doing; the views show it (HUD eye, sounds).
    /// </summary>
    public enum GhostMood
    {
        Wandering, // drifts from place to place
        Listening, // heard something and goes to look
        Hunting,   // sees the player and follows
        Searching, // lost sight of the player and looks where it saw them last
        Watched,   // the one of brass: stands still because somebody looks at it, or because a star falls
        RunDown    // the same with its spring at an end: a heap of rods, for a while
    }

    /// <summary>
    /// The library ghost: drifts through the maze, goes to noises it hears and hunts the player once it sees them.
    /// It is faster than a running player, so one has to shake it off: once it does not see them any more it only rushes to where it saw
    /// them last, stops and looks around once. Walls and locked doors stop it, and it neither sees nor hears through them: until a door is unlocked
    /// it stays on the player's side. Map units as in the 3D view: cell (x, y) spans x..x+1 and z = y..y+1. Facing 0 looks north
    /// (-Z), positive turns clockwise, so forward is (sin, -cos).
    /// </summary>
    public class Ghost
    {
        public const double WanderSpeed = 1.0, ListenSpeed = 1.6, HuntSpeed = 4.4; // cells per second (the player walks 2.2 and runs 4)
        public const double SightRange = 7, SneakSightRange = 4.5; // cells; a sneaking player is seen only closer
        public const double DarkSightRange = 4, DarkSneakSightRange = 2.5; // the same for a player without a light
        public const double SightHalfAngle = 55 * Math.PI / 180;    // ~110° field of view
        public const double FeelRange = 1.0;   // this close it notices the player in any direction
        public const double CatchRange = 0.55;

        /// <summary>
        /// How far from the start (in cells along the corridors) it begins, and begins again once it caught the player: out of sight and earshot.
        /// From closer by it has whoever starts in a dead end again and again before they get anywhere.
        /// </summary>
        public const double FairStart = 24;

        // How far (in cells along the corridors) a noise of the player carries
        public const double SprintNoise = 9, WalkNoise = 5, SneakNoise = 1.5, BumpNoise = 6, KeyNoise = 5, DoorNoise = 7;
        private const double EyeHeight = 0.9; // of both
        private const double TurnSpeed = 4;     // radians per second
        private const double LookAroundSeconds = 2.5; // where a noise or the player was: turns around once, then goes on

        // The blind one
        public const double BlindHuntSpeed = 3.6; // slower than a running player, but whoever runs is heard
        public const double NearNoise = 4.5;      // a noise this close is no longer looked into but hunted

        // The one of brass
        public const double StalkSpeed = 1.4, ChaseSpeed = 3.3; // whoever only walks is caught up with, whoever runs is not
        public const double FirstSpring = 5, LongestSpring = 10; // seconds of being looked at until its spring is at an end: one more each time
        public const double DownSeconds = 14, StarSeconds = 6;

        private readonly GameLogic game;
        private readonly Dictionary<(int, int), Cell> cells;
        private readonly Random random;
        private readonly Plan? plan; // null = it floats from cell to cell
        private readonly Func<Spot> findHome;
        private Spot home;
        private readonly List<Spot> path = new();
        private Spot? lastSeen;
        private (double x, double z) seenAt; // the player's exact spot while hunting: the last bit of the way is straight
        private double lookAround; // seconds left of looking around

        public double X { get; private set; }
        public double Z { get; private set; }
        public double Y => FloorAt(X, Z);
        public double Facing { get; private set; }
        public GhostMood Mood { get; private set; }

        /// <summary>
        /// Another ghost, the archivist's apprentice: sees nothing, hears much farther, and hunts noises. Whoever stands still or sneaks away
        /// is safe from it, light or not, as long as it does not run into them.
        /// </summary>
        public bool Blind { get; private init; }

        /// <summary>
        /// Balthasar, the stargazer who built himself of brass: moves only while nobody looks at him (<see cref="Prey.Watching"/>), but then he never stays
        /// away for long. Being looked at winds his spring down.
        /// </summary>
        public bool Clockwork { get; private init; }

        private double spring = FirstSpring, wound = FirstSpring; // seconds that are left, and that it has when it is fully wound
        private double down, gazing;  // seconds it still lies there, or looks after a falling star
        private GhostMood before;     // what it was doing when somebody looked
        private Spot? stalked;        // the nearest player, unless they hide

        /// <summary>
        /// How far its spring is still wound, 0 to 1.
        /// </summary>
        public double Wound => Mood == GhostMood.RunDown ? 0 : spring / wound;

        /// <summary>
        /// Raised when the mood changes, e.g. to play a sound when it starts hunting.
        /// </summary>
        public event Action<GhostMood>? MoodChanged;

        private Ghost(GameLogic game, Func<Spot> findHome, Random random, Plan? plan = null)
        {
            this.game = game;
            this.plan = plan;
            this.findHome = findHome;
            this.random = random;
            cells = game.Map.ToDictionary(c => (c.X, c.Y));
            Reset();
        }

        /// <summary>
        /// A ghost that starts far from the player, see <see cref="Far"/>.
        /// </summary>
        /// <returns>Null if the maze is too small for a fair chase.</returns>
        public static Ghost? Create(GameLogic game, Random random, bool blind = false, bool clockwork = false)
        {
            var cells = game.Map.ToDictionary(c => (c.X, c.Y));
            Dictionary<(int x, int y), double> Ways(bool locked) => Distances(game, cells, (game.Player.X, game.Player.Y), locked);
            return Ways(true).Values.Max() < 8 ? null : new Ghost(game, () => Middle(Far(Ways, random)), random) { Blind = blind, Clockwork = clockwork };
        }

        /// <summary>
        /// The same on a ground plan.
        /// </summary>
        public static Ghost Create(GameLogic game, Plan plan, Random random, bool blind = false, bool clockwork = false)
        {
            int start = Enumerable.Range(0, plan.Places).MinBy(p => (plan.Place(p) - plan.Start).Length);
            Dictionary<int, double> Ways(bool locked) => plan.Steps(start, plan.Shut(locked)).ToDictionary(s => s.Key, s => s.Value.Far);
            return new Ghost(game, () => plan.Place(Far(Ways, random)), random, plan) { Blind = blind, Clockwork = clockwork };
        }

        /// <summary>
        /// A random place at least 60 % of the longest way from the start, and <see cref="FairStart"/>. It is on the player's side of the locked doors;
        /// only where that side is too small, it may wait behind them. Where nothing is that far, it is the farthest place of all.
        /// </summary>
        /// <param name="ways">How far it is from the start to every place; false = as if no door was locked.</param>
        private static T Far<T>(Func<bool, Dictionary<T, double>> ways, Random random) where T : notnull
        {
            var reached = ways(true);
            if (reached.Values.Max() < FairStart)
                reached = ways(false);
            double longest = reached.Values.Max(), least = Math.Max(longest * 0.6, Math.Min(longest, FairStart));
            var far = reached.Where(w => w.Value >= least).Select(w => w.Key).ToList();
            return far[random.Next(far.Count)];
        }

        /// <summary>
        /// A ghost that starts in this cell, every time.
        /// </summary>
        public static Ghost At(GameLogic game, (int x, int y) home, Random random, bool blind = false, bool clockwork = false) => new(game, () => Middle(home), random) { Blind = blind, Clockwork = clockwork };

        /// <summary>
        /// Back to the beginning, unaware of the player (after it caught them): far away, and rather somewhere else than the last time.
        /// </summary>
        /// <param name="player">Where the player goes on in the middle of the maze: as far as possible from there, too.</param>
        public void Reset(Spot? player = null)
        {
            home = player is { } at ? Enumerable.Range(0, 12).Select(_ => findHome()).MaxBy(h => (h - at).Length) : findHome();
            (X, Z) = (home.X, home.Z);
            path.Clear();
            lastSeen = null;
            lookAround = down = gazing = 0;
            spring = wound = FirstSpring;
            before = GhostMood.Wandering;
            SetMood(GhostMood.Wandering);
        }

        /// <summary>
        /// A noise at (x, z): if the ghost is at most <paramref name="reach"/> cells away along the corridors (sound
        /// does not go through walls), it goes there to look. A ghost that is hunting does not care, nor one that searches
        /// where it lost the player: that is the time to get away. The blind one always listens.
        /// </summary>
        /// <returns>True if the ghost heard it.</returns>
        public bool Hear(double x, double z, double reach)
        {
            if (!Blind && Mood is GhostMood.Hunting or GhostMood.Searching || Mood is GhostMood.Watched or GhostMood.RunDown)
                return false;
            if (Blind)
                reach = Math.Max(reach, reach * 1.8 - 1.2); // sneaking stays as quiet as it is

            if (plan != null && (new Spot(x, z) - new Spot(X, Z)).Length > reach)
                return false; // spares the search: there is a noise with every step
            var way = Way(new(x, z), reach);
            if (way == null || Length(way) > reach)
                return false;

            Follow(way);
            lookAround = 0;
            SetMood(Blind && (Mood == GhostMood.Hunting || Length(way) < NearNoise) ? GhostMood.Hunting : GhostMood.Listening);
            return true;
        }

        public (int x, int y) Home => Cell(home.X, home.Z);
        public Spot HomeSpot => home;

        /// <summary>
        /// This cell has become a wall: if its way leads through there, it takes another one.
        /// </summary>
        public void WayClosed(Cell cell)
        {
            if (path.Contains(Middle((cell.X, cell.Y))))
                Follow(Way(path[^1]));
        }

        /// <summary>
        /// The same for a place on a ground plan.
        /// </summary>
        public void WayClosed(Spot at)
        {
            if (path.Any(p => (p - at).Length < 0.8))
                Follow(Way(path[^1]));
        }

        /// <summary>
        /// Puts it where it is in the game of the one who leads it.
        /// </summary>
        public void Mirror(double x, double z, double facing, GhostMood mood, double wound = 1)
        {
            (X, Z, Facing, spring) = (x, z, facing, wound * this.wound);
            if (mood == Mood)
                return;
            Mood = mood;
            MoodChanged?.Invoke(mood);
        }

        /// <summary>
        /// Somebody it is after, as in <see cref="Update(double, double, double, bool, bool)"/>.
        /// </summary>
        /// <param name="Watching">Sees the one of brass at this moment.</param>
        public readonly record struct Prey(double X, double Z, bool Sneaking = false, bool Dark = false, bool Hidden = false, bool Watching = false);

        /// <summary>
        /// One step of the ghost's life: look for the player, then move.
        /// </summary>
        /// <param name="sneaking">The player crouches: seen only from closer.</param>
        /// <param name="dark">The player carries no light: the same, and even closer.</param>
        /// <returns>True if it caught the player.</returns>
        public bool Update(double dt, double playerX, double playerZ, bool sneaking, bool dark = false) =>
            Update(dt, new[] { new Prey(playerX, playerZ, sneaking, dark, game.PlayerHidden) }) == 0;

        private int after = -1; // whom it hunts

        /// <summary>
        /// The same with several players: it hunts the nearest one it sees.
        /// </summary>
        /// <returns>Which of them it caught, -1 = none.</returns>
        public int Update(double dt, IReadOnlyList<Prey> players)
        {
            double Far(int i) => (new Spot(players[i].X, players[i].Z) - new Spot(X, Z)).Length;
            if (Clockwork)
            {
                if (Halts(dt, players.Any(p => p.Watching)))
                    return -1;
                var near = players[Enumerable.Range(0, players.Count).MinBy(Far)];
                stalked = near.Hidden ? null : new(near.X, near.Z);
            }
            // Hidden in a wardrobe or under a table: unseen, unless it is hunting the player (then it saw them go in)
            int seen = Blind ? -1 : Enumerable.Range(0, players.Count).Where(i => players[i] is var p && (p.Hidden ? Mood == GhostMood.Hunting && after == i : Sees(p.X, p.Z, p.Sneaking, p.Dark))).OrderBy(Far).FirstOrDefault(-1);
            if (Blind)
            {
                if (Mood == GhostMood.Hunting && path.Count == 0)
                    SetMood(GhostMood.Searching); // nothing more to be heard here
            }
            else if (seen >= 0)
            {
                after = seen;
                var (playerX, playerZ) = (players[seen].X, players[seen].Z);
                var player = plan != null ? new Spot(playerX, playerZ) : Middle(Cell(playerX, playerZ));
                if (lastSeen is not { } last || (last - player).Length > (plan != null ? 0.4 : 0) || path.Count == 0)
                {
                    Follow(Way(player));
                    lastSeen = player;
                }
                seenAt = (playerX, playerZ);
                lookAround = 0;
                SetMood(GhostMood.Hunting);
            }
            else if (Mood == GhostMood.Hunting)
                SetMood(GhostMood.Searching); // the path still leads to where it saw the player last

            Move(dt);
            for (int i = 0; i < players.Count; i++)
                if (Far(i) < CatchRange && Math.Abs(FloorAt(players[i].X, players[i].Z) - Y) < 1
                    && (!players[i].Hidden || Mood == GhostMood.Hunting && !Blind && after == i)) // drifting past a wardrobe it does not know about
                    return i;
            return -1;
        }

        /// <summary>
        /// Whether the one of brass has to stand still: somebody looks, a star falls, or its spring is at an end. Even then it only gets up again once nobody looks.
        /// </summary>
        private bool Halts(double dt, bool watched)
        {
            down -= dt;
            gazing -= dt;
            if (Mood == GhostMood.RunDown && (down > 0 || gazing > 0 || watched))
                return true;
            if (!watched && gazing <= 0)
            {
                spring = Math.Min(wound, spring + dt / 2); // winds itself up again
                if (Mood is GhostMood.Watched or GhostMood.RunDown)
                    SetMood(before);
                return false;
            }
            if (Mood != GhostMood.Watched)
                before = Mood;
            SetMood(GhostMood.Watched);
            if (watched && (spring -= dt) <= 0)
            {
                spring = wound = Math.Min(LongestSpring, wound + 1);
                down = DownSeconds;
                path.Clear();
                lastSeen = null;
                before = GhostMood.Wandering; // has forgotten what it was after
                SetMood(GhostMood.RunDown);
            }
            return true;
        }

        /// <summary>
        /// A star falls: the one of brass has to begin its count anew, and looks after it.
        /// </summary>
        public void StarFalls() => gazing = Clockwork ? StarSeconds : 0;

        /// <summary>
        /// True if the player at (x, z) is in the ghost's field of view, close enough and not behind a wall or a
        /// closed door; or right next to it. It looks over furniture, unless the player crouches behind it.
        /// </summary>
        public bool Sees(double x, double z, bool sneaking, bool dark = false)
        {
            if (Blind)
                return false;
            double dx = x - X, dz = z - Z, distance = Math.Sqrt(dx * dx + dz * dz);
            if (Math.Abs(FloorAt(x, z) - Y) < 1 && distance < FeelRange && Open(x, z, false)) // not through a ceiling
                return true;
            if (distance > (dark ? sneaking ? DarkSneakSightRange : DarkSightRange : sneaking ? SneakSightRange : SightRange))
                return false;

            double angle = Math.Atan2(dx, -dz); // same convention as Facing
            if (!Clockwork && Math.Abs(Math.IEEERemainder(angle - Facing, 2 * Math.PI)) > SightHalfAngle) // that one has a lens on every side
                return false;

            return Open(x, z, sneaking);
        }

        /// <summary>
        /// Whether neither a wall nor a closed door is between it and a place, nor furniture if somebody ducks there.
        /// </summary>
        private bool Open(double x, double z, bool sneaking)
        {
            // Along the line of sight, every cell between the two must let light through
            if (plan != null)
                return plan.Clear(new(X, Z), new(x, z), low: sneaking);
            var from = Cell(X, Z);
            var to = Cell(x, z);
            return GameLogic.ClearLine(game, cells, (X, Y + EyeHeight, Z), (x, FloorAt(x, z) + EyeHeight, z),
                c => (c.X, c.Y) != from && (c.X, c.Y) != to && !game.IsPassable(c) && (sneaking || !game.Furniture.ContainsKey((c.X, c.Y))));
        }

        private void Move(double dt)
        {
            if (path.Count == 0 && Mood == GhostMood.Hunting)
            {
                // In the player's cell: straight at them
                double dx = seenAt.x - X, dz = seenAt.z - Z, distance = Math.Sqrt(dx * dx + dz * dz);
                if (distance > 1e-6)
                {
                    TurnTowards(Math.Atan2(dx, -dz), dt);
                    double closer = Math.Min(distance, Pace * dt);
                    X += dx / distance * closer;
                    Z += dz / distance * closer;
                }
                return;
            }

            if (path.Count == 0)
            {
                if (Mood != GhostMood.Wandering)
                {
                    // Arrived where the noise or the player was: turn around once, looking for them
                    if (lookAround <= 0)
                        lookAround = LookAroundSeconds;
                    lookAround -= dt;
                    Facing = Math.IEEERemainder(Facing + 2 * Math.PI / LookAroundSeconds * dt, 2 * Math.PI);
                    if (lookAround > 0)
                        return;
                    lookAround = 0;
                    SetMood(GhostMood.Wandering);
                }
                Spot Somewhere() => plan?.Place(random.Next(plan.Places)) ?? Middle(RandomOpenCell());
                Follow(Way(stalked is { } there ? Enumerable.Range(0, 5).Select(_ => Somewhere()).MinBy(s => (s - there).Length) : Somewhere()));
                if (path.Count == 0)
                    return;
            }

            double step = Pace * dt;
            while (step > 0 && path.Count > 0)
            {
                double tx = path[0].X, tz = path[0].Z, dx = tx - X, dz = tz - Z;
                double distance = Math.Sqrt(dx * dx + dz * dz);
                if (distance > 1e-6)
                    TurnTowards(Math.Atan2(dx, -dz), dt);
                if (distance <= step)
                {
                    (X, Z) = (tx, tz);
                    path.RemoveAt(0);
                    step -= distance;
                }
                else
                {
                    X += dx / distance * step;
                    Z += dz / distance * step;
                    step = 0;
                }
            }
        }

        private double Pace => Mood switch
        {
            GhostMood.Hunting or GhostMood.Searching => Blind ? BlindHuntSpeed : Clockwork ? ChaseSpeed : HuntSpeed,
            GhostMood.Wandering => Clockwork ? StalkSpeed : WanderSpeed,
            _ => ListenSpeed
        };

        private void TurnTowards(double target, double dt)
        {
            double turn = Math.IEEERemainder(target - Facing, 2 * Math.PI);
            double most = TurnSpeed * dt;
            Facing = Math.IEEERemainder(Facing + Math.Clamp(turn, -most, most), 2 * Math.PI);
        }

        private void Follow(List<Spot>? way)
        {
            path.Clear();
            path.AddRange(way ?? new());
        }

        private static Spot Middle((int x, int y) cell) => new(cell.x + 0.5, cell.y + 0.5);

        /// <summary>
        /// The way from here, without where it is now; null if there is none.
        /// </summary>
        private List<Spot>? Way(Spot to, double most = double.MaxValue)
        {
            if (plan == null)
                return Way(Cell(X, Z), Cell(to.X, to.Z))?.Select(Middle).ToList();
            var way = plan.WayOfGhost(new(X, Z), to, most == double.MaxValue ? most : most * 1.2);
            return way.Count == 0 ? null : way.Skip(1).ToList();
        }

        private double Length(List<Spot> way) => plan == null ? way.Count : way.Zip(way.Skip(1), (a, b) => (b - a).Length).Sum();

        private void SetMood(GhostMood mood)
        {
            if (mood == Mood)
                return;
            Mood = mood;
            MoodChanged?.Invoke(mood);
        }

        private (int x, int y) RandomOpenCell()
        {
            var open = cells.Values.Where(game.IsFloor).ToList();
            var cell = open[random.Next(open.Count)];
            return (cell.X, cell.Y);
        }

        private double FloorAt(double x, double z) => plan != null ? plan.FloorAt(x, z) : cells.TryGetValue(Cell(x, z), out var cell) ? cell.FloorAt(x, z) : 0;

        private static (int x, int y) Cell(double x, double z) => ((int)Math.Floor(x), (int)Math.Floor(z));

        /// <summary>
        /// The shortest way through everything but walls, locked doors and furniture, without the cell it starts in; null if there is none.
        /// </summary>
        private List<(int x, int y)>? Way((int x, int y) from, (int x, int y) to)
        {
            var parents = new Dictionary<(int, int), (int, int)> { [from] = from };
            var queue = new Queue<(int x, int y)>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                if (cell == to)
                {
                    var way = new List<(int x, int y)>();
                    for (var at = to; at != from; at = parents[at])
                        way.Add(at);
                    way.Reverse();
                    return way;
                }
                foreach (var next in Neighbours(cells, cell).Where(n => (n == to || game.IsFloor(cells[n])) && !Shut(game, cells[n]))) // around the furniture, or under the table to the player
                    if (parents.TryAdd(next, cell))
                        queue.Enqueue(next);
            }
            return null;
        }

        private static Dictionary<(int x, int y), double> Distances(GameLogic game, Dictionary<(int, int), Cell> cells, (int x, int y) from, bool locked)
        {
            var distances = new Dictionary<(int x, int y), double> { [from] = 0 };
            var queue = new Queue<(int x, int y)>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                foreach (var next in Neighbours(cells, cell).Where(n => game.IsFloor(cells[n]) && !(locked && Shut(game, cells[n]))))
                    if (distances.TryAdd(next, distances[cell] + 1))
                        queue.Enqueue(next);
            }
            foreach (var door in distances.Keys.Where(d => Shut(game, cells[d])).ToList())
                distances.Remove(door); // nobody starts in there
            return distances;
        }

        private static bool Shut(GameLogic game, Cell cell) => cell.Type == CellType.Door && !game.IsPassable(cell);

        private static IEnumerable<(int x, int y)> Neighbours(Dictionary<(int, int), Cell> cells, (int x, int y) cell)
        {
            foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
            {
                var next = (cell.x + dx, cell.y + dy);
                if (cells.TryGetValue(next, out var c) && cells[cell].Joins(c))
                    yield return next;
            }
        }
    }
}
