using System.Text.Json;
using System.Text.Json.Serialization;

namespace Labryothek.Core
{
    /// <summary>
    /// A room, or without a shape a crossing where corridors meet.
    /// </summary>
    public sealed class DraftNode
    {
        public double X { get; set; }
        public double Z { get; set; }
        public RoomShape? Shape { get; set; }
        public double Wide { get; set; }
        public double Deep { get; set; }
        public double Turn { get; set; }
        public bool Tall { get; set; }
        public KeyColor? Key { get; set; }

        [JsonIgnore] public Spot At => new(X, Z);
        [JsonIgnore] public Room? Room => Shape is { } shape ? new(shape, At, Wide, shape == RoomShape.Round ? Wide : Deep, Turn, Tall) : null;

        /// <summary>
        /// How far a place is from it; negative inside.
        /// </summary>
        public double Distance(Spot at) => Room?.Distance(at) ?? (at - At).Length - 0.8;
    }

    /// <summary>
    /// A straight corridor between two nodes, with a door if it has a colour.
    /// </summary>
    public sealed class DraftWay
    {
        public int From { get; set; }
        public int To { get; set; }
        public double Half { get; set; } = 0.75;
        public KeyColor? Door { get; set; }
    }

    /// <summary>
    /// A ground plan as it is drawn in the level builder. <see cref="Build"/> makes a maze of it: wardrobes, furniture and what lies in the bookcases come by themselves.
    /// </summary>
    public sealed class Draft
    {
        public const double Least = 20, Most = 48, Rim = 2, LeastRoom = 1.4, MostRoom = 7;

        public double Size { get; set; } = 30;
        public Realm Realm { get; set; }
        public List<DraftNode> Nodes { get; set; } = new();
        public List<DraftWay> Ways { get; set; } = new();
        public int Start { get; set; } = -1;
        public int Goal { get; set; } = -1;

        private static readonly JsonSerializerOptions Look = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

        public string ToJson() => JsonSerializer.Serialize(this, Look);

