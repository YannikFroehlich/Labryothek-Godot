namespace Labryothek.Core
{
    /// <summary>
    /// How one maze went.
    /// </summary>
    public sealed record Run
    {
        public bool Tower { get; init; }
        public int Difficulty { get; init; }
        public Haunting Ghosts { get; init; }
        public Realm Realm { get; init; }
        public double Seconds { get; init; }
        public int Caught { get; init; }
        public bool Seen { get; init; }     // a ghost was after the player
        public bool Hinted { get; init; }
        public bool Sprinted { get; init; }
        public bool Relit { get; init; }    // lit the torch again
        public bool TorchOut { get; init; } // at the end
        public bool Riddle { get; init; }   // solved one
        public bool Daily { get; init; }
        public bool Together { get; init; }
        public bool StoryDone { get; init; }
        public bool LastStar { get; init; } // and what came after it
        public bool Outstared { get; init; } // looked at Balthasar until his spring was at an end
    }

    /// <param name="Id">What it is saved under: never change it.</param>
    public sealed record Deed(string Id, string Title, string Text, Func<Run, Tally, bool> Done);

    /// <summary>
    /// What adds up over all mazes.
    /// </summary>
    public sealed record Tally(int Wins, double Seconds, double Way, int Caught, int Hidden, int Pages);

    public static class Deeds
    {
        private const int AllPages = 12;

        public static readonly Deed[] All =
        {
            new("first", "Out of the dark", "Find the golden book", (_, _) => true),
            new("ten", "Regular reader", "Find the golden book ten times", (_, t) => t.Wins >= 10),
            new("hard", "Lost for words", "Finish a hard maze", (r, _) => r is { Difficulty: 2, Tower: false }),
            new("tower", "Top shelf", "Finish a tower", (r, _) => r.Tower),
            new("unseen", "Never there", "Finish a medium or hard maze without a ghost ever hunting you", (r, _) => r is { Seen: false, Difficulty: > 0, Ghosts: not Haunting.Asleep }),
            new("dark", "By heart", "Arrive with your torch burnt out", (r, _) => r.TorchOut),
            new("onetorch", "One torch is enough", "Finish a medium or hard maze without lighting the torch again", (r, _) => r is { Relit: false, TorchOut: false, Difficulty: > 0 }),
            new("nohint", "I know the way", "Finish a hard maze without the hint", (r, _) => r is { Hinted: false, Difficulty: 2 }),
            new("walk", "No running in the library", "Finish a maze with a ghost without running", (r, _) => r is { Sprinted: false, Ghosts: not Haunting.Asleep }),
            new("fast", "Speed reader", "Finish a medium maze in under three minutes", (r, _) => r is { Difficulty: 1, Tower: false, Seconds: < 180 }),
            new("riddle", "Sun, moon and star", "Open a secret way", (r, _) => r.Riddle),
            new("cellar", "Wet feet", "Finish a maze in the flooded cellar", (r, _) => r.Realm == Realm.Cellar),
            new("attic", "Light steps", "Finish a maze in the attic", (r, _) => r.Realm == Realm.Attic),
            new("daily", "Book of the day", "Finish a daily maze", (r, _) => r.Daily),
            new("nightmare", "Wide awake", "Survive the nightmare", (r, _) => r.Ghosts == Haunting.Nightmare),
            new("story", "Put out the light", "Finish the story", (r, _) => r.StoryDone),
            new("diary", "The whole diary", "Find all twelve pages", (_, t) => t.Pages >= AllPages),
            new("together", "Four eyes", "Find the golden book together", (r, _) => r.Together),
            new("observatory", "Under the stars", "Finish a maze in the observatory", (r, _) => r.Realm == Realm.Observatory),
            new("stare", "Staring contest", "Look at Balthasar until his spring runs down, and finish the maze", (r, _) => r.Outstared),
            new("laststar", "Lost count", "Carry Balthasar's book out of the house", (r, _) => r.LastStar)
        };

        /// <summary>
        /// What this run earned that was not earned before.
        /// </summary>
        public static List<Deed> New(Run run, Tally tally, Func<string, bool> has) => All.Where(d => !has(d.Id) && d.Done(run, tally)).ToList();
    }
}
