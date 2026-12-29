namespace Labryothek.Core
{
    /// <summary>
    /// Which ghosts there are; the numbers are those of the option.
    /// </summary>
    public enum Haunting { Asleep, Ansgar, Tilda, Nightmare, Balthasar }

    /// <summary>
    /// A chapter: always the same maze.
    /// </summary>
    /// <param name="Escape">The golden book has to be carried back to the start.</param>
    /// <param name="Ending">What is told after it: here a story ends.</param>
    public sealed record Chapter(string Title, string Text, MapCode Code, Haunting Ghosts, bool Escape = false, string? Ending = null);

    /// <summary>
    /// The story of Ansgar and Tilda, told by whoever comes for the book, and what came after it: that of Balthasar.
    /// </summary>
    public static class Story
    {
        private static MapCode Maze(int difficulty, Realm realm, int number, bool tower = false) => realm == Realm.Observatory ? new(false, difficulty, number, High: true) : new(tower, difficulty, number * 3 + (int)realm);

        public static readonly Chapter[] Chapters =
        {
            new("The open door", "They say the old library has been locked for a hundred years. Tonight its door stood open. A lamp burned at the end of the hall, and somebody had just turned a page.", Maze(0, Realm.Library, 101), Haunting.Asleep),
            new("The archivist", "Something with four arms has put my book back into its place. It covers its eyes with its small hands. I believe it hopes that I am gone when it looks again.", Maze(0, Realm.Library, 202), Haunting.Ansgar),
            new("Below the water line", "The stairs lead down to where the river came in. The shelves stand in the water up to their first board. A girl laughs down here, and with every splash she stops to listen.", Maze(1, Realm.Cellar, 303), Haunting.Tilda),
            new("Loose boards", "Ansgar wrote that Tilda slept under the roof. Her bed is still made. On the wall she drew a sun, a moon and a star, again and again, never twice in the same order.", Maze(1, Realm.Attic, 406), Haunting.Ansgar),
            new("The tower of pages", "Every floor holds the books of one of his years. They get thinner towards the top. The last one has only one sentence in it: I am sorry, Tilda.", Maze(1, Realm.Library, 505, tower: true), Haunting.Ansgar),
            new("Put out the light", "I know now what he asks for. The golden book has to leave this house. As soon as I lift it, both of them will know. Then I must run, all the way back to the door.", Maze(1, Realm.Library, 606), Haunting.Nightmare, Escape: true,
                Ending: "The door fell shut behind me. In the window under the roof a light went out, then the one beside it. When I opened the golden book in the morning, there were only two names in it. I have put it where nobody will read it."),
            new("The third light", "Weeks later I looked back at the house once more. Both windows are dark. But above them, under the glass of the dome, a third light is burning. It goes out and comes back, as if somebody was closing one eye.", Maze(1, Realm.Observatory, 703), Haunting.Balthasar),
            new("The last star", "Master Balthasar made himself of brass, to have time enough to count all the stars. Whoever looks at him makes him lose count. His numbers fill a golden book, too. Once it is out of the house, he may stop.", Maze(1, Realm.Observatory, 777), Haunting.Balthasar, Escape: true,
                Ending: "On my way down the hill I counted with him, for as long as I could hear the ticking. Then it was quiet. Above the dome a star fell, and nobody wrote it down.")
        };

        /// <summary>
        /// The chapter that ends the story of Ansgar and Tilda.
        /// </summary>
        public static readonly int LightsOut = Array.FindIndex(Chapters, c => c.Ending != null);
    }
}
