using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The main menu, the pause menu and their pages: one column on the left, the library stays visible beside it. Only the victory has the middle.
/// </summary>
public partial class Menu : Control
{
    public enum Page { Main, NewGame, Settings, Pause, Victory, Welcome, Diary, Story, Chapter, Deeds, Note, Together, Scores, Mods }

    public event Action? Start, Again, Continue, ToMain, Build, Quit;

    private static readonly Color Wheat = Skin.Tint("text"), Gold = Skin.Tint("accent"), Frame = Skin.Tint("quiet");
    private static readonly Color OnButton = Skin.Tint("button_text"), GoldOnButton = Skin.Tint("button_accent"), QuietOnButton = Skin.Tint("button_quiet"), Warning = Skin.Tint("warning");
    private static readonly string[] OffOn = { "Off", "On" };
    private static readonly string[] Levels = { "Easy", "Medium", "Hard" };

    /// <summary>
    /// How high everything has to be that a finger shall hit, in units of the menu: 48 dp as Android asks for, less on a phone, which has no room for that. 0 = a PC with a mouse.
    /// </summary>
    private static readonly float Finger = Main.Argument("finger") is { } asked ? float.Parse(asked) : OS.HasFeature("mobile") && DisplayServer.WindowGetSize() is var glass
        ? Math.Min(90, 0.3f * DisplayServer.ScreenGetDpi() / Math.Min(Math.Max(glass.X, glass.Y) / 1600f, Math.Min(glass.X, glass.Y) / 900f)) : 0;
    private static bool Phone => Finger > 80;

