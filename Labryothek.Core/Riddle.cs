namespace Labryothek.Core
{
    public enum Sign { Sun, Moon, Star }

    /// <summary>
    /// A bookcase closes the only way on. It gives way once three books, each with a sign on its back, were pulled in the order a note tells.
    /// </summary>
    public sealed class Riddle
    {
        public required Block Bookcase { get; init; }
        public required int Corridor { get; init; }

        /// <summary>
        /// In the order they have to be pulled.
        /// </summary>
        public required IReadOnlyList<(Nook Nook, Sign Sign)> Books { get; init; }
        public required Nook Note { get; init; }

        public int Pulled { get; private set; }
        public bool Solved => Pulled == Books.Count;

        /// <returns>False if it was the wrong one: then all of them are back.</returns>
        public bool Pull(Sign sign)
        {
            bool right = !Solved && Books[Pulled].Sign == sign;
            Pulled = Solved ? Pulled : right ? Pulled + 1 : 0;
            return right;
        }

        public bool IsOut(Sign sign) => Books.Take(Pulled).Any(b => b.Sign == sign);
    }

    public sealed partial class Plan
    {
        public Riddle? Riddle { get; private set; }

        /// <summary>
        /// Hides the way to the goal or to a key behind a bookcase. The books and the note lie where one gets to without any key.
        /// </summary>
        /// <returns>False if this plan has no good place for it.</returns>
        public bool PutRiddle(Random random)
        {
            var shut = Shut();
            (int Key, int To)? moved = null;
            var wanted = Keys.Select(k => Enumerable.Range(0, Places).MinBy(p => (Place(p) - k.At).Length)).Append(GoalPlace).ToList();
            var free = Steps(StartPlace, shut); // without any key
            var order = Enumerable.Range(0, Corridors.Count).OrderBy(_ => random.Next()).ToList();
            foreach (var (corridor, moveKey) in order.Select(c => (c, false)).Concat(order.Select(c => (c, Keys.Count > 0)))) // best where something lies behind it already, else a key goes there
            {
                if (shut.Contains(corridor) || !ShelfStands(corridor))
                    continue;
                // The only way there, whatever the bookcases that move do; and enough left on this side
                var side = Steps(StartPlace, new HashSet<int> { corridor });
                var near = Steps(StartPlace, shut.Append(corridor).ToHashSet());
                if (near.Count < 6 || (moveKey ? near.Count == free.Count : wanted.All(side.ContainsKey)))
                    continue;
                var spot = Across(corridor)!;
                var bookcase = new Block { At = spot.At, Turn = spot.Turn, Wide = spot.Wide, Deep = 0.5 };
                Riddle = new Riddle { Bookcase = bookcase, Corridor = corridor, Books = Array.Empty<(Nook, Sign)>(), Note = new(default, default) };
                Secret = bookcase;
                if (moveKey)
                {
                    int to = Nooks.FindIndex(Keys.Count, n => WayOfGhost(Start, n.Front).Count == 0 && free.Keys.Except(near.Keys).Any(p => Clear(Place(p), n.Front)));
                    if (to < 0 || (Nooks[to].Front - spot.At).Length < 1.2)
                    {
                        (Riddle, Secret) = (null, null);
                        continue;
                    }
                    int key = random.Next(Keys.Count);
                    (Nooks[key], Nooks[to]) = (Nooks[to], Nooks[key]);
                    Keys[key] = (Nooks[key].Front, Keys[key].Color);
                    moved = (key, to);
                }
                var found = new List<Nook>();
                foreach (var (nook, apart) in new[] { 4.0, 1.5 }.SelectMany(a => Nooks.Skip(Keys.Count).OrderBy(_ => random.Next()).Select(n => (n, a))).ToList()) // far from each other, if there is space
                    if (found.Count < 4 && found.All(f => (f.Front - nook.Front).Length > apart) && WayOfGhost(Start, nook.Front).Count > 0)
                        found.Add(nook);
                if (found.Count == 4)
                {
                    var signs = Enum.GetValues<Sign>().OrderBy(_ => random.Next()).ToList();
                    Riddle = new Riddle { Bookcase = bookcase, Corridor = corridor, Books = found.Take(3).Select((n, i) => (n, signs[i])).ToList(), Note = found[3] };
                    return true;
                }
                (Riddle, Secret) = (null, null);
                if (moved is { } back) // as it was
                {
                    (Nooks[back.Key], Nooks[back.To]) = (Nooks[back.To], Nooks[back.Key]);
                    Keys[back.Key] = (Nooks[back.Key].Front, Keys[back.Key].Color);
                    moved = null;
                }
            }
            return false;
        }

        /// <summary>
        /// The bookcase of the riddle while it stands there.
        /// </summary>
        public Block? Secret { get; private set; }

        /// <summary>
        /// The way is free.
        /// </summary>
        public void OpenSecret() => Secret = null;

        /// <summary>
        /// Loose boards in the attic: whoever steps on one is heard. There is always a way round them.
        /// </summary>
        public List<Spot> Creaks { get; } = new();
        public const double CreakReach = 0.34;

        public void PutCreaks(Random random)
        {
            foreach (int number in Enumerable.Range(0, Corridors.Count).OrderBy(_ => random.Next()).Take(Corridors.Count * 2 / 3))
            {
                var (line, half) = (Corridors[number].Line, Corridors[number].Half);
                int i = random.Next(line.Count / 4, line.Count * 3 / 4 + 1);
                if (i < 1 || i >= line.Count - 1)
                    continue;
                var way = line[i + 1] - line[i - 1];
                Spot aside = new Spot(-way.Z, way.X) * (1 / way.Length);
                var at = line[i] + aside * ((random.Next(2) * 2 - 1) * half[i] * 0.4); // on one side, so there is room on the other
                if ((at - Start).Length > 2.5 && (at - Goal).Length > 1.5 && Bare(at.X, at.Z) < -0.3 && !Occupied(at, 1) && Creaks.All(c => (c - at).Length > 2.2))
                    Creaks.Add(at);
            }
        }

        public bool CreaksAt(double x, double z) => Creaks.Any(c => (c - new Spot(x, z)).Length < CreakReach);
    }
}
