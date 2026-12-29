namespace Labryothek.Core
{
    /// <summary>
    /// Which part of the house a maze lies in. The plan is the same kind everywhere; what it looks like and how far one is heard differs.
    /// </summary>
    public enum Realm { Library, Cellar, Attic, Observatory }

    public static class Realms
    {
        public const double CreakNoise = 8;

        /// <summary>
        /// How much farther steps are heard: the cellar is flooded.
        /// </summary>
        public static double Steps(this Realm realm) => realm == Realm.Cellar ? 1.4 : 1;

        /// <summary>
        /// What a generated maze gets after its plan: loose boards in the attic, a riddle in the larger ones. With a chance of its own, always the same for the same seed.
        /// </summary>
        public static void Dress(this Plan plan, MapCode code)
        {
            var random = new Random(code.Seed ^ 0x5EC2E7);
            if (code is { Tower: false, Difficulty: > 0 })
                plan.PutRiddle(random);
            if (code.Realm == Realm.Attic)
                plan.PutCreaks(random);
        }
    }
}
