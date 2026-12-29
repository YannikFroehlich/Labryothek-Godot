using System.Text.Json;
using System.Text.Json.Serialization;

namespace Labryothek.Core
{
    /// <summary>
    /// A maze that was left in the middle, to go on with later. The maze itself is made anew from its code or its drawing; only what the player has changed in it is written down.
    /// </summary>
    public sealed record KeptRun
    {
        public string? Code { get; init; }    // of a generated maze
        public string? Drawing { get; init; } // of one from the level builder: the file may be changed meanwhile
        public string? File { get; init; }    // where that one was, for its best time
        public int Own { get; init; }         // the option: which kind of maze was chosen
        public int Chapter { get; init; } = -1;
        public string? Record { get; init; }  // the best time of a daily maze or one by code
        public Run Run { get; init; } = new();

        public Spot At { get; init; }
        public double Yaw { get; init; }
        public double Pitch { get; init; }
        public double Fuel { get; init; }

        public IReadOnlyList<KeyColor> Keys { get; init; } = Array.Empty<KeyColor>();
        public IReadOnlyList<int> Doors { get; init; } = Array.Empty<int>();   // the open ones
        public IReadOnlyList<int> Shelves { get; init; } = Array.Empty<int>(); // the corridors they close
        public int Pulled { get; init; }      // books of the riddle
        public bool Homewards { get; init; }
        public IReadOnlyList<Spot> Lighters { get; init; } = Array.Empty<Spot>();
        public Spot? Page { get; init; }      // of the diary; null = found

        private static readonly JsonSerializerOptions Look = new() { IgnoreReadOnlyProperties = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

        public string ToJson() => JsonSerializer.Serialize(this, Look);

        /// <returns>Null if there is nothing to go on with: it is damaged, or its code comes from a version that made other mazes.</returns>
        public static KeptRun? Read(string? json)
        {
            try
            {
                return json != null && JsonSerializer.Deserialize<KeptRun>(json, Look) is { Run: not null, Keys: not null, Doors: not null, Shelves: not null, Lighters: not null } kept
                    && (kept.Maze != null || kept.Drawing != null && Draft.Read(kept.Drawing) != null) && kept.Chapter >= -1 && kept.Chapter < Story.Chapters.Length
                    && Enum.IsDefined(kept.Run.Ghosts) && Enum.IsDefined(kept.Run.Realm) && kept.Run.Difficulty is >= 0 and <= 2 ? kept : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        [JsonIgnore]
        public MapCode? Maze => Code != null ? MapCode.Read(Code, out _) : null;

        /// <summary>
        /// Opens, pulls and moves in a new plan of the same maze what was open, pulled and moved when it was left.
        /// </summary>
        public void ApplyTo(Plan plan)
        {
            foreach (int door in Doors.Where(d => d >= 0 && d < plan.Doors.Count && Keys.Contains(plan.Doors[d].Color!.Value)))
                plan.Doors[door].Open = true;
            for (int i = 0; i < Pulled && plan.Riddle is { Solved: false } riddle; i++)
                riddle.Pull(riddle.Books[i].Sign);
            if (plan.Riddle is { Solved: true })
                plan.OpenSecret();
            plan.StandShelves(Shelves);
            plan.Homewards = Homewards;
        }
    }
}
