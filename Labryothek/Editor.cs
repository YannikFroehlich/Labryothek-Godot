using System.Text.Json;
using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The level builder: draw a maze with the mouse on a model of it (<see cref="EditorView"/>), play it right away, save it for Play > Custom. What a valid maze is and
/// undo/redo come from <see cref="LevelBuilder"/>.
/// </summary>
/// <remarks>The maze is kept as a draft after every change, so nothing gets lost and nothing has to be asked.</remarks>
public partial class Editor : Control
{
    /// <summary>
    /// Where the player's own mazes are: every maze file in here is shown under Play > Custom.
    /// </summary>
    public static readonly string Folder = Main.Argument("check") is { } check ? Path.Combine(check, "maps") : Path.Combine(OS.GetSystemDir(OS.SystemDir.Documents, false), "Labryothek"); // "false": on Android a folder of the game itself; in the shared one it would not see what others put there

    private const int DefaultSize = 15; // inner cells; odd sizes give generated mazes the full size

    private static readonly (string Name, CellType Type, Furniture Piece, string Hint)[] Tools =
    {
        ("Wall", CellType.Wall, Furniture.None, "Blocks the way."), ("Path", CellType.Path, Furniture.None, "Free floor. Takes away what stands there."),
        ("Start", CellType.Start, Furniture.None, "Where the player starts."), ("Target", CellType.End, Furniture.None, "The golden book. Only one."),
        ("Key", CellType.Key, Furniture.None, "Opens all doors of its colour."), ("Door", CellType.Door, Furniture.None, "Opens with the key of its colour."),
        ("Table", CellType.Path, Furniture.Table, "To hide under. Needs a room of 3 x 3 or more."), ("Altar", CellType.Path, Furniture.Altar, "Makes its room a stone chamber. Needs 3 x 3 or more."),
        ("Books", CellType.Path, Furniture.Books, "A heap of books. Needs a room of 3 x 3 or more."), ("Wardrobe", CellType.Path, Furniture.WardrobeUp, "To hide in, against a wall."),
        ("Stairs", CellType.Path, Furniture.None, "Three cells up to the next floor. R turns them.")
    };
    private const int StairsTool = 10;

    public event Action<List<Cell>>? Play;
    public event Action? Leave;