    private readonly Options options;
    private readonly ScrollContainer view = new() { FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; // moves only a page that is higher than the screen
    private readonly VBoxContainer column = new() { Alignment = BoxContainer.AlignmentMode.Center, SizeFlagsVertical = SizeFlags.ExpandFill };
    private readonly AudioStreamPlayer sound = new() { VolumeDb = -8, Bus = Sounds.Interface };
    private readonly AudioStreamPlayer sample = new(); // of the volume being set
    private readonly Gradient shadow = new() { Colors = new[] { 0.88f, 0.75f, 0 }.Select(much => Skin.Tint("shade") with { A = much }).ToArray() };
    private Container into; // where new texts and buttons go
    private Page root; // where "Back" ends: the main menu, the pause menu or the victory screen
    private double wonIn;
    private string wonMaze = "";
    private bool canRepeat;
    private double? bestBefore;
    private int wonCaught;
    private List<Core.Deed> earned = new();
    private readonly TextureRect shade;
    private readonly ColorRect glory = new() { MouseFilter = MouseFilterEnum.Ignore };

    /// <summary>
    /// A maze from the level builder is being tried: the way out leads back there.
    /// </summary>
    public bool Testing { get; set; }

    /// <summary>
    /// The chosen maze of the player's own, or null if there is none (any more).
    /// </summary>
    public string? OwnFile
    {
        get => Files().FirstOrDefault(f => f.Name == options.Text("maps", "own")).File;
        private set => options.SetText("maps", "own", Files().FirstOrDefault(f => f.File == value).Name);
    }

    /// <summary>
    /// The player's own mazes and those of their mods, with the names they are remembered by.
    /// </summary>
    private static IEnumerable<(string File, string Name)> Files() => OwnFiles().Select(f => (f, Path.GetFileName(f))).Concat(Mods.Mazes().Select(f => (f, $"{Path.GetFileName(Path.GetDirectoryName(f))}/{Path.GetFileName(f)}")));

    /// <summary>
    /// The code of the generated maze that is there now.
    /// </summary>
    public MapCode? Code { get; set; }

    /// <summary>
    /// The one maze that was asked for, the daily one or by code; null = any.
    /// </summary>
    public MapCode? Fixed => Shared ?? Story?.Code ?? options["own"] switch
    {
        3 => MapCode.Daily(DateOnly.FromDateTime(DateTime.Now), (int)options["difficulty"]),
        4 => MapCode.Read(options.Text("maps", "code") ?? "", out _),
        _ => null
    };

    /// <summary>
    /// The name the best time of <see cref="Fixed"/> is kept under.
    /// </summary>
    public string FixedRecord(int difficulty) => Together ? $"together:{Fixed}" : Chapter >= 0 ? $"story{Chapter}" : options["own"] == 3 ? $"daily{DateTime.Now:yyyyMMdd}-{difficulty}" : $"code:{Fixed}";

    public Page Current { get; private set; }

    public Menu(Options options)
    {
        this.options = options;
        kept = KeptRun.Read(options.Text("run", "kept"));
        into = column;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Theme = Look();
        AddChild(sound);
        AddChild(sample);

        shade = new TextureRect
        {
            Texture = new GradientTexture2D { Gradient = shadow },
            StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore
        };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(shade);
        glory.Material = Skin.Paint(new() { Shader = GD.Load<Shader>("res://glory.gdshader") }, "glory");
        glory.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(glory);

        column.AddThemeConstantOverride("separation", 14);
        AddChild(view);
        view.AddChild(column);
        column.MinimumSizeChanged += Reach;
        CreateSteering();
    }

    /// <summary>
    /// Dark letters cannot be read beside a light shade: it reaches under all of them.
    /// </summary>
    private void Reach()
    {
        if (Size.X == 0 || column.SizeFlagsHorizontal != SizeFlags.ShrinkBegin || Skin.Tint("shade").Luminance < 0.5f)
            return;
        float end = (view.OffsetLeft + column.GetCombinedMinimumSize().X + 20) / Size.X;
        shadow.Offsets = new[] { 0, Mathf.Clamp(end, shadow.Offsets[1], 0.98f), Mathf.Clamp(end + 0.2f, shadow.Offsets[2], 1) };
    }

    public void Open(Page page)
    {
        bool other = !Visible || page != Current;
        string? back = null; // the button to come back to
        if (other)
        {
            Arrive();
            if (!Visible || page is Page.Main or Page.Pause or Page.Victory && page != root)
                left.Clear();
            else if (Held is Button used)
                left[Current] = used.Text;
            left.TryGetValue(page, out back);
        }
        Visible = true;
        Current = page;
        if (page is Page.Main or Page.Pause or Page.Victory)
            root = page;
        foreach (var child in column.GetChildren())
        {
            column.RemoveChild(child);
            child.QueueFree();
        }
        into = column;
        waiting = null;
        bool wide = page is Page.Settings or Page.NewGame or Page.Scores or Page.Deeds or Page.Together or Page.Mods;
        bool victory = page == Page.Victory, middle = victory || page is Page.Diary or Page.Chapter or Page.Note;
        (shade.Visible, glory.Visible) = (!victory, victory);
        view.SetAnchorsPreset(LayoutPreset.FullRect); // a finger can push the page from anywhere
        (view.OffsetLeft, view.OffsetTop, view.OffsetRight, view.OffsetBottom) = (middle ? 0 : 100, Margin, 0, -Math.Max(Margin, covered));
        column.SizeFlagsHorizontal = middle ? SizeFlags.ExpandFill : SizeFlags.ShrinkBegin;
        column.CustomMinimumSize = new Vector2(middle ? 0 : wide ? 980 : page == Page.Welcome ? 760 : 620, 0);
        (view.Scale, view.Modulate, view.ScrollVertical) = (Vector2.One, Colors.White, 0);
        shadow.Offsets = wide ? new[] { 0, 0.6f, 0.85f } : new[] { 0, 0.35f, 0.75f };

        switch (page)
        {
            case Page.Main:
                Text("Labryothek", 96, Wheat);
                bool fell = Mods.Fell;
                Text(fell ? "The game did not end properly last time, so all mods are off" : Kept != null ? LeftOff(Kept) : "Find the golden book in the dark maze", 28, fell ? Wheat : Frame);
                Gap(40);
                if (Kept != null)
                    Pair(("Continue", () => Resume?.Invoke()), ("Play", () => Open(Page.NewGame)));
                else
                    Button("Play", () => Open(Page.NewGame));
                if (Phone)
                    Pair(("Story", () => Open(Page.Story)), ("Together", () => Waiting("")));
                else
                {
                    Button("Story", () => Open(Page.Story));
                    Button("Together", () => Waiting(""));
                }
                if (Finger == 0) // the Level Builder needs a mouse
                    Pair(("Level Builder", () => Build?.Invoke()), ("Mods", OpenMods));
                int found = Diary.Found(options);
                Pair(("Achievements", () => Open(Page.Deeds)), ("Diary", () => OpenDiary(found - 1)));
                column.FindChildren("*", "Button", true, false).Cast<Button>().Last().Disabled = found == 0;
                Pair(("Tutorial", () => Learn?.Invoke()), ("Settings", () => Open(Page.Settings)));
                if (Finger == 0)
                    Button("Quit", () => Quit?.Invoke());
                else
                    Pair(("Mods", OpenMods), ("Quit", () => Quit?.Invoke()));
                break;
            case Page.NewGame:
                Tell(-1);
                NewGame();
                break;
            case Page.Settings:
                Settings();
                return;
            case Page.Welcome:
                Welcome();
                return;
            case Page.Mods:
                ShowMods();
                return;
            case Page.Pause:
                Text("Paused", 64, Wheat);
                Gap(30);
                Button("Continue", () => Continue?.Invoke());
                if (!Guest)
                    Button(Testing || Learning || Fixed != null && (!Together || Chapter >= 0) ? "Start again" : "New maze", () => Start?.Invoke());
                if (!Testing && !Learning)
                    CopyCode();
                Button("Settings", () => Open(Page.Settings));
                Button(Testing ? "Back to editor" : "Main menu", () => ToMain?.Invoke());
                break;
            case Page.Victory:
                Victory();
                break;
            case Page.Diary:
                ShowDiary();
                break;
            case Page.Story:
                ShowStory();
                break;
            case Page.Chapter:
                ShowChapter();
                break;
            case Page.Deeds:
                ShowDeeds();
                break;
            case Page.Note:
                ShowNote();
                break;
            case Page.Scores:
                ShowScores();
                break;
            case Page.Together:
                ShowTogether();
                break;
        }
        Reach();
        if (page != Page.NewGame)
            column.FindChildren("*", "Button", true, false).Cast<Button>().Where(b => b.Visible && !b.Disabled).OrderByDescending(b => b.Text == back).First().GrabFocus(); // arrow keys and Enter work, too
    }

    /// <summary>
    /// For somebody else to play the same maze.
    /// </summary>
    private void CopyCode()
    {
        if (Chapter >= 0 || Together || Code is not { } code)
            return;
        Button copy = null!;
        copy = Button("Copy map code", () =>
        {
            DisplayServer.ClipboardSet(code.ToString());
            copy.Text = "Copied";
        });
    }

    /// <summary>
    /// A page out of the golden book tells how it went, in the light that comes from it.
    /// </summary>
    private void Victory()
    {
        if (Story is { } chapter)
        {
            ChapterDone(chapter);
            return;
        }
        bool best = !Testing && !(bestBefore <= wonIn);
        var lines = Sheet();
        var paper = (ShaderMaterial)lines.GetParent().GetParent().GetChild<ColorRect>(0).Material;
        Label Ink(Container where, string text, int size, string color) => InkOn(where, text, size, color);
        if (Learning)
        {
            Ink(lines, "You are ready!", 90, "ink_title");
            Ink(lines, "The real maze is new every time", 30, "ink_soft");
            into = column;
            Gap(24);
            foreach (var button in new[] { Button("Play", () =>
            {
                ToMain?.Invoke();
                Open(Page.NewGame);
            }), Button("Main menu", () => ToMain?.Invoke()) })
                button.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            return;
        }
        Ink(lines, "Victory!", 110, "ink_title");
        Ink(lines, "The golden book is yours", 28, "ink_soft");
        Gap(8);
        var time = Ink(lines, Time(0), 84, "ink");
        var result = Ink(lines, Testing ? "A test run, without a best time" : bestBefore is not { } old ? "Your first best time!"
            : best ? Languages.Say("New best time!  {0} faster", Time(old - wonIn)) : Languages.Say("Best time {0}  (+{1})", Time(old), Time(wonIn - old)), 30, best ? "ink_accent" : "ink_soft");
        Earned(lines);
        placed = options["own"] == 3 && !Together && !Testing && ScoreServer != "" && ScoreName != "" ? Ink(lines, "One moment …", 28, "ink_accent") : null;
        Gap(14);
        var facts = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        facts.AddThemeConstantOverride("separation", 44);
        lines.AddChild(facts);
        foreach (var (name, value) in new[] { ("Maze", wonMaze), ("Map code", Testing ? "" : $"{Code}"), ("Ghost", options.Ghosts == Core.Haunting.Asleep ? "Asleep" : wonCaught switch { 0 => "Never caught", 1 => "Caught once", _ => Languages.Say("Caught {0} times", wonCaught) }) })
        {
            if (value == "")
                continue;
            var fact = new VBoxContainer();
            facts.AddChild(fact);
            Ink(fact, name, 20, "ink_quiet");
            var says = Ink(fact, value, 28, "ink");
            if (name == "Map code")
                says.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        }
        if (facts.GetCombinedMinimumSize().X - 524 is > 0 and var over) // so wide that the seal would lie on the last one: they move over
            facts.AddChild(new Control { CustomMinimumSize = new Vector2(Math.Clamp(over - 44, 0, 34), 0) });
        into = column;
        Gap(12);
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 20);
        column.AddChild(buttons);
        into = buttons;
        if (Guest)
            Text("Your partner chooses the next maze", 24, Skin.Tint("hud_text"));
        else if (!Testing && (Together || options["own"] != 1))
            Button(Fixed != null && !Together ? "Same maze again" : "Next maze", () => Start?.Invoke());
        if (!Testing)
            CopyCode();
        if (Testing || canRepeat && !Together)
            Button("Same maze again", () => Again?.Invoke());
        Button(Testing ? "Back to editor" : "Main menu", () => ToMain?.Invoke());
        foreach (var button in buttons.GetChildren().OfType<Button>())
            button.CustomMinimumSize = new Vector2(320, 62);
        into = column;

        // The page unfolds, the time counts up, fast at first, then the result appears and the seal is pressed on
        (view.PivotOffset, view.Scale, view.Modulate) = (Size / 2, new Vector2(0.8f, 0.8f), Colors.Transparent);
        result.Modulate = Colors.Transparent;
        var show = lines.CreateTween(); // ends with the page
        show.TweenProperty(view, "scale", Vector2.One, 0.55).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        show.Parallel().TweenProperty(view, "modulate", Colors.White, 0.3);
        show.TweenMethod(Callable.From<double>(t => time.Text = Time(t)), 0.0, wonIn, 1.1).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        show.TweenProperty(result, "modulate", Colors.White, 0.3);
        if (best)
            show.TweenMethod(Callable.From<float>(much => paper.SetShaderParameter("pressed", much)), 0f, 1f, 0.15);
    }

