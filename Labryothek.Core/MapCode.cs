namespace Labryothek.Core
{
    /// <summary>
    /// A generated maze in eight letters: whoever types them in gets the same one. Says which seed, difficulty and kind it was made with.
    /// </summary>
    /// <param name="High">In the observatory. It came later than the other parts of the house, whose codes stay as they were.</param>
    public readonly record struct MapCode(bool Tower, int Difficulty, int Seed, bool High = false)
    {
        /// <summary>
        /// Count up (0 to 7) whenever the generators make something else of the same seed; <c>MapCodeTests</c> notices it.
        /// </summary>
        public const int Version = 3;

        public const int Seeds = 1 << 28;
        private const int Above = 8; // added to the version in codes of the observatory

        private const string Letters = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // none that look alike

        public static MapCode New(bool tower, int difficulty, Random random, Realm realm = Realm.Library) => realm == Realm.Observatory && !tower ? new(false, difficulty, random.Next(Seeds), High: true) : new(tower, difficulty, random.Next(Seeds / 3) * 3 + (int)realm % 3);

        /// <summary>
        /// Which part of the house it lies in; towers belong to the library.
        /// </summary>
        public Realm Realm => Tower ? Realm.Library : High ? Realm.Observatory : (Realm)(Seed % 3);

        /// <summary>
        /// The maze of a day, the same one for everybody.
        /// </summary>
        public static MapCode Daily(DateOnly day, int difficulty)
        {
            ulong mixed = Mix((ulong)(day.DayNumber * 4 + difficulty));
            return new(false, difficulty, (int)(mixed % Seeds), High: mixed >> 62 == 0); // every fourth one
        }

        private static ulong Mix(ulong value) // splitmix64: neighbouring days have nothing in common
        {
            value += 0x9E3779B97F4A7C15;
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
            return value ^ (value >> 31);
        }

        public override string ToString()
        {
            ulong all = ((ulong)(Version + (High ? Above : 0)) << 31) | ((ulong)(Difficulty * 2 + (Tower ? 1 : 0)) << 28) | (uint)Seed;
            all = (all << 5) | (Mix(all) % 32); // finds typing errors
            string text = string.Concat(Enumerable.Range(0, 8).Select(i => Letters[(int)(all >> (35 - 5 * i)) & 31]));
            return $"{text[..4]}-{text[4..]}";
        }

        /// <param name="problem">Why there is no maze, "" if there is one.</param>
        public static MapCode? Read(string text, out string problem)
        {
            problem = "This is not a map code";
            ulong all = 0;
            int count = 0;
            foreach (char typed in text.ToUpperInvariant().Where(c => c != '-' && !char.IsWhiteSpace(c)))
            {
                int value = Letters.IndexOf(typed switch { 'O' => '0', 'I' or 'L' => '1', _ => typed });
                if (value < 0 || ++count > 8)
                    return null;
                all = (all << 5) | (uint)value;
            }
            int kind = (int)(all >> 33) & 7, version = (int)(all >> 36);
            bool high = version >= Above, tower = kind % 2 == 1;
            if (count != 8 || Mix(all >> 5) % 32 != all % 32 || kind > 5 || high && tower)
                return null;
            if (version % Above != Version)
            {
                problem = "This code comes from another version of the game";
                return null;
            }
            problem = "";
            return new MapCode(tower, kind / 2, (int)((all >> 5) % Seeds), high);
        }
    }
}
