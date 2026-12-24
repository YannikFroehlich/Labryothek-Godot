using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// A book out of a shelf or from the floor, carried in the left hand and thrown: the ghost goes to look where it hits.
/// </summary>
public partial class Main
{
    private const float ThrowSpeed = 6.5f, ThrowSeconds = 0.55f, LetsGo = 0.24f, TakeSeconds = 0.3f;

    private float throwing = -1; // seconds since the arm went back; -1 = does not throw
    private float carried;       // seconds the book has been in the hand
    private Transform3D bookFrom; // where it lay or stood

    /// <summary>
    /// The left hand is free for a book.
    /// </summary>
    private bool HandFree => !game.PlayerHidden && !Busy && relight < 0;

    private Decor.Reachable? BookAhead() => maze.Decor.Carries || !HandFree ? null
        : maze.Decor.BookNear(camera.Position, -camera.Basis.Z, InSight);

    private void TakeBook(Decor.Reachable book)
    {
        bookFrom = maze.Decor.Take(book);
        (carried, throwing) = (0, -1);
        effects.Play("book_slide");
    }

    private void ThrowBook()
    {
        if (maze.Decor.Carries && HandFree && throwing < 0 && caughtTime < 0 && carried > TakeSeconds)
            throwing = 0;
    }

    /// <summary>
    /// Every frame: the hand brings the book along, or swings back and lets it go.
    /// </summary>
    private void CarryBook(float dt)
    {
        var decor = maze.Decor;
        if (caughtTime >= 0 && decor.Carries) // lets it fall
            decor.Throw(camera.Position + Vector3.Down * 0.2f, Vector3.Zero, BookFlies);
        if (!decor.Carries && throwing < 0)
            return;
        if (!HandFree) // under the arm
        {
            throwing = -1;
            decor.Carry(null);
            return;
        }
        carried += dt;
        float back = 0, ahead = 0;
        if (throwing >= 0)
        {
            throwing += dt;
            back = Mathf.SmoothStep(0, 0.16f, throwing) * (1 - Mathf.SmoothStep(0.16f, LetsGo, throwing));
            ahead = Mathf.SmoothStep(0.16f, LetsGo + 0.04f, throwing) * (1 - Mathf.SmoothStep(LetsGo + 0.08f, ThrowSeconds, throwing));
        }
        var turn = new Basis(Vector3.Up, -yaw) * new Basis(Vector3.Right, pitch * 0.6f);
        var hand = camera.Position + turn * (new Vector3(-0.2f, -0.2f + 0.006f * Mathf.Cos(2 * swingPhase) * bob, -0.32f) + new Vector3(0, 0.2f, 0.16f) * back + new Vector3(0.1f, 0.12f, -0.14f) * ahead);
        float there = Mathf.SmoothStep(0, TakeSeconds, carried);
        grab = (bookFrom.Origin.Lerp(hand, decor.Carries ? there : 1), decor.Carries ? Mathf.SmoothStep(0, 0.12f, carried) : Math.Min(grab.Much, ahead));
        if (decor.Carries)
        {
            // Upright, its cover towards the eyes, the fingers around the spine
            var held = turn * new Basis(Vector3.Up, 1.15f) * new Basis(Vector3.Right, -0.25f - 0.9f * back + 0.5f * ahead);
            decor.Carry(new Transform3D(new Basis(bookFrom.Basis.GetRotationQuaternion().Slerp(held.GetRotationQuaternion(), there)), grab.At + turn * new Vector3(0.012f, 0.05f, -0.02f) * there), Mathf.Lerp(1, 0.6f, there));
        }
        if (decor.Carries && throwing >= LetsGo)
        {
            var from = BookFlies(hand) ? hand : camera.Position;
            // At what is in the middle of the view, a little upwards against the fall
            decor.Throw(from, (-camera.Basis.Z + Vector3.Up * 0.18f).Normalized() * ThrowSpeed, BookFlies);
            Rumble(0.15f, 0.1f);
        }
        if (throwing > ThrowSeconds)
            throwing = -1;
    }

    /// <summary>
    /// Whether there is air at this place.
    /// </summary>
    /// <remarks>ponytail: a cell with furniture is solid up to the ceiling; its real shape if somebody wants to throw over tables.</remarks>
    private bool BookFlies(Vector3 at) => plan != null ? plan.Distance(at.X, at.Z, b => b.Low && at.Y > 0.55f) < 0 && at.Y > -0.05f && at.Y < (plan.RoomAt(at.X, at.Z)?.Tall == true ? 2 : 1) * Cell.LevelHeight - 0.05f : cells.TryGetValue(((int)at.X, (int)at.Z), out var cell) && game.IsPassable(cell)
        && at.Y > cell.FloorAt(at.X, at.Z) - 0.05 && at.Y < game.TopOf(cell) * Cell.LevelHeight - 0.05f
        && !(maze.Wardrobes.TryGetValue((cell.X, cell.Y), out var wardrobe) && wardrobe.Area.HasPoint(new Vector2(at.X, at.Z)));
}