    private readonly string? draft;
    private readonly LevelBuilder builder = new();
    private readonly Control board = new() { FocusMode = FocusModeEnum.Click, MouseDefaultCursorShape = CursorShape.Cross };
    private readonly HSlider size = new() { MinValue = 2, MaxValue = 30, Value = DefaultSize, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
    private readonly Label title = new() { Text = "Your maze" }, status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 76), VerticalAlignment = VerticalAlignment.Center };
    private readonly Button play = new() { Text = "Play this maze", CustomMinimumSize = new Vector2(0, 58) }, save = new() { Text = "Save" };
    private readonly List<Button> toolButtons = new(), colorButtons = new();
    private readonly Dictionary<string, Texture2D> pictures = new();

    private int tool = 1;            // in Tools
    private int side;                // of new wardrobes, as seen on the screen: 0 = up, then clockwise
    private int? look;               // of new starts, the same way; null = down the first open way
    private readonly KeyCaps keys = new(19, across: true) { SizeFlagsHorizontal = SizeFlags.ShrinkCenter, SizeFlagsVertical = SizeFlags.ShrinkEnd };
    private readonly HBoxContainer colorRow = new();
    private readonly Label hint = new() { VerticalAlignment = VerticalAlignment.Center };
    private KeyColor color;
    private int floor;               // new floor lies there, from 0
    private readonly Label floorName = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private bool strokeRecorded;     // the current mouse stroke already has its undo step
    private (int x, int y)? hover;
    private readonly HashSet<(int x, int y)> erased = new(); // by the current stroke: one step back per cell
    private Dictionary<(int x, int y), float>? standing; // how high everything was when the current stroke began
    private bool changed = true;     // the model does not show the maze yet

    public EditorView View { get; } = new();

    /// <param name="draft">Where the maze is kept between two starts; null = nowhere (for the check).</param>
    public Editor(string? draft, Theme look)
    {
        this.draft = draft;
        Theme = look;
        SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(View);
        BuildPanel();
        // What the mouse does stands where it is used: below the maze
        var below = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        below.SetAnchorsPreset(LayoutPreset.FullRect);
        below.AddThemeConstantOverride("margin_left", 552);
        below.AddThemeConstantOverride("margin_right", 12);
        below.AddThemeConstantOverride("margin_bottom", 20);
        below.AddChild(keys);
        AddChild(below);

        board.SetAnchorsPreset(LayoutPreset.FullRect);
        board.GuiInput += OnBoardInput;
        board.MouseExited += () =>
        {
            hover = null;
            Hover(null);
        };
        AddChild(board);
        MoveChild(board, 0); // behind the panel

        builder.MazeValidityChanged += (valid, message) =>
        {
            play.Disabled = save.Disabled = !valid;
            Show(valid ? "Ready to play and save." : message, valid);
        };
        if (draft == null || !Read(draft))
            builder.SetSize(DefaultSize);
        size.Value = Cells - 2;
        Visible = false;
    }

    public void EmitLeave() => Leave?.Invoke();

    public List<Cell> Maze => builder.GetMaze().Cells;
    private int Cells => Maze.Max(c => c.X) + 1; // per side, with the outer wall

    // ---- The panel on the left ----

    private void BuildPanel()
    {
        var back = new PanelContainer { AnchorBottom = 1, OffsetLeft = 24, OffsetTop = 20, OffsetRight = 540, OffsetBottom = -20 };
        var wood = new StyleBoxFlat { BgColor = new Color(0.075f, 0.043f, 0.024f, 0.9f), BorderColor = new Color("9f8858") with { A = 0.6f }, ContentMarginLeft = 24, ContentMarginRight = 24, ContentMarginTop = 10, ContentMarginBottom = 16 };
        wood.SetBorderWidthAll(2);
        wood.SetCornerRadiusAll(8);
        back.AddThemeStyleboxOverride("panel", wood);
        AddChild(back);
        var panel = new VBoxContainer();
        panel.AddThemeConstantOverride("separation", 8);
        back.AddChild(panel);

        HBoxContainer Row()
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            panel.AddChild(row);
            return row;
        }
        void Add(Control row, Button button, Action pressed)
        {
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            button.CustomMinimumSize = button.CustomMinimumSize with { Y = Math.Max(46, button.CustomMinimumSize.Y) };
            button.Pressed += pressed;
            row.AddChild(button);
        }

        var heading = new Label { Text = "Level Builder" };
        heading.AddThemeFontSizeOverride("font_size", 52);
        panel.AddChild(heading);
        panel.AddChild(title);

        var sizeRow = Row();
        var sizeText = new Label { CustomMinimumSize = new Vector2(34, 0), HorizontalAlignment = HorizontalAlignment.Right };
        void ShowSize(double value) => sizeText.Text = $"{value:0}";
        ShowSize(size.Value);
        size.ValueChanged += ShowSize;
        sizeRow.AddChild(new Label { Text = "Size" });
        sizeRow.AddChild(sizeText);
        sizeRow.AddChild(size);
        sizeRow = Row();
        Add(sizeRow, new Button { Text = "Empty" }, () => Change("Your maze", () => builder.SetSize((int)size.Value)));
        Add(sizeRow, new Button { Text = "Generate" }, () => Change("Generated maze", () => builder.SetMaze(MazeGenerator.Generate(Math.Max((int)size.Value + 2, 5), locks: 2, halls: MazeGenerator.HallsFor((int)size.Value + 2)))));
        Add(sizeRow, new Button { Text = "Tower", TooltipText = "a maze with several floors" }, () => Change("Generated tower", () =>
        {
            int deep = Math.Clamp(((int)size.Value - 5) / 4, 3, 6);
            builder.SetMaze(Tower.Generate(deep == 3 ? 3 : 4, deep, locks: 2));
        }));

        var tools = new GridContainer { Columns = 6 };
        tools.AddThemeConstantOverride("h_separation", 7);
        tools.AddThemeConstantOverride("v_separation", 7);
        panel.AddChild(tools);
        var group = new ButtonGroup();
        foreach (var (name, _, _, text) in Tools)
        {
            int number = toolButtons.Count;
            var button = new Button
            {
                Text = name, TooltipText = text, ToggleMode = true, ButtonGroup = group, ButtonPressed = number == tool, CustomMinimumSize = new Vector2(0, 98),
                ExpandIcon = true, IconAlignment = HorizontalAlignment.Center, VerticalIconAlignment = VerticalAlignment.Top
            };
            button.AddThemeFontSizeOverride("font_size", 15);
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
            {
                var box = (StyleBoxFlat)Theme.GetStylebox(state, "Button").Duplicate();
                (box.ContentMarginLeft, box.ContentMarginRight, box.ContentMarginTop, box.ContentMarginBottom) = (3, 3, 3, 3);
                button.AddThemeStyleboxOverride(state, box);
            }
            Add(tools, button, () => Choose(number));
            var digit = new Label { Text = KeyOf(number), Position = new Vector2(7, 2), Modulate = new Color(1, 1, 1, 0.55f) }; // its key
            digit.AddThemeFontSizeOverride("font_size", 16);
            button.AddChild(digit);
            toolButtons.Add(button);
        }

        // The last place: the floor that is built on
        var storeys = new VBoxContainer { TooltipText = "The floor for new cells (keys Page Up and Page Down). Things stand on the floor that is there." };
        storeys.AddThemeConstantOverride("separation", 2);
        tools.AddChild(storeys);
        floorName.AddThemeFontSizeOverride("font_size", 17);
        foreach (int step in new[] { 1, -1 })
        {
            var button = new Button { Text = step > 0 ? "+" : "-", CustomMinimumSize = new Vector2(0, 34), FocusMode = FocusModeEnum.None };
            foreach (string state in new[] { "normal", "hover", "pressed", "disabled" })
            {
                var box = (StyleBoxFlat)Theme.GetStylebox(state, "Button").Duplicate();
                (box.ContentMarginTop, box.ContentMarginBottom) = (0, 0);
                button.AddThemeStyleboxOverride(state, box);
            }
            button.AddThemeFontSizeOverride("font_size", 22);
            button.Pressed += () => ChooseFloor(floor + step);
            var key = new Label { Text = step > 0 ? "PgUp" : "PgDn", Position = new Vector2(5, 1), Modulate = new Color(1, 1, 1, 0.55f) };
            key.AddThemeFontSizeOverride("font_size", 11);
            button.AddChild(key);
            storeys.AddChild(button);
            if (step > 0)
                storeys.AddChild(floorName);
        }
        ChooseFloor(0);

        // Below them what there is to choose for this tool, or what it does
        var choice = new Control { CustomMinimumSize = new Vector2(0, 46) };
        panel.AddChild(choice);
        foreach (var part in new Control[] { hint, colorRow })
        {
            part.SetAnchorsPreset(LayoutPreset.FullRect);
            choice.AddChild(part);
        }
        hint.AddThemeFontSizeOverride("font_size", 20);
        colorRow.AddThemeConstantOverride("separation", 10);
        var one = new ButtonGroup();
        foreach (var each in Enum.GetValues<KeyColor>())
        {
            var button = new Button { Text = each.ToString(), TooltipText = "of new keys and doors (C = next)", ToggleMode = true, ButtonGroup = one, ButtonPressed = each == color };
            button.AddThemeFontSizeOverride("font_size", 22);
            Add(colorRow, button, () => { color = each; Choose(tool); });
            colorButtons.Add(button);
        }
        Choose(tool);

        var view = Row();
        Add(view, new Button { Text = "<", TooltipText = "turn the maze (Q)" }, () => View.Turn(-Mathf.Pi / 4, 0));
        Add(view, new Button { Text = "Whole maze", TooltipText = "back to the first view (F)" }, View.Centre);
        Add(view, new Button { Text = ">", TooltipText = "turn the maze (E)" }, () => View.Turn(Mathf.Pi / 4, 0));

        panel.AddChild(status);
        Add(panel, play, () => Play?.Invoke(Maze));

        var files = Row();
        Add(files, save, () => PickFile(this, FileDialog.FileModeEnum.SaveFile, SaveTo));
        Add(files, new Button { Text = "Load" }, () => PickFile(this, FileDialog.FileModeEnum.OpenFile, LoadFrom));
        Add(files, new Button { Text = "Back" }, () => Leave?.Invoke());
    }

    private static string KeyOf(int number) => number == StairsTool ? "T" : $"{(number + 1) % 10}";

    private void ChooseFloor(int number)
    {
        floor = Math.Clamp(number, 0, Cell.MaxLevel);
        floorName.Text = $"Floor {floor + 1}";
        Hover(hover);
    }

    /// <summary>
    /// The level a tool builds on there: a wall or bare floor takes the chosen one, things stand on the floor that is there.
    /// </summary>
    private int LevelAt((int x, int y) at) => Maze.First(c => (c.X, c.Y) == at) is { Type: not CellType.Wall } cell && tool != 1 ? cell.Level : floor;

    private void Show(string text, bool good)
    {
        status.Text = text;
        status.Modulate = new Color(good ? "9fd67a" : "ff8a70");
    }

    // ---- Changes ----

    /// <summary>
    /// Another maze instead of this one; Ctrl+Z brings the old one back.
    /// </summary>
    private void Change(string name, Action change)
    {
        builder.Checkpoint();
        change();
        title.Text = name;
        Changed();
    }

    private void Changed()
    {
        size.Value = Cells - 2;
        changed = true;
        KeepDraft();
    }

    private void KeepDraft()
    {
        if (draft == null)
            return;
        try
        {
            builder.Save(new FileInfo(draft));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Show(Languages.Say("The draft could not be kept: {0}", e.Message), false);
        }
    }

    public void Choose(int number)
    {
        tool = number;
        var (_, type, _, text) = Tools[tool];
        colorRow.Visible = type is CellType.Key or CellType.Door;
        hint.Visible = !colorRow.Visible;
        hint.Text = text;
        var lines = new List<(string[], string)>
        {
            (new[] { "Mouse left" }, "Draw"), (new[] { "Mouse right" }, "Put back"), (new[] { "Mouse middle" }, "Turn"),
            (new[] { "Shift", "Mouse middle" }, "Move"), (new[] { "Mouse wheel" }, "Zoom"), (new[] { "Ctrl", "Z" }, "Undo")
        };
        if (colorRow.Visible)
            lines.Insert(1, (new[] { "C" }, "Colour"));
        else if (type == CellType.Start || Tools[tool].Piece == Furniture.WardrobeUp || tool == StairsTool)
            lines.Insert(1, (new[] { "R" }, "Turn it"));
        keys.Show(lines.ToArray());
        // The pictures wear the chosen colour
        for (int i = 0; i < toolButtons.Count; i++)
            toolButtons[i].Icon = Picture(Tools[i].Type is CellType.Key or CellType.Door ? $"{Tools[i].Name}_{color}" : Tools[i].Name);
        Hover(hover);
    }

    /// <summary>
    /// What the tool would put into a cell, and why it cannot (or null).
    /// </summary>
    private (CellType Type, KeyColor Color, Furniture Piece, string? WhyNot) Wanted((int x, int y) at, bool erase)
    {
        if (erase)
            return builder.Previous(at.x, at.y) is var before ? (before.Type, before.KeyColor, before.Furniture ?? Furniture.None, null) : default;
        var (_, type, piece, _) = Tools[tool];
        if (piece == Furniture.WardrobeUp)
            piece += View.Side(side);
        return (type, type is CellType.Key or CellType.Door ? color : KeyColor.Gold, piece,
            tool == StairsTool ? LevelBuilder.WhyNoStairs(Maze, at.x, at.y, View.Side(side), LevelAt(at)) : Halls.WhyNot(Maze, at.x, at.y, piece));
    }

    private bool OnEdge((int x, int y) at) => at.x == 0 || at.y == 0 || at.x == Cells - 1 || at.y == Cells - 1;

    /// <summary>
    /// Where new starts look, as a side of the maze.
    /// </summary>
    private int? Look => look is { } seen ? View.Side(seen) : null;

    private int AutomaticLook((int x, int y) at) => GameLogic.Unchecked(Maze).StartFacing(new Cell { X = at.x, Y = at.y });

    private void TurnPiece()
    {
        if (Tools[tool].Piece == Furniture.WardrobeUp || tool == StairsTool)
            side = (side + 1) % 4;
        else if (Tools[tool].Type == CellType.Start)
            look = ((look ?? (hover is { } at ? View.Seen(AutomaticLook(at)) : 0)) + 1) % 4;
        Hover(hover);
    }

    private void Hover((int x, int y)? at, bool erase = false)
    {
        hover = at;
        if (at is not { } cell)
        {
            View.Point(null, CellType.Wall, KeyColor.Gold);
            return;
        }
        var (type, newColor, piece, whyNot) = Wanted(cell, erase);
        View.Point(at, type, newColor, piece, whyNot == null && !OnEdge(cell), tool == StairsTool ? View.Side(side) : Look ?? AutomaticLook(cell), stairs: tool == StairsTool && !erase);
    }

    /// <summary>
    /// Sets a cell with one undo step per stroke, taken at its first real change. The outer ring always stays wall.
    /// </summary>
    private void Paint((int x, int y) at, bool erase, bool tell = false)
    {
        var (type, newColor, piece, whyNot) = Wanted(at, erase);
        var cell = Maze.First(c => (c.X, c.Y) == at);
        bool stairs = tool == StairsTool && !erase;
        if (stairs && !tell) // one click, one flight
            return;
        int level = LevelAt(at);
        bool same = erase || type == CellType.Wall || cell.Level == level && cell.Stairs == null;
        if (OnEdge(at) || (erase && erased.Contains(at)) || (!stairs && same && cell.Stairs == null && cell.Type == type && cell.KeyColor == newColor && cell.Furniture == piece && (erase || type != CellType.Start || cell.Facing == Look)))
            return;
        if (whyNot != null)
        {
            if (tell)
                Show(whyNot, false);
            return;
        }
        if (!strokeRecorded)
            builder.Checkpoint();
        strokeRecorded = true;
        if (erase)
        {
            erased.UnionWith(builder.StairsAt(at.x, at.y).Select(c => (c.X, c.Y)));
            builder.Restore(at.x, at.y);
        }
        else if (stairs)
            builder.SetStairs(at.x, at.y, View.Side(side), level);
        else
            builder.SetCell(at.x, at.y, type, newColor, piece, Look, level);
        changed = true;
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        if (changed)
            View.Show(Maze);
        changed = false;
        float dt = (float)Math.Min(delta, 0.1);
        View.Animate(dt);
        if (Input.IsKeyPressed(Key.Ctrl))
            return;
        float Axis(Key less, Key more) => (Input.IsPhysicalKeyPressed(more) ? 1 : 0) - (Input.IsPhysicalKeyPressed(less) ? 1 : 0);
        var way = new Vector2(Axis(Key.A, Key.D), Axis(Key.S, Key.W));
        float turn = Axis(Key.Q, Key.E);
        if (way != Vector2.Zero)
            View.Move(way.Normalized() * 0.5f * dt);
        if (turn != 0)
            View.Turn(turn * 1.8f * dt, 0);
        if (way != Vector2.Zero || turn != 0)
            Hover(CellAt(board.GetLocalMousePosition()));
    }

    private void OnBoardInput(InputEvent input)
    {
        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
            View.Zoom(wheel.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1 / 0.88f, wheel.Position);
        else if (input is InputEventMouseMotion drag && drag.ButtonMask.HasFlag(MouseButtonMask.Middle))
        {
            if (drag.ShiftPressed)
                View.Move(new Vector2(-drag.Relative.X, drag.Relative.Y) * 0.0009f);
            else
                View.Turn(-drag.Relative.X * 0.006f, drag.Relative.Y * 0.005f);
        }
        else if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } click)
        {
            if (!click.Pressed && strokeRecorded)
                KeepDraft();
            strokeRecorded = false;
            erased.Clear();
            standing = click.Pressed ? new(View.Heights) : null;
            if (click.Pressed && CellAt(click.Position) is { } at)
                Paint(at, erase: click.ButtonIndex == MouseButton.Right, tell: true);
        }
        else if (input is InputEventMouseMotion motion)
        {
            var from = motion.Position - motion.Relative;
            bool left = motion.ButtonMask.HasFlag(MouseButtonMask.Left);
            if (left || motion.ButtonMask.HasFlag(MouseButtonMask.Right))
                for (int i = 0; i <= 20; i++) // a fast mouse leaves no gaps
                    if (CellAt(from.Lerp(motion.Position, i / 20f)) is { } passed)
                        Paint(passed, erase: !left);
            Hover(CellAt(motion.Position), erase: motion.ButtonMask.HasFlag(MouseButtonMask.Right));
        }
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!IsVisibleInTree() || input is not InputEventKey { Pressed: true } key)
            return;
        if (key.CtrlPressed)
        {
            // By the letter, not by the place: Y and Z are swapped on German keyboards
            bool undo = key.Keycode == Key.Z && !key.ShiftPressed, redo = key.Keycode == Key.Y || (key.Keycode == Key.Z && key.ShiftPressed);
            if ((undo && builder.Undo()) || (redo && builder.Redo()))
                Changed();
            return;
        }
        if (key.PhysicalKeycode == Key.F)
            View.Centre();
        if (key.PhysicalKeycode == Key.R)
            TurnPiece();
        if (key.Keycode is Key.Pageup or Key.Pagedown)
            ChooseFloor(floor + (key.Keycode == Key.Pageup ? 1 : -1));
        int number = (int)(key.Keycode is >= Key.Kp0 and <= Key.Kp9 ? key.Keycode - Key.Kp0 : key.Keycode - Key.Key0);
        var button = number is >= 0 and <= 9 ? toolButtons[(number + 9) % 10]
            : key.PhysicalKeycode == Key.T ? toolButtons[StairsTool]
            : key.PhysicalKeycode == Key.C && colorRow.Visible ? colorButtons[((int)color + 1) % colorButtons.Count] : null;
        if (button == null)
            return;
        button.ButtonPressed = true;
        button.EmitSignal(BaseButton.SignalName.Pressed);
    }

    // ---- Files ----

    /// <summary>
    /// The system's file dialog for maze files.
    /// </summary>
    public static void PickFile(Node parent, FileDialog.FileModeEnum mode, Action<string> picked)
    {
        bool mobile = OS.HasFeature("mobile"); // there nobody can look into the folder, and what came with a message is often of another type
        var dialog = new FileDialog
        {
            FileMode = mode, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, Filters = mobile ? Array.Empty<string>() : new[] { "*.json;" + parent.Tr("Maze files") },
            CurrentDir = mobile ? OS.GetSystemDir(OS.SystemDir.Downloads) : Folder
        };
        parent.AddChild(dialog);
        dialog.FileSelected += file =>
        {
            picked(file);
            dialog.QueueFree();
        };
        dialog.Canceled += dialog.QueueFree;
        dialog.PopupCentered(new Vector2I(1000, 700));
    }

    /// <summary>
    /// Copies a maze into the folder; one with the same name is replaced.
    /// </summary>
    /// <param name="picked">A file, or what Android's dialog gives: an address without its name.</param>
    /// <returns>Where it is now, or null if it is no maze.</returns>
    public static string? Take(string picked)
    {
        string? name = !picked.StartsWith("content:") ? picked : JavaClassWrapper.Wrap("androidx.documentfile.provider.DocumentFile").Call("fromSingleUri",
            Engine.GetSingleton("AndroidRuntime").Call("getApplicationContext"), JavaClassWrapper.Wrap("android.net.Uri").Call("parse", picked)).AsGodotObject()?.Call("getName").AsString();
        string file = Path.Combine(Folder, (Path.GetFileNameWithoutExtension(name) is { Length: > 0 } own ? own : "Maze") + ".json"), copy = file + ".new";
        try
        {
            if (!Copy(picked, copy, 2_000_000))
                return null;
            if (PlanEditor.Read(copy) != null || LoadMaze(copy, out _) != null)
            {
                File.Move(copy, file, overwrite: true);
                return file;
            }
            File.Delete(copy);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"Could not take over {picked}: {e.Message}");
        }
        return null;
    }

    public void SaveTo(string file)
    {
        file = Path.ChangeExtension(file, ".json");
        try
        {
            builder.Save(new FileInfo(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Show(Languages.Say("Could not save: {0}", e.Message), false);
            return;
        }
        title.Text = Path.GetFileNameWithoutExtension(file);
        bool listed = Path.GetFullPath(Path.GetDirectoryName(file)!) == Path.GetFullPath(Folder);
        Show(listed ? "Saved. You find it under Play > Custom." : Languages.Say("Saved. Only mazes in {0} are shown under Play > Custom.", Folder), true);
    }

    public void LoadFrom(string file)
    {
        // Read apart first: only a file that loads becomes a change
        if (LoadMaze(file, out string problem) is { } maze)
            Change(Path.GetFileNameWithoutExtension(file), () => builder.SetMaze(maze));
        else
            Show(problem, false);
    }

    private bool Read(string file)
    {
        if (LoadMaze(file, out _) is not { } maze)
            return false;
        builder.SetMaze(maze);
        return true;
    }

    /// <summary>
    /// Copies a file the player picked; on Android that may be one of another app ("content:").
    /// </summary>
    /// <returns>False if it cannot be read or is too large.</returns>
    public static bool Copy(string picked, string to, long most)
    {
        using var source = Godot.FileAccess.Open(picked, Godot.FileAccess.ModeFlags.Read);
        if (source == null || source.GetLength() > (ulong)most)
            return false;
        using var copy = File.Create(to);
        while (source.GetBuffer(1_000_000) is { Length: > 0 } part)
            copy.Write(part);
        return true;
    }

    /// <summary>
    /// Reads a maze file. Null if it is none; <paramref name="problem"/> also says what keeps a readable maze from being playable.
    /// </summary>
    public static List<Cell>? LoadMaze(string file, out string problem)
    {
        string message = "";
        var loaded = new LevelBuilder();
        loaded.MazeValidityChanged += (_, text) => message = text;
        try
        {
            loaded.Load(new FileInfo(file));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            problem = "This file is not a maze of the Level Builder.";
            return null;
        }
        problem = message;
        return loaded.GetMaze().Cells;
    }

    // ---- The board ----

    private (int x, int y)? CellAt(Vector2 position) => View.Pick(position, standing ?? View.Heights);

    /// <summary>
    /// The middle of a cell on the screen.
    /// </summary>
    public Vector2 Middle(int x, int y) => View.Middle(x, y);

    /// <summary>
    /// The picture of a tool; "--icons=1" takes them (see Checks.cs).
    /// </summary>
    private Texture2D Picture(string name)
    {
        if (!pictures.TryGetValue(name, out var picture))
        {
            var image = Sounds.Picture($"tool_{name.ToLowerInvariant()}");
            image.GenerateMipmaps(); // drawn smaller than they are
            pictures[name] = picture = ImageTexture.CreateFromImage(image);
        }
        return picture;
    }
}
