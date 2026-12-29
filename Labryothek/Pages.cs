using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The pages of the menu for the story, the achievements and the note of a riddle.
/// </summary>
public partial class Menu
{
    private int chapterShown;

    /// <summary>
    /// The chapter being played, from 0; -1 = none.
    /// </summary>
    public int Chapter { get; private set; } = -1;
    public Chapter? Story => Chapter >= 0 ? Core.Story.Chapters[Chapter] : null;

    /// <summary>
    /// Plays a chapter from now on, or (-1) the mazes of the player's choice again.
    /// </summary>
    public void Tell(int chapter)
    {
        Chapter = chapter;
        options.Told = Story?.Ghosts;
    }

    /// <summary>
    /// How many chapters were finished.
    /// </summary>
    private int Told => int.TryParse(options.Text("story", "chapters"), out int done) ? Math.Clamp(done, 0, Core.Story.Chapters.Length) : 0;

    private void ShowStory()
    {
        Text("Story", 64, Wheat);
        Text("Who carries the golden book out of the house?", 26, Frame);
        Gap(16);
        for (int i = 0; i < Core.Story.Chapters.Length; i++)
        {
            int chapter = i;
            bool open = i <= Told;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 24);
            column.AddChild(row);
            into = row;
            var button = Button(open ? $"{i + 1}   {Tr(Core.Story.Chapters[i].Title)}" : $"{i + 1}   …", () => OpenChapter(chapter));
            (button.Disabled, button.CustomMinimumSize, button.Alignment) = (!open, new Vector2(560, 52), HorizontalAlignment.Left);
            button.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            if (options.Best($"story{i}", Core.Story.Chapters[i].Ghosts) is { } best)
                Text(Time(best), 28, Gold);
            into = column;
        }
        Gap(10);
        Button("Back", Back);
    }

    public void OpenChapter(int chapter)
    {
        chapterShown = chapter;
        Open(Page.Chapter);
    }

    private void ShowChapter()
    {
        var chapter = Core.Story.Chapters[chapterShown];
        var lines = Sheet();
        InkOn(lines, Languages.Say("Chapter {0}", chapterShown + 1), 24, "ink_quiet");
        InkOn(lines, chapter.Title, 56, "ink_title");
        Gap(6);
        Paragraph(lines, chapter.Text, 260);
        if (Together) // the maze is there already
            Buttons(("Begin", () => Continue?.Invoke()), ("Main menu", () => ToMain?.Invoke()));
        else
            Buttons(("Begin", () =>
        {
            Tell(chapterShown);
            Start?.Invoke();
        }), ("Back", root == Page.Victory ? () => ToMain?.Invoke() : () => Open(Page.Story)));
    }

    private void Paragraph(Container where, string text, float high)
    {
        var label = InkOn(where, text, 30, "ink");
        (label.AutowrapMode, label.CustomMinimumSize, label.VerticalAlignment) = (TextServer.AutowrapMode.WordSmart, new Vector2(680, high), VerticalAlignment.Center);
    }

    /// <summary>
    /// A row of buttons below a sheet.
    /// </summary>
    private void Buttons(params (string Text, Action Pressed)[] all)
    {
        into = column;
        Gap(12);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 20);
        column.AddChild(row);
        into = row;
        foreach (var (text, pressed) in all)
            Button(text, pressed).CustomMinimumSize = new Vector2(300, 62);
        into = column;
    }

    /// <summary>
    /// What a finished chapter shows instead of the usual page.
    /// </summary>
    private void ChapterDone(Chapter chapter)
    {
        int done = Chapter;
        bool last = done == Core.Story.Chapters.Length - 1;
        if (Told == done) // a guest may be far ahead of their own story
            options.SetText("story", "chapters", $"{done + 1}");
        var lines = Sheet();
        InkOn(lines, chapter.Ending != null ? "The end" : Languages.Say("Chapter {0}", done + 1), 24, "ink_quiet");
        InkOn(lines, chapter.Title, 56, "ink_title");
        if (chapter.Ending is { } ending)
            Paragraph(lines, ending, 250);
        InkOn(lines, Time(wonIn), 56, "ink");
        InkOn(lines, wonCaught switch { _ when chapter.Ghosts == Haunting.Asleep => "The golden book is yours", 0 => "Never caught", 1 => "Caught once", _ => Languages.Say("Caught {0} times", wonCaught) }, 26, "ink_soft");
        Earned(lines);
        if (last || Guest)
            Buttons(("Main menu", () => ToMain?.Invoke()));
        else
            Buttons(("Next chapter", () =>
            {
                if (Together)
                {
                    SharedChapter = done + 1;
                    Start?.Invoke();
                }
                else
                    OpenChapter(done + 1);
            }), ("Main menu", () => ToMain?.Invoke()));
        if (Guest)
            Text("Your partner chooses the next maze", 24, Skin.Tint("hud_text")).SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
    }

    private void Earned(Container lines)
    {
        foreach (var deed in earned)
            InkOn(lines, Languages.Say("Achievement: {0}", Tr(deed.Title)), 28, "ink_accent");
    }

    // ---- Achievements ----

    private void ShowDeeds()
    {
        Text("Achievements", 50, Wheat);
        var tally = Records.Of(options);
        var facts = new HBoxContainer();
        facts.AddThemeConstantOverride("separation", 40);
        column.AddChild(facts);
        foreach (var (name, value) in new[]
        {
            ("Golden books", $"{tally.Wins}"), ("In the mazes", $"{(int)(tally.Seconds / 3600)}:{(int)(tally.Seconds / 60) % 60:00} h"), ("Walked", $"{tally.Way / 1000:0.0} km"),
            ("Caught", $"{tally.Caught}"), ("Times hidden", $"{tally.Hidden}"), ("Diary pages", $"{tally.Pages} / {Diary.Pages.Length}")
        })
        {
            var fact = new VBoxContainer();
            facts.AddChild(fact);
            into = fact;
            Text(name, 20, Frame);
            Text(value, 30, Wheat).AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        }
        into = column;
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 30);
        grid.AddThemeConstantOverride("v_separation", 0);
        column.AddChild(grid);
        foreach (var deed in Deeds.All)
        {
            bool has = Records.Has(options, deed.Id);
            var lines = new VBoxContainer();
            lines.AddThemeConstantOverride("separation", -6);
            grid.AddChild(lines);
            into = lines;
            Text(deed.Title, 24, has ? Gold : Frame with { A = 0.7f });
            var says = Text(deed.Text, 17, has ? Wheat : Frame with { A = 0.7f });
            float least = Math.Max(475, Finger * 7.2f), most = (Size.X - 230) * (grid.GetChildCount() % 2 == 1 ? 0.58f : 0.42f); // larger print needs more room; the long ones are on the left
            lines.CustomMinimumSize = new Vector2(Mathf.Clamp(says.GetMinimumSize().X, least, Math.Max(least, most)), 0);
            says.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        }
        into = column;
        Button("Back", Back);
    }

    // ---- The note of a riddle ----

    private Sign[] noted = Array.Empty<Sign>();

    public void OpenNote(Sign[] order)
    {
        noted = order;
        root = Page.Note;
        Open(Page.Note);
    }

    private void ShowNote()
    {
        var lines = Sheet();
        InkOn(lines, "Torn from a notebook", 24, "ink_quiet");
        Gap(10);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 50);
        lines.AddChild(row);
        foreach (var sign in noted)
            row.AddChild(new TextureRect { Texture = Main.SignPicture(sign), CustomMinimumSize = new Vector2(130, 130), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, SelfModulate = Skin.Tint("ink_soft") });
        string Name(Sign sign) => Tr(sign switch { Sign.Sun => "the sun", Sign.Moon => "the moon", _ => "the star" });
        Paragraph(lines, Languages.Say("First {0}, then {1}, and {2} last. Pull them in this order, or the house will hear you.", Name(noted[0]), Name(noted[1]), Name(noted[2])), 160);
        Buttons(("Continue", () => Continue?.Invoke()));
    }
}

