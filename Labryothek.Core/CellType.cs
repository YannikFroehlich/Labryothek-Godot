namespace Labryothek.Core
{
    public enum CellType
    {
        Wall,
        Path,
        Start,
        End,
        Key,  // picking it up opens every door of its colour
        Door  // blocks the way until the player has the key of its colour
    }

    /// <summary>
    /// Pairs keys with doors. Each colour also has its own shape (key bow and lock plate), so they can be told
    /// apart without seeing colours: gold = circle, blue = square, purple = diamond.
    /// </summary>
    public enum KeyColor
    {
        Gold,
        Blue,
        Purple
    }
}
