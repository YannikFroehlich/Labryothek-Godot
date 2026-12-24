using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The tutorial: a small maze and one thing to do at a time. What to do is all that is written; the next one comes when it is done.
/// </summary>
public partial class Main
{
    private enum Lesson { Look, Walk, Sprint, Light, Way, Key, Door, Hide, Wait, Leave, Sneak, Lean, Book }

    private const float Praise = 0.7f; // seconds what is done still shines

    private bool learning;
    private Lesson lesson;
    private float learnt;       // radians turned, cells walked in this lesson
    private float praise = -1;  // seconds since it was done; -1 = not yet
    private float lessonAge;
    private bool ghostTurnsBack;
    private Vector3 lessonFrom; // x, z, yaw of the last frame
    private readonly KeyCaps lessonCaps = new(30);
    private readonly AudioStreamPlayer chime = new() { Bus = Sounds.Interface, VolumeDb = -14, PitchScale = 1.35f };

    private void Learn()
    {
        NewMaze(learn: true);
        Play();
        black.Color = Colors.Black; // fades
    }

    private void StartLessons()
    {
        lessonCaps.Show();
        if (!learning)
            return;
        var (lx, ly) = Tutorial.Lighter;
        LayInto(lighters[0], maze.Nooks.First(n => ((int)n.Front.X, (int)n.Front.Z) == (lx, ly)));
        lessonFrom = new Vector3(x, z, yaw);
        Begin(Lesson.Look);
    }

    private void Begin(Lesson next)
    {
        (lesson, learnt, praise, lessonAge) = (next, 0, -1, 0);
        if (next == Lesson.Light)
            fuel = Math.Min(fuel, 15);
        else if (next == Lesson.Hide && game.Ghost == null)
        {
            game.Ghost = Ghost.At(game, Tutorial.GhostHome, new Random());
            CreateGhost();
            scare.Play("ghost_whisper");
        }
        else if (next == Lesson.Wait)
        {
            ghostTurnsBack = false;
            game.Ghost?.Hear(Tutorial.GhostLooks.x + 0.5, Tutorial.GhostLooks.y + 0.5, 99);
        }
        if (next != Lesson.Book && Done())
            Begin(next + 1); // nothing to do here any more
    }

    private bool Done() => lesson switch
    {
        Lesson.Look => learnt > 1.2f,
        Lesson.Walk or Lesson.Sprint => learnt > 2,
        Lesson.Light => !BurnsDown || relight < 0 && fuel > BurnSeconds * 0.9f,
        Lesson.Way => hintWay != null || game.HasKey(KeyColor.Gold),
        Lesson.Key => game.HasKey(KeyColor.Gold),
        Lesson.Door => x > Tutorial.BehindDoor,
        Lesson.Hide => game.PlayerHidden,
        Lesson.Wait => game.Ghost == null,
        Lesson.Leave => !game.PlayerHidden && hideTime < 0,
        Lesson.Sneak => learnt > 1.2f,
        Lesson.Lean => Mathf.Abs(lean) > 0.1f,
        _ => false
    };

    private (string[] keys, string text) Task()
    {
        string Of(string action) => Controls.Name(options, action, Controls.UsingPad);
        var none = Array.Empty<string>();
        return lesson switch
        {
            Lesson.Look => (new[] { !Controls.UsingPad ? "Mouse look" : options["swapsticks"] > 0 ? "Left stick" : "Right stick" }, "Look around"),
            Lesson.Walk => Controls.Help(options)[0],
            Lesson.Sprint => (new[] { Of("sprint") }, "Sprint"),
            Lesson.Light => (none, "Your torch is dying. Find the lighter"),
            Lesson.Way => (new[] { Of("hint") }, "Show the way"),
            Lesson.Key => (none, "Follow the light to the key"),
            Lesson.Door => (none, "Go to the golden door"),
            Lesson.Hide => (none, "Something is coming! Hide in the wardrobe"),
            Lesson.Wait => (none, "Quiet! Wait until it is gone"),
            Lesson.Sneak => (new[] { Of("sneak") }, "Sneak, it hears you less"),
            Lesson.Lean => (new[] { Of("lean_left"), Of("lean_right") }, "Look round corners"),
            Lesson.Book => (none, "Find the golden book"),
            _ => (none, "")
        };
    }

    /// <summary>
    /// Every frame while the tutorial is played.
    /// </summary>
    private void Teach(float dt)
    {
        var here = new Vector3(x, z, yaw);
        float walked = new Vector2(here.X - lessonFrom.X, here.Y - lessonFrom.Y).Length(), turned = Mathf.Abs(Mathf.AngleDifference(lessonFrom.Z, yaw));
        lessonFrom = here;
        if (caughtTime >= 0 || wonTime >= 0)
        {
            lessonCaps.Show();
            if (caughtTime >= 0 && lesson > Lesson.Hide)
                Begin(Lesson.Hide); // once more
            return;
        }
        if (walked < 0.5f) // not put back to the start
            learnt += lesson switch { Lesson.Look => turned, Lesson.Walk => walked, Lesson.Sprint when sprinting => walked, Lesson.Sneak when sneaking => walked, _ => 0 };
        if (lesson != Lesson.Light)
            fuel = Math.Max(fuel, WeakSeconds); // it goes out only where that is the lesson
        if (lesson == Lesson.Wait && game.Ghost is { Mood: GhostMood.Wandering } ghost) // has looked around
        {
            if (!ghostTurnsBack)
                ghostTurnsBack = ghost.Hear(Tutorial.GhostLeaves.x + 0.5, Tutorial.GhostLeaves.y + 0.5, 99);
            else
            {
                game.Ghost = null;
                CreateGhost(); // takes the figure away
            }
        }

        lessonAge += dt;
        if (praise < 0 && Done())
        {
            praise = 0;
            chime.Play("key_found");
        }
        if (praise >= 0 && (praise += dt) > Praise)
            Begin(lesson + 1);

        // One thing at a time: what the key does here comes first
        var (keys, text) = Task();
        if (text == "" || prompt.Visible)
            lessonCaps.Show();
        else
            lessonCaps.Show((keys, text));
        float shine = praise < 0 ? 0 : 1 - Mathf.SmoothStep(0.3f, Praise, praise), seen = praise < 0 ? Mathf.SmoothStep(0, 0.35f, lessonAge) : shine;
        lessonCaps.PivotOffset = lessonCaps.Size / 2;
        lessonCaps.Scale = Vector2.One * (1 + 0.1f * (praise < 0 ? 0 : Mathf.Sin(Mathf.Pi * Math.Min(1, praise / 0.3f))));
        lessonCaps.Modulate = (praise >= 0 ? new Color(1.25f, 1.05f, 0.5f) : lesson == Lesson.Hide ? new Color(1, 0.72f, 0.62f) : Colors.White) with { A = seen };
    }

    /// <summary>
    /// The ghost of the tutorial stands and listens until the player is hidden, or comes too close.
    /// </summary>
    private bool GhostWaits(Ghost ghost) => learning && lesson == Lesson.Hide && ghost.Mood is (GhostMood.Wandering or GhostMood.Listening)
        && (game.PlayerHidden || new Vector2((float)ghost.X - x, (float)ghost.Z - z).Length() > 2.5f);
}