/// <summary>
/// What the player has done, next to the best times.
/// </summary>
public static class Records
{
    private const string Counts = "stats", Earned = "deeds";

    private static double Number(Options options, string name) => double.TryParse(options.Text(Counts, name), System.Globalization.CultureInfo.InvariantCulture, out double value) && value is >= 0 and < 1e12 ? value : 0; // the file may be edited by hand

    private static void Add(Options options, string name, double more)
    {
        if (more > 0)
            options.SetText(Counts, name, (Number(options, name) + more).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture));
    }

    public static Tally Of(Options options) => new((int)Number(options, "wins"), Number(options, "seconds"), Number(options, "way"), (int)Number(options, "caught"), (int)Number(options, "hidden"), Diary.Found(options));

    public static void Count(Options options, bool won, double seconds, double way, int caught, int hidden)
    {
        Add(options, "wins", won ? 1 : 0);
        Add(options, "seconds", seconds);
        Add(options, "way", way);
        Add(options, "caught", caught);
        Add(options, "hidden", hidden);
    }

    public static bool Has(Options options, string deed) => options.Text(Earned, deed) != null;

    public static void Keep(Options options, string deed) => options.SetText(Earned, deed, "1");
}

public partial class Main
{
    private Run run = new();
    private double wayGone; // in this maze, since it was counted
    private int timesHidden;
    private (double Seconds, int Caught) countedBefore; // of this maze

    /// <summary>
    /// Adds what was done in this maze since the last time to the statistics, whether it was finished or left.
    /// </summary>
    private void CountRun(bool won)
    {
        if (!backdrop && !learning && !menu.Testing && !autopilot)
            Records.Count(options, won, played - countedBefore.Seconds, wayGone, caught - countedBefore.Caught, timesHidden);
        (wayGone, timesHidden, countedBefore) = (0, 0, (played, caught));
    }

    /// <summary>
    /// The maze is finished: what was achieved with it for the first time.
    /// </summary>
    private List<Deed> Earn()
    {
        CountRun(won: true);
        counted = true;
        run = run with { Relit = run.Relit || !BurnsDown, Seconds = played, Caught = caught, TorchOut = fuel <= 0, Together = Together, StoryDone = menu.Chapter == Story.LightsOut, LastStar = menu.Chapter == Story.Chapters.Length - 1 };
        var earned = Deeds.New(run, Records.Of(options), id => Records.Has(options, id));
        foreach (var deed in earned)
            Records.Keep(options, deed.Id);
        return earned;
    }

    private bool counted;
}