    /// <summary>
    /// A card for each difficulty or for each maze of the player's own, with a picture, then the ghost and the start.
    /// </summary>
    private void NewGame()
    {
        if (!Phone)
            Text("New game", 64, Wheat);
        bool custom = options["own"] == 1, tower = options["own"] == 2, daily = options["own"] == 3, coded = options["own"] == 4;
        Choice("Mazes", "own", new[] { "Normal", "Custom", "Tower", "Daily", "By code" }, () => Open(Page.NewGame));
        Gap(6);
        Container cards = custom ? new GridContainer { Columns = 4 } : new HBoxContainer();
        foreach (string gap in new[] { "separation", "h_separation", "v_separation" })
            cards.AddThemeConstantOverride(gap, 16);
        var scroll = !custom ? null : new ScrollContainer { FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(0, CardHeight) };
        if (scroll != null)
        {
            column.AddChild(scroll);
            scroll.AddChild(cards);
        }
        else
            column.AddChild(cards);
        Button start = null!;
        var group = new ButtonGroup();
        var records = new List<(Label label, string maze)>();
        void Describe()
        {
            foreach (var (label, maze) in records)
            {
                label.Text = maze == "" ? options["ghost"] switch { > 3 => "Balthasar: only moves while nobody looks at him", > 2 => "Ansgar and Tilda at once, few lighters and no hint", > 1 => "Tilda: sees nothing, hears everything", > 0 => "Ansgar: sees and hears you", _ => "" } : options.Best(maze) is { } best ? Time(best) : "No time yet";
                if (label.ClipText) // on a card, where the letters of a mod may be too wide
                    label.AddThemeFontSizeOverride("font_size", Theme.DefaultFont.GetStringSize(Tr(label.Text), fontSize: 26).X > 200 ? 21 : 26);
            }
        }

        Button Card(string name, string line, string line2, Texture2D? picture, string? maze, bool chosen, string problem = "")
        {
            var card = new Button { Name = name, ToggleMode = true, ButtonGroup = group, ButtonPressed = chosen, Disabled = problem != "", CustomMinimumSize = custom ? new Vector2(224, CardHeight - 36) : new Vector2(230, CardHeight) }; // the next row peeps out
            Sounding(card);
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "focus", "disabled" })
            {
                bool taken = state.EndsWith("pressed");
                var look = Large(taken ? "hover" : state, CardHeight);
                if (taken && look is StyleBoxFlat flat) // and not a picture
                {
                    flat.BgColor = Skin.Tint("card"); // darker than a chosen button: small text stands on it
                    flat.SetBorderWidthAll(2 * flat.BorderWidthLeft);
                }
                card.AddThemeStyleboxOverride(state, look);
            }
            var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
            box.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, margin: 14);
            box.AddThemeConstantOverride("separation", 4);
            card.AddChild(box);
            void Line(string text, int size, Color color, Action<Label>? keep = null)
            {
                var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
                label.AddThemeFontSizeOverride("font_size", size);
                label.AddThemeColorOverride("font_color", color);
                box.AddChild(label);
                keep?.Invoke(label);
            }
            Control top = picture != null
                ? new TextureRect { Texture = picture, TextureFilter = TextureFilterEnum.Nearest, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore }
                : new Label { Text = "?", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            top.CustomMinimumSize = custom ? new Vector2(180, Phone ? 86 : picture == null ? 90 : problem != "" ? 120 : 170) : Vector2.One * (CardHeight - 178);
            if (picture == null)
            {
                top.AddThemeFontSizeOverride("font_size", 80);
                top.AddThemeColorOverride("font_color", QuietOnButton);
            }
            box.AddChild(top);
            Line(name, custom ? 30 : 38, OnButton, label => label.AutoTranslateMode = custom ? AutoTranslateModeEnum.Disabled : AutoTranslateModeEnum.Inherit); // own names stay
            if (problem != "")
                Line(problem, 19, Warning, label => (label.AutowrapMode, label.ClipText, label.TextOverrunBehavior) = (TextServer.AutowrapMode.WordSmart, false, TextServer.OverrunBehavior.NoTrimming));
            Line(line, 22, QuietOnButton);
            Line(line2, 22, QuietOnButton);
            if (maze != null)
                Line("", 26, GoldOnButton, label => records.Add((label, maze)));
            cards.AddChild(card);
            return card;
        }

        for (int i = 0; i < Levels.Length && !custom && !coded; i++)
        {
            int difficulty = i;
            var (size, keys) = (Main.PlanSizes[i], tower ? Main.Towers[i].keys : Main.Difficulties[i].keys);
            Card(Levels[i], tower ? Languages.Say("{0} floors", Main.Towers[i].floors) : Languages.Say("{0} x {0} fields", size), keys switch { 0 => "No keys", 1 => "1 key", _ => Languages.Say("{0} keys", keys) }, daily ? null : Example(i, tower), daily ? FixedRecord(i) : Main.PlanRecord(i, tower, (Core.Realm)options["realm"]), options["difficulty"] == i).Pressed += () =>
            {
                options["difficulty"] = difficulty;
                Describe();
            };
        }
        if (scroll != null)
        {
            string? chosen = OwnFile;
            var files = Files().Select(f => f.File).ToArray();
            // ponytail: reads every file each time; keep the pictures once somebody has hundreds of mazes
            foreach (string file in files)
            {
                if (PlanEditor.Read(file) is { } draft)
                {
                    string wrong = draft.Problem();
                    int colors = draft.Nodes.Count(n => n.Key != null);
                    Card(Path.GetFileNameWithoutExtension(file), Languages.Say("{0} x {0} fields", (int)draft.Size), colors switch { 0 => "No keys", 1 => "1 key", _ => Languages.Say("{0} keys", colors) }, PlanEditor.Picture(draft), FileRecord(file), file == chosen, wrong).Pressed += () =>
                    {
                        OwnFile = file;
                        start.Disabled = false;
                    };
                    if (wrong != "" && file == chosen)
                        OwnFile = null;
                    continue;
                }
                var maze = Editor.LoadMaze(file, out string problem);
                string name = Path.GetFileNameWithoutExtension(file);
                if (maze == null || problem != "")
                {
                    Card(name, "", "", maze == null ? null : Minimap.Picture(Labryothek.Core.GameLogic.Unchecked(maze)), null, false, problem);
                    if (file == chosen)
                        OwnFile = null;
                    continue;
                }
                int size = maze.Max(c => c.X) + 1, keys = maze.Where(c => c.Type == Labryothek.Core.CellType.Key).Select(c => c.KeyColor).Distinct().Count();
                var card = Card(name, Languages.Say("{0} x {0} fields", size), keys switch { 0 => "No keys", 1 => "1 key", _ => Languages.Say("{0} keys", keys) }, Minimap.Picture(new Labryothek.Core.GameLogic(maze, furnished: true)), FileRecord(file), file == chosen);
                card.Pressed += () =>
                {
                    OwnFile = file;
                    start.Disabled = false;
                };
                if (file == chosen)
                    Callable.From(() =>
                    {
                        if (IsInstanceValid(card) && card.IsInsideTree())
                            scroll.EnsureControlVisible(card);
                    }).CallDeferred();
            }
            if (files.Length == 0)
            {
                scroll.RemoveChild(cards);
                cards.QueueFree();
                var empty = new Label { Text = Finger > 0 ? "No mazes yet. Build one in the Level Builder on a PC\nand load its file here." : "No mazes yet. Build one in the Level Builder and save it,\nor put maze files into the folder.", VerticalAlignment = VerticalAlignment.Center, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
                empty.AddThemeColorOverride("font_color", Frame);
                scroll.AddChild(empty);
            }
        }
        listed = Listing();
        if (!custom && !tower && !daily && !coded)
            Choice("Place", "realm", new[] { "Library", "Cellar", "Attic", "Observatory" }, () =>
            {
                MoveIn();
                Open(Page.NewGame);
            });
        if (daily)
            Text("Everybody gets the same mazes today, and new ones tomorrow", 22, Frame);
        if (coded)
            EnterCode(cards, records, ready =>
            {
                if (start != null)
                    start.Disabled = !ready;
                Describe();
            });

        into = Choice("Ghost", "ghost", Hauntings, () => Describe());
        if (!custom)
        {
            var about = Text("", 22, Frame);
            records.Add((about, ""));
        }
        into = column;
        Gap(6);
        if (custom || daily || Finger > 0)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 16);
            column.AddChild(row);
            into = row;
        }
        start = Button("Start game", () => Start?.Invoke());
        if (daily && ScoreServer != "")
            Button("Today's best", () => Open(Page.Scores));
        if (custom)
            foreach (var (text, action) in Finger > 0 ? new (string, Action)[] { ("Load", Fetch) } : new (string, Action)[] { ("Level Builder", () => Build?.Invoke()), ("Open folder", () => OS.ShellOpen(Editor.Folder)) })
                Button(text, action).CustomMinimumSize = new Vector2(210, 62);
        if (Finger == 0)
            into = column;
        Stress(start);
        Describe();
        start.Disabled = custom && OwnFile == null || coded && Fixed == null;
        var back = Button("Back", Back);
        if (into != column)
            back.CustomMinimumSize = new Vector2(210, 62);
        into = column;
        (start.Disabled ? back : start).GrabFocus();
    }

    /// <summary>
    /// A field for the code of a maze, and what it stands for.
    /// </summary>
    /// <param name="changed">Is there a maze now?</param>
    private void EnterCode(Container cards, List<(Label label, string maze)> records, Action<bool> changed)
    {
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(700, CardHeight), Alignment = BoxContainer.AlignmentMode.Center };
        box.AddThemeConstantOverride("separation", 14);
        cards.AddChild(box);
        into = box;
        Text("Type or paste the code of a maze", 26, Frame);
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 16);
        box.AddChild(line);
        var field = new LineEdit { Name = "code", MaxLength = 20, PlaceholderText = "XXXX-XXXX", Text = options.Text("maps", "code") ?? "", CustomMinimumSize = new Vector2(330, 62), ContextMenuEnabled = false, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        field.AddThemeFontSizeOverride("font_size", 40);
        line.AddChild(field);
        into = line;
        var paste = Button("Paste", () =>
        {
            field.Text = DisplayServer.ClipboardGet().Trim();
            field.EmitSignal(LineEdit.SignalName.TextChanged, field.Text);
        });
        paste.CustomMinimumSize = new Vector2(180, 62);
        into = box;
        var what = Text("", 34, Wheat);
        var best = Text("", 26, Gold);
        void Read(string text)
        {
            var code = MapCode.Read(text, out string problem);
            options.SetText("maps", "code", code?.ToString());
            if (code is { } found)
                options["difficulty"] = found.Difficulty;
            what.Text = code is { } maze ? NameOf(maze) : text.Trim() == "" ? "" : problem;
            records.RemoveAll(r => r.label == best);
            best.Text = "";
            if (code != null)
                records.Add((best, FixedRecord(0)));
            changed(code != null);
        }
        field.TextChanged += Read;
        field.TextSubmitted += _ =>
        {
            if (Fixed != null)
                Start?.Invoke();
        };
        Read(field.Text);
        into = column;
    }

    private static readonly string[] Hauntings = { "Asleep", "Awake", "Blind", "Nightmare", "Clockwork" };

    /// <summary>
    /// Balthasar lives in the observatory: if there is a ghost at all, it is he who comes with the place. Any other one can be chosen afterwards.
    /// </summary>
    /// <returns>Whether that changed the ghost.</returns>
    private bool MoveIn()
    {
        float before = options["ghost"];
        if (before > 0)
            options["ghost"] = (Realm)options["realm"] == Realm.Observatory ? (int)Haunting.Balthasar : before == (int)Haunting.Balthasar ? (int)Haunting.Ansgar : before;
        return options["ghost"] != before;
    }

    private static string NameOf(MapCode code) => $"{Levels[code.Difficulty]} {(code.Tower ? "tower" : "maze")}";

    private static readonly Dictionary<(int, bool), Texture2D> examples = new();

    /// <summary>
    /// The box of a button for something this high: it leans over no further than a button does.
    /// </summary>
    private StyleBox Large(string state, float high)
    {
        var box = (StyleBox)Theme.GetStylebox(state, "Button").Duplicate();
        if (box is StyleBoxFlat flat)
            flat.Skew *= 62 / high;
        return box;
    }

    /// <summary>
    /// The one button of a page that matters looks as if it were pressed.
    /// </summary>
    private void Stress(Button button)
    {
        foreach (string state in new[] { "normal", "hover" })
            button.AddThemeStyleboxOverride(state, Theme.GetStylebox(state == "normal" ? "pressed" : "hover_pressed", "Button"));
        foreach (string state in new[] { "", "hover_", "focus_" })
            button.AddThemeColorOverride($"font_{state}color", Skin.Tint("button_text_pressed"));
    }

    /// <summary>
    /// A maze like the ones of this difficulty (the real one is new every time). The pictures are files: to make these mazes takes seconds.
    /// "--check=folder --examples=Pictures" draws them anew, with another folder after it for a mod: in its colours.
    /// </summary>
    private static Texture2D Example(int difficulty, bool tower)
    {
        if (examples.TryGetValue((difficulty, tower), out var known))
            return known;
        return examples[(difficulty, tower)] = ImageTexture.CreateFromImage(Sounds.Picture($"{(tower ? "tower" : "maze")}{difficulty}"));
    }

    public static void DrawExamples(string folder)
    {
        foreach (bool tower in new[] { false, true })
            for (int i = 0; i < Levels.Length; i++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var plan = tower ? Main.GenerateTowerPlan(i, new Random(i + 5)) : Main.GeneratePlan(i, new Random(i + 5));
                string name = $"{(tower ? "tower" : "maze")}{i}";
                Minimap.Drawn(plan).SavePng(Path.Combine(ProjectSettings.GlobalizePath("res://"), folder, $"{name}.png"));
                GD.Print($"{name}: {watch.ElapsedMilliseconds} ms");
            }
    }

    private static float CardHeight => Phone ? 300 : 374;
    private static float Margin => Finger > 0 ? 24 : 40; // above and below a page
    private string listed = ""; // the mazes of the player's own the page shows

    public static string[] OwnFiles()
    {
        try
        {
            return Directory.GetFiles(Editor.Folder, "*.json").OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// A maze from anywhere on the tablet: there nobody can look into the folder.
    /// </summary>
    private void Fetch() => Editor.PickFile(this, FileDialog.FileModeEnum.OpenFile, picked =>
    {
        if (Editor.Take(picked) is { } file)
        {
            OwnFile = file;
            Open(Page.NewGame);
        }
        else
            OS.Alert(Tr("This file is not a maze of the Level Builder."), "Labryothek");
    });

    private static string Listing() => string.Join("|", OwnFiles().Select(f => $"{f} {File.GetLastWriteTimeUtc(f).Ticks}"));

    /// <summary>
    /// Back from the Explorer: shows what was put into the folder or taken away.
    /// </summary>
    public override void _Notification(int what)
    {
        if (what != NotificationApplicationFocusIn || !Visible)
            return;
        if (Current == Page.NewGame && options["own"] == 1 && Listing() != listed)
            Open(Page.NewGame);
        else if (Current == Page.Mods && modTab == 1)
            FillMods();
    }

    /// <summary>
    /// The name an own file's best time is kept under.
    /// </summary>
    public static string FileRecord(string file) => "file:" + Path.GetFullPath(file);

    /// <param name="map">The name of the own maze; null = it was a generated maze.</param>
    /// <param name="before">The best time before this game; null = there was none.</param>
    /// <param name="caught">How often the ghost had the player.</param>
    public void OpenVictory(string? map, double seconds, double? before, int caught, List<Core.Deed>? deeds = null)
    {
        earned = deeds ?? new();
        (wonIn, bestBefore, canRepeat, wonCaught) = (seconds, before, map != null, caught);
        wonMaze = Testing ? "Your maze" : map != null ? Languages.Say("Own maze {0}", map) : options["own"] == 3 ? "Daily maze" : Code is { } code ? NameOf(code) : "";
        Open(Page.Victory);
    }

    public static string Time(double seconds)
    {
        long hundredths = (long)Math.Round(seconds * 100);
        return $"{hundredths / 6000:00}:{hundredths / 100 % 60:00}.{hundredths % 100:00}";
    }

    /// <summary>
    /// Escape: one page back; from the pause menu back into the game, from the victory screen to the main menu.
    /// </summary>
    public void Back()
    {
        if (Current == Page.Welcome)
        {
            if (welcome > 0)
                ShowWelcome(welcome - 1);
        }
        else if (Current == Page.Together)
        {
            LeaveTogether?.Invoke();
            Open(Page.Main);
        }
        else if (Current == Page.Scores)
            Open(Page.NewGame);
        else if (Current == Page.Chapter && Together)
            Continue?.Invoke();
        else if (Current != root)
            Open(root);
        else if (root is Page.Pause or Page.Diary or Page.Note)
            Continue?.Invoke();
        else if (root == Page.Victory)
            ToMain?.Invoke();
    }

    /// <summary>
    /// A page of parchment in the middle, for <see cref="InkOn"/>.
    /// </summary>
    private VBoxContainer Sheet()
    {
        var sheet = new PanelContainer { CustomMinimumSize = new Vector2(820, 0), SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        sheet.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        var paper = Skin.Paint(new() { Shader = GD.Load<Shader>("res://parchment.gdshader") }, "paper", "paper_dark", "paper_frame", "seal");
        foreach (string number in new[] { "paper_ornaments", "paper_grid" })
            paper.SetShaderParameter(number, Skin.Number(number));
        sheet.AddChild(new ColorRect { Material = paper, MouseFilter = MouseFilterEnum.Ignore });
        sheet.Resized += () => paper.SetShaderParameter("size", sheet.Size);
        column.AddChild(sheet);
        var edge = new MarginContainer();
        foreach (var (side, wide) in new[] { ("left", 70), ("right", 70), ("top", 44), ("bottom", 50) })
            edge.AddThemeConstantOverride("margin_" + side, wide);
        sheet.AddChild(edge);
        var lines = new VBoxContainer();
        lines.AddThemeConstantOverride("separation", 6);
        edge.AddChild(lines);
        return lines;
    }

    /// <param name="ink">Its name in the <see cref="Skin"/>.</param>
    private Label InkOn(Container where, string text, int size, string ink)
    {
        into = where;
        var label = Text(text, size, Skin.Tint(ink));
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return label;
    }

    private Label Text(string text, int size, Color color)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", Math.Max(size, (int)(Finger * 0.26f))); // small print is too small on a phone
        label.AddThemeColorOverride("font_color", color);
        into.AddChild(label);
        return label;
    }

    private void Gap(float height) => into.AddChild(new Control { CustomMinimumSize = new Vector2(0, height) });

    private Button Button(string text, Action pressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(420, 62), SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        Sounding(button);
        button.Pressed += pressed;
        into.AddChild(button);
        return button;
    }

    /// <summary>
    /// Two buttons side by side, together as wide as one, or each of them <paramref name="wide"/>. A long text takes its room from the other one.
    /// </summary>
    private void Pair(params (string Text, Action Pressed)[] both) => Pair(203, both);

    private void Pair(float wide, params (string Text, Action Pressed)[] both)
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(2 * wide + 14, 0), SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        row.AddThemeConstantOverride("separation", 14);
        into.AddChild(row);
        var outside = into;
        into = row;
        foreach (var (text, pressed) in both)
        {
            var button = Button(text, pressed);
            (button.CustomMinimumSize, button.SizeFlagsHorizontal) = (new Vector2(0, 62), SizeFlags.ExpandFill);
        }
        into = outside;
    }

    private void Sounding(Button button)
    {
        button.MouseFilter = MouseFilterEnum.Pass; // a finger on it can also push the page
        button.MouseEntered += () =>
        {
            if (Controls.Touching)
                return;
            sound.PitchScale = (float)GD.RandRange(0.93, 1.07); // never quite the same
            sound.Play("menu_hover");
        };
        button.Pressed += () =>
        {
            sound.PitchScale = 1;
            sound.Play("menu_click");
        };
    }

    private HBoxContainer Row(string text)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(new Label { Text = text, CustomMinimumSize = new Vector2(Current == Page.Settings || Current == Page.Welcome && welcome == 3 ? 290 : 190, 0) });
        into.AddChild(row);
        return row;
    }

    private HBoxContainer Choice(string text, string option, string[] names, Action? picked = null) =>
        Choice(text, names, Math.Min((int)options[option], names.Length - 1), value =>
        {
            options[option] = value;
            picked?.Invoke();
        });

    private HBoxContainer Choice(string text, string[] names, int current, Action<int> pick)
    {
        var row = Row(text);
        var group = new ButtonGroup();
        for (int i = 0; i < names.Length; i++)
        {
            int value = i;
            var button = new Button { Text = names[i], ToggleMode = true, ButtonGroup = group, ButtonPressed = current == i, CustomMinimumSize = new Vector2(130, 50) };
            Sounding(button);
            button.Pressed += () => pick(value);
            row.AddChild(button);
        }
        return row;
    }

    /// <summary>
    /// For long lists: one value, with arrows to the ones before and after it.
    /// </summary>
    private void Cycle(string text, string[] names, int current, Action<int> pick)
    {
        var row = Row(text);
        var shown = new Label { Text = names[current], CustomMinimumSize = new Vector2(330, 0), HorizontalAlignment = HorizontalAlignment.Center, ClipText = true };
        Button Arrow(string sign, int step)
        {
            var button = new Button { Text = sign, CustomMinimumSize = new Vector2(Math.Max(60, Finger), 50) };
            button.SetMeta("cycle", step);
            Sounding(button);
            button.Pressed += () =>
            {
                current = Mathf.PosMod(current + step, names.Length);
                shown.Text = names[current];
                pick(current);
            };
            return button;
        }
        row.AddChild(Arrow("<", -1));
        row.AddChild(shown);
        row.AddChild(Arrow(">", 1));
    }

    private void Slider(string text, string option, Func<double, string> show, Action? moved = null)
    {
        var row = Row(text);
        var (min, max, step, _) = Options.Ranges[option];
        var slider = new Loose { Name = option, MinValue = min, MaxValue = max, Step = step, Value = options[option], CustomMinimumSize = new Vector2(0, Finger * 0.7f), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var shown = new Label { Text = show(slider.Value), CustomMinimumSize = new Vector2(90, 0), HorizontalAlignment = HorizontalAlignment.Right };
        slider.ValueChanged += value =>
        {
            options[option] = (float)value;
            shown.Text = show(value);
            moved?.Invoke();
        };
        var title = row.GetChild<Label>(0); // shows where the arrow keys or the controller are
        slider.FocusEntered += () => title.AddThemeColorOverride("font_color", Gold);
        slider.FocusExited += () => title.RemoveThemeColorOverride("font_color");
        row.AddChild(slider);
        row.AddChild(shown);
    }

    /// <summary>
    /// A slider that stays as it was when the finger on it only pushes the page.
    /// </summary>
    private partial class Loose : HSlider
    {
        private double? before; // while it is held
        private Vector2 from;

        public Loose()
        {
            MouseFilter = MouseFilterEnum.Pass;
            DragStarted += () => (before, from) = (Value, GetLocalMousePosition());
            DragEnded += _ => before = null;
        }

        public override void _Notification(int what)
        {
            if (what != NotificationScrollBegin || before is not { } value || GetLocalMousePosition() - from is var way && Math.Abs(way.X) > Math.Abs(way.Y))
                return;
            (Editable, before) = (false, null); // lets go
            (Editable, Value) = (true, value);
        }
    }

    private float covered; // from below, by the keyboard of a phone

    public override void _Process(double delta)
    {
        Count();
        Ask();
        SteerOn((float)Math.Min(delta, 0.1));
        if (Finger > 0 && DisplayServer.HasFeature(DisplayServer.Feature.VirtualKeyboard))
            Cover(DisplayServer.VirtualKeyboardGetHeight() * Size.Y / DisplayServer.WindowGetSize().Y);
    }

    /// <summary>
    /// Keeps the page, and in it what is being typed into, above the keyboard.
    /// </summary>
    public void Cover(float height)
    {
        if (height == covered)
            return;
        covered = height;
        view.OffsetBottom = -Math.Max(Margin, covered);
        if (GetViewport().GuiGetFocusOwner() is LineEdit field && view.IsAncestorOf(field))
            Callable.From(() =>
            {
                if (IsInstanceValid(field) && view.IsAncestorOf(field))
                    view.EnsureControlVisible(field);
            }).CallDeferred(); // when the page has found its new height
    }

    private static ImageTexture Lozenge(int half, Color fill, Color rim)
    {
        const int size = 44;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float far = half - (Math.Abs(x + 0.5f - size / 2f) + Math.Abs(y + 0.5f - size / 2f)); // inwards from the edge
                float light = 1.15f - 0.4f * y / size;
                var color = far < 4 ? rim : far < 6 ? Skin.Tint("groove") : far > half - 4 ? rim : fill * light;
                image.SetPixel(x, y, color with { A = Mathf.Clamp(far / 1.4f, 0, 1) });
            }
        return ImageTexture.CreateFromImage(image);
    }

    private static Theme Look()
    {
        static StyleBox Box(Color fill, Color border, StyleBox? picture = null)
        {
            var flat = Skin.Box(fill, border);
            flat.Skew = new Vector2(Skin.Number("slant"), 0);
            flat.ExpandMarginLeft = flat.ExpandMarginRight = -Math.Abs(flat.Skew.X) * Math.Max(62, Finger) / 2; // its corners stay in its place
            var box = picture ?? flat;
            box.ContentMarginLeft = box.ContentMarginRight = 20;
            box.ContentMarginTop = box.ContentMarginBottom = Math.Max(2, (Finger - 34) / 2); // 34 = a line of text
            return box;
        }

        var theme = new Theme { DefaultFont = Skin.Letters(), DefaultFontSize = 28 };
        theme.SetColor("font_color", "Label", Wheat);
        Color button = Skin.Tint("button"), edge = Skin.Tint("button_edge");
        theme.SetStylebox("normal", "Button", Box(button, edge, Skin.Button("button")));
        theme.SetStylebox("hover", "Button", Box(Skin.Tint("button_hover"), Gold, Skin.Button("button_hover")));
        theme.SetStylebox("pressed", "Button", Box(Skin.Tint("button_pressed"), Gold, Skin.Button("button_pressed")));
        theme.SetStylebox("hover_pressed", "Button", Box(Skin.Tint("button_chosen"), Gold, Skin.Button("button_pressed", 1.15f)));
        theme.SetStylebox("focus", "Button", Box(Colors.Transparent, Gold));
        theme.SetStylebox("disabled", "Button", Box(button with { A = button.A * 0.47f }, edge with { A = edge.A * 0.42f }, Skin.Button("button", solid: 0.45f)));
        theme.SetColor("font_disabled_color", "Button", OnButton with { A = 0.35f });

        // Sliders: a dark groove that fills with gold, and a gilded lozenge to hold
        static StyleBoxFlat Groove(Color fill, Color border, int high)
        {
            var box = Skin.Box(fill, border, round: high);
            box.ContentMarginTop = box.ContentMarginBottom = high;
            return box;
        }
        foreach (string kind in new[] { "HSlider", "VScrollBar" })
        {
            bool slider = kind == "HSlider";
            theme.SetStylebox(slider ? "slider" : "scroll", kind, Groove(Skin.Tint("groove"), Frame with { A = 0.7f }, 6));
            theme.SetStylebox(slider ? "grabber_area" : "grabber", kind, Groove(Skin.Tint("slider"), Frame, 6));
            theme.SetStylebox(slider ? "grabber_area_highlight" : "grabber_highlight", kind, Groove(Skin.Tint("slider_hover"), Gold, 6));
        }
        theme.SetStylebox("grabber_pressed", "VScrollBar", Groove(Skin.Tint("slider_hover"), Gold, 6));
        theme.SetIcon("grabber", "HSlider", Lozenge(17, Skin.Tint("knob"), Gold));
        theme.SetIcon("grabber_highlight", "HSlider", Lozenge(20, Gold, Wheat));
        theme.SetIcon("grabber_disabled", "HSlider", Lozenge(17, button with { A = 1 }, Frame));

        // Text fields: the engine's own, in other colours
        static StyleBoxFlat Field(string state) => (StyleBoxFlat)ThemeDB.GetDefaultTheme().GetStylebox(state, "LineEdit").Duplicate();
        StyleBoxFlat field = Field("normal"), chosen = Field("focus");
        var written = Skin.Tint("field_text");
        (field.BgColor, chosen.BorderColor) = (Skin.Tint("field"), written with { A = 0.75f });
        theme.SetStylebox("normal", "LineEdit", field);
        theme.SetStylebox("focus", "LineEdit", chosen);
        foreach (var (name, solid) in new[] { ("font_color", 1f), ("font_placeholder_color", 0.6f), ("caret_color", 1f) })
            theme.SetColor(name, "LineEdit", written with { A = solid });

        foreach (var (state, name) in new[] { ("", ""), ("focus_", ""), ("hover_", "_hover"), ("pressed_", "_pressed"), ("hover_pressed_", "_pressed") })
            theme.SetColor($"font_{state}color", "Button", Skin.Tint("button_text" + name));
        return theme;
    }
}
