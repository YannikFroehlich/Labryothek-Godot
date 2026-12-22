namespace Labryothek.Core
{
    public class Player
    {
        public int X { get; private set; }
        public int Y { get; private set; }
        public int Direction { get; private set; }

        public Player(int startX, int startY)
        {
            X = startX;
            Y = startY;
            Direction = 0;
        }

        public void TurnLeft() => Direction = (Direction + 3) % 4;
        public void TurnRight() => Direction = (Direction + 1) % 4;

        /// <summary>
        /// Sets the facing direction directly (used by the free 3D movement); any integer is wrapped into 0..3.
        /// </summary>
        public void Face(int direction) => Direction = ((direction % 4) + 4) % 4;

        /// <summary>
        /// Calculates the next position based on the current coordinates and direction.
        /// </summary>
        /// <remarks>The movement is determined by the current direction, where: 0 represents upward
        /// movement (decreasing Y), 1 represents rightward movement (increasing X), 2 represents downward movement
        /// (increasing Y), and 3 represents leftward movement (decreasing X).</remarks>
        /// <returns>A tuple containing the new X and Y coordinates after moving in the current direction.</returns>
        public (int newX, int newY) GetNextPosition()
        {
            int newX = X;
            int newY = Y;

            switch (Direction)
            {
                case 0: newY--; break;
                case 1: newX++; break;
                case 2: newY++; break;
                case 3: newX--; break;
            }

            return (newX, newY);
        }

        /// <summary>
        /// Moves the object to the specified coordinates.
        /// </summary>
        /// <param name="newX">The new X-coordinate to move the object to.</param>
        /// <param name="newY">The new Y-coordinate to move the object to.</param>
        public void MoveTo(int newX, int newY)
        {
            X = newX;
            Y = newY;
        }
    }
}