        /// <returns>Null if this is no such file.</returns>
        public static Draft? Read(string json)
        {
            try
            {
                if (!json.TrimStart('\uFEFF', ' ', '\r', '\n', '\t').StartsWith('{') || JsonSerializer.Deserialize<Draft>(json, Look) is not { Nodes: not null, Ways: not null } draft)
                    return null;
                // Files may be edited by hand or come from somebody else
                bool Sound(double value, double least, double most) => double.IsFinite(value) && value >= least && value <= most;
                bool Known(int node) => node >= 0 && node < draft.Nodes.Count;
                return Sound(draft.Size, Least, Most) && Enum.IsDefined(draft.Realm) && draft.Nodes.Count <= 200 && draft.Ways.Count <= 400 && (draft.Start == -1 || Known(draft.Start)) && (draft.Goal == -1 || Known(draft.Goal))
                    && draft.Nodes.All(n => n != null && Sound(n.X, 0, draft.Size) && Sound(n.Z, 0, draft.Size) && double.IsFinite(n.Turn) && (n.Key is not { } key || Enum.IsDefined(key))
                        && (n.Shape is not { } shape || Enum.IsDefined(shape) && Sound(n.Wide, 1, MostRoom) && Sound(n.Deep, 1, MostRoom)))
                    && draft.Ways.All(w => w != null && Known(w.From) && Known(w.To) && w.From != w.To && Sound(w.Half, 0.6, 1.3) && (w.Door is not { } door || Enum.IsDefined(door))) ? draft : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// The node at a place, crossings before the rooms around them; -1 = none.
        /// </summary>
        public int NodeAt(Spot at) => Enumerable.Range(0, Nodes.Count).Where(i => Nodes[i].Distance(at) < 0).OrderBy(i => Nodes[i].Shape != null).ThenBy(i => (Nodes[i].At - at).Length).FirstOrDefault(-1);

        /// <summary>
        /// The corridor at a place, -1 = none.
        /// </summary>
        public int WayAt(Spot at) => Enumerable.Range(0, Ways.Count).Where(i => Away(Ways[i], at) < Ways[i].Half).OrderBy(i => Away(Ways[i], at)).FirstOrDefault(-1);

        private double Away(DraftWay way, Spot at)
        {
            Spot a = Nodes[way.From].At, b = Nodes[way.To].At;
            return (at - a - (b - a) * Plan.Along(a, b, at)).Length;
        }

        /// <summary>
        /// A crossing at this place; in the middle of a corridor it divides that one.
        /// </summary>
        public int AddCrossing(Spot at)
        {
            int divided = WayAt(at);
            if (divided >= 0)
            {
                Spot a = Nodes[Ways[divided].From].At, b = Nodes[Ways[divided].To].At;
                at = a + (b - a) * Plan.Along(a, b, at);
            }
            Nodes.Add(new DraftNode { X = at.X, Z = at.Z });
            if (divided >= 0)
                Divide(divided, Nodes.Count - 1);
            return Nodes.Count - 1;
        }

        private void Divide(int way, int node)
        {
            var old = Ways[way];
            Ways.Add(new DraftWay { From = node, To = old.To, Half = old.Half });
            old.To = node;
        }

        /// <summary>
        /// A corridor between two nodes. Where it meets others on its way there are crossings then.
        /// </summary>
        public void AddWay(int from, int to, double half = 0.75)
        {
            if (from == to || Ways.Any(w => (w.From, w.To) == (from, to) || (w.From, w.To) == (to, from)))
                return;
            Spot a = Nodes[from].At, b = Nodes[to].At, along = b - a;
            var met = new List<(double Part, int Node)>();
            for (int i = 0; i < Nodes.Count; i++) // crossings that lie on it
                if (i != from && i != to && Nodes[i].Shape == null && Plan.Along(a, b, Nodes[i].At) is > 0 and < 1 and var part && (a + along * part - Nodes[i].At).Length < 0.5)
                    met.Add((part, i));
            foreach (var way in Ways.ToList())
            {
                Spot c = Nodes[way.From].At, other = Nodes[way.To].At - c;
                double cross = along.Cross(other);
                if (Math.Abs(cross) < 1e-9)
                    continue;
                double mine = (c - a).Cross(other) / cross, theirs = (c - a).Cross(along) / cross;
                if (mine is <= 0.001 or >= 0.999 || theirs is <= 0.001 or >= 0.999 || met.Any(m => way.From == m.Node || way.To == m.Node))
                    continue;
                var at = a + along * mine;
                Nodes.Add(new DraftNode { X = at.X, Z = at.Z });
                Divide(Ways.IndexOf(way), Nodes.Count - 1);
                met.Add((mine, Nodes.Count - 1));
            }
            int last = from;
            foreach (int node in met.OrderBy(m => m.Part).Select(m => m.Node).Append(to))
            {
                if (!Ways.Any(w => (w.From, w.To) == (last, node) || (w.From, w.To) == (node, last)))
                    Ways.Add(new DraftWay { From = last, To = node, Half = half });
                last = node;
            }
        }

        /// <summary>
        /// Takes a node away, with all corridors that lead to it.
        /// </summary>
        public void RemoveNode(int node)
        {
            Nodes.RemoveAt(node);
            Ways.RemoveAll(w => w.From == node || w.To == node);
            int Now(int old) => old == node ? -1 : old > node ? old - 1 : old;
            foreach (var way in Ways)
                (way.From, way.To) = (Now(way.From), Now(way.To));
            (Start, Goal) = (Now(Start), Now(Goal));
        }

        /// <summary>
        /// A generated maze to build on.
        /// </summary>
        public static Draft From(Plan plan)
        {
            var draft = new Draft { Size = Math.Max(plan.Wide, plan.Deep) };
            int Near(Spot at) => Enumerable.Range(0, plan.Places).MinBy(p => (plan.Place(p) - at).Length);
            draft.Nodes.AddRange(plan.Rooms.Select(r => new DraftNode { X = r.Middle.X, Z = r.Middle.Z, Shape = r.Shape, Wide = Math.Clamp(r.Wide, 1, MostRoom), Deep = Math.Clamp(r.Deep, 1, MostRoom), Turn = r.Turn, Tall = r.Tall }));
            draft.Nodes.AddRange(plan.Crossings.Select(c => new DraftNode { X = c.X, Z = c.Z }));
            // ponytail: arcs become straight; draw them as short pieces if somebody misses the round ones
            draft.Ways.AddRange(plan.Corridors.Select((c, i) => new DraftWay { From = c.From, To = c.To, Half = Math.Clamp(c.Half[c.Half.Count / 2], 0.6, 1.3), Door = plan.Doors.FirstOrDefault(d => plan.Across(i)?.At == d.At)?.Color }).Where(w => w.From != w.To));
            foreach (var (at, color) in plan.Keys)
                draft.Nodes[Near(at)].Key = color;
            (draft.Start, draft.Goal) = (Near(plan.Start), Near(plan.Goal));
            return draft;
        }

        /// <param name="problem">Why there is no maze, "" if there is one.</param>
        public Plan? Build(out string problem)
        {
            string message = Problem();
            problem = message;
            if (message != "")
                return null;
            var order = Enumerable.Range(0, Nodes.Count).Where(i => Nodes[i].Shape != null).Concat(Enumerable.Range(0, Nodes.Count).Where(i => Nodes[i].Shape == null)).ToList(); // a plan has its rooms first
            var number = order.Select((node, i) => (node, i)).ToDictionary(n => n.node, n => n.i);
            var corridors = Ways.Select(w =>
            {
                Spot a = Nodes[w.From].At, b = Nodes[w.To].At;
                int count = Math.Max(2, (int)((b - a).Length / 0.4));
                return new Corridor(number[w.From], number[w.To], Enumerable.Range(0, count + 1).Select(i => a + (b - a) * ((double)i / count)).ToList(), Enumerable.Repeat(w.Half, count + 1).ToList());
            }).ToList();
            var plan = new Plan("own", Size, Size, order.Where(i => Nodes[i].Shape != null).Select(i => Nodes[i].Room!).ToList(), order.Where(i => Nodes[i].Shape == null).Select(i => Nodes[i].At).ToList(), corridors, Nodes[Start].At, Nodes[Goal].At);
            var random = new Random(Nodes.Count * 1000 + Ways.Count); // the same every time
            for (int i = 0; i < Ways.Count; i++)
                if (Ways[i].Door is { } color)
                {
                    if (plan.Across(i) is not { } spot)
                        return Fail("A door does not fit into its corridor: make it longer or narrower", out problem);
                    plan.Doors.Add(new Block { At = spot.At, Turn = spot.Turn, Wide = spot.Wide, Deep = spot.Deep, Color = color });
                }
            plan.Keys.AddRange(Nodes.Where(n => n.Key != null).Select(n => (n.At, n.Key!.Value)));
            if (!plan.FurnishDrawn(random))
                return Fail("There is no wall near a key where it could lie", out problem);
            if (!plan.CanBeFinished())
                return Fail("The golden book cannot be reached", out problem);
            if (Realm == Realm.Attic)
                plan.PutCreaks(random);
            return plan;

            static Plan? Fail(string message, out string problem)
            {
                problem = message;
                return null;
            }
        }

        /// <summary>
        /// What is missing at first sight.
        /// </summary>
        private string Problem()
        {
            string message = "";
            if (Start < 0)
                message = "The start is missing";
            else if (Goal < 0)
                message = "The golden book is missing";
            else if (Start == Goal || (Nodes[Start].At - Nodes[Goal].At).Length < 3)
                message = "The golden book is too close to the start";
            else if (Nodes.Any(n => n.X < Rim || n.Z < Rim || n.X > Size - Rim || n.Z > Size - Rim || n.Room is { } room && Enumerable.Range(0, 32).Select(i => i * Math.PI / 16).Any(a => // no room sticks out
                room.Middle + new Spot(Math.Cos(a), Math.Sin(a)) * room.Reach is var p && room.Distance(new(Math.Clamp(p.X, 0.8, Size - 0.8), Math.Clamp(p.Z, 0.8, Size - 0.8))) < 0 && (p.X < 0.8 || p.Z < 0.8 || p.X > Size - 0.8 || p.Z > Size - 0.8))))
                message = "Something is too close to the edge";
            else if (Ways.Any(w => w.Door is { } door && Nodes.All(n => n.Key != door)))
                message = "A door has no key";
            return message;
        }
    }

    public sealed partial class Plan
    {
        /// <summary>
        /// Everything that comes by itself in a maze somebody drew.
        /// </summary>
        /// <returns>False if a key finds no place.</returns>
        internal bool FurnishDrawn(Random random)
        {
            PutWardrobes(random);
            PutShelves(random);
            if (!PutNooks(random))
                return false;
            PutThings(random);
            return true;
        }

        internal bool CanBeFinished()
        {
            var held = new HashSet<KeyColor>();
            for (var at = Start; ;)
            {
                var way = WayOn(at, held.Contains);
                if (way.Count == 0)
                    return false;
                at = way[^1];
                if ((at - Goal).Length < 0.7)
                    return true;
                if (!held.Add(Keys.MinBy(k => (k.At - at).Length).Color))
                    return false;
            }
        }
    }
}
