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
    public static string Folder { get; set; } = "";

    private const int DefaultSize = 15; // inner cells; odd sizes give generated mazes the full size

    private static readonly (string name, CellType type, string hint)[] Tools =
    {
        ("Wall", CellType.Wall, "blocks the way"), ("Path", CellType.Path, "walkable floor"), ("Start", CellType.Start, "one or more"),
        ("Target", CellType.End, "the golden book, only one"), ("Key", CellType.Key, "opens all doors of its colour"), ("Door", CellType.Door, "opens with the key of its colour")
    };

    public event Action<List<Cell>>? Play;
    public event Action? Leave;

    private readonly string? draft;
    private readonly LevelBuilder builder = new();
    private readonly Control board = new() { FocusMode = FocusModeEnum.Click, MouseDefaultCursorShape = CursorShape.Cross };
    private readonly HSlider size = new() { MinValue = 2, MaxValue = 30, Value = DefaultSize, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
    private readonly Label title = new() { Text = "Your maze" }, status = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 84), VerticalAlignment = VerticalAlignment.Center };
    private readonly Button play = new() { Text = "Play this maze", CustomMinimumSize = new Vector2(0, 58) }, save = new() { Text = "Save" };
    private readonly List<Button> toolButtons = new(), colorButtons = new();
    private readonly Dictionary<string, Texture2D> pictures = new();

    private CellType tool = CellType.Path;
    private KeyColor color;
    private bool strokeRecorded;     // the current mouse stroke already has its undo step
    private (int x, int y)? hover;
    private HashSet<(int x, int y)>? standing; // the walls when the current stroke began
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

        board.SetAnchorsPreset(LayoutPreset.FullRect);
        board.GuiInput += OnBoardInput;
        board.MouseExited += () =>
        {
            hover = null;
            View.Point(null, tool, color);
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

    private List<Cell> Maze => builder.GetMaze().Cells;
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
        var sizeText = new Label { CustomMinimumSize = new Vector2(110, 0) };
        void ShowSize(double value) => sizeText.Text = $"Size {value:0}";
        ShowSize(size.Value);
        size.ValueChanged += ShowSize;
        sizeRow.AddChild(sizeText);
        sizeRow.AddChild(size);
        sizeRow = Row();
        Add(sizeRow, new Button { Text = "Empty" }, () => Change("Your maze", () => builder.SetSize((int)size.Value)));
        Add(sizeRow, new Button { Text = "Generate" }, () => Change("Generated maze", () => builder.SetMaze(MazeGenerator.Generate(Math.Max((int)size.Value + 2, 5), locks: 2, halls: MazeGenerator.HallsFor((int)size.Value + 2)))));

        var tools = new GridContainer { Columns = 2 };
        tools.AddThemeConstantOverride("h_separation", 10);
        tools.AddThemeConstantOverride("v_separation", 8);
        panel.AddChild(tools);
        var group = new ButtonGroup();
        foreach (var (name, type, hint) in Tools)
        {
            var button = new Button { Text = $"{toolButtons.Count + 1}  {name}", TooltipText = hint, ToggleMode = true, ButtonGroup = group, ButtonPressed = type == tool, Icon = Picture(type, KeyColor.Gold), ExpandIcon = true, Alignment = HorizontalAlignment.Left };
            Add(tools, button, () => tool = type);
            toolButtons.Add(button);
        }

        var colors = Row();
        var colorGroup = new ButtonGroup();
        foreach (var each in Enum.GetValues<KeyColor>())
        {
            var button = new Button { Text = $"{colorButtons.Count + 7}  {each}", TooltipText = "of new keys and doors", ToggleMode = true, ButtonGroup = colorGroup, ButtonPressed = each == color };
            button.AddThemeFontSizeOverride("font_size", 24);
            Add(colors, button, () => color = each);
            colorButtons.Add(button);
        }

        var view = Row();
        Add(view, new Button { Text = "<", TooltipText = "turn the maze (Q)" }, () => View.Turn(-Mathf.Pi / 4, 0));
        Add(view, new Button { Text = "Whole maze", TooltipText = "back to the first view (R)" }, View.Centre);
        Add(view, new Button { Text = ">", TooltipText = "turn the maze (E)" }, () => View.Turn(Mathf.Pi / 4, 0));

        var help = new Label { Text = "Left: draw    Right: wall    Ctrl+Z / Ctrl+Y: undo / redo\nWheel: zoom    Middle: turn    Shift+Middle or WASD: move" };
        help.AddThemeFontSizeOverride("font_size", 19);
        help.Modulate = new Color(1, 1, 1, 0.65f);
        panel.AddChild(help);
        panel.AddChild(status);
        Add(panel, play, () => Play?.Invoke(Maze));

        var files = Row();
        Add(files, save, () => PickFile(this, FileDialog.FileModeEnum.SaveFile, SaveTo));
        Add(files, new Button { Text = "Load" }, () => PickFile(this, FileDialog.FileModeEnum.OpenFile, LoadFrom));
        Add(files, new Button { Text = "Back" }, () => Leave?.Invoke());
    }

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
            Show($"The draft could not be kept: {e.Message}", false);
        }
    }

    /// <summary>
    /// Sets a cell with one undo step per stroke, taken at its first real change. The outer ring always stays wall.
    /// </summary>
    private void Paint((int x, int y) at, CellType type)
    {
        var newColor = type is CellType.Key or CellType.Door ? color : KeyColor.Gold;
        var cell = Maze.First(c => (c.X, c.Y) == at);
        if (at.x == 0 || at.y == 0 || at.x == Cells - 1 || at.y == Cells - 1 || (cell.Type == type && cell.KeyColor == newColor))
            return;
        if (!strokeRecorded)
            builder.Checkpoint();
        strokeRecorded = true;
        builder.SetCell(at.x, at.y, type, newColor);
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
            View.Point(hover = CellAt(board.GetLocalMousePosition()), tool, color);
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
            standing = click.Pressed ? new(View.Walls) : null;
            if (click.Pressed && CellAt(click.Position) is { } at)
                Paint(at, click.ButtonIndex == MouseButton.Left ? tool : CellType.Wall);
        }
        else if (input is InputEventMouseMotion motion)
        {
            var from = motion.Position - motion.Relative;
            bool left = motion.ButtonMask.HasFlag(MouseButtonMask.Left);
            if (left || motion.ButtonMask.HasFlag(MouseButtonMask.Right))
                for (int i = 0; i <= 20; i++) // a fast mouse leaves no gaps
                    if (CellAt(from.Lerp(motion.Position, i / 20f)) is { } passed)
                        Paint(passed, left ? tool : CellType.Wall);
            hover = CellAt(motion.Position);
            View.Point(hover, motion.ButtonMask.HasFlag(MouseButtonMask.Right) ? CellType.Wall : tool, color);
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
        if (key.PhysicalKeycode == Key.R)
            View.Centre();
        int number = (int)(key.Keycode is >= Key.Kp1 and <= Key.Kp9 ? key.Keycode - Key.Kp1 : key.Keycode - Key.Key1);
        if (number is < 0 or > 8)
            return;
        var button = number < 6 ? toolButtons[number] : colorButtons[number - 6];
        button.ButtonPressed = true;
        button.EmitSignal(BaseButton.SignalName.Pressed);
        View.Point(hover, tool, color);
    }

    // ---- Files ----

    /// <summary>
    /// The system's file dialog for maze files.
    /// </summary>
    public static void PickFile(Node parent, FileDialog.FileModeEnum mode, Action<string> picked)
    {
        var dialog = new FileDialog
        {
            FileMode = mode, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, Filters = new[] { "*.json;Maze files" },
            CurrentDir = Folder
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

    public void SaveTo(string file)
    {
        file = Path.ChangeExtension(file, ".json");
        try
        {
            builder.Save(new FileInfo(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Show($"Could not save: {e.Message}", false);
            return;
        }
        title.Text = Path.GetFileNameWithoutExtension(file);
        bool listed = Path.GetFullPath(Path.GetDirectoryName(file)!) == Path.GetFullPath(Folder);
        Show(listed ? "Saved. You find it under Play > Custom." : $"Saved. Only mazes in {Folder} are shown under Play > Custom.", true);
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

    private (int x, int y)? CellAt(Vector2 position) => View.Pick(position, standing ?? View.Walls);

    /// <summary>
    /// The middle of a cell on the screen.
    /// </summary>
    public Vector2 Middle(int x, int y) => View.Middle(x, y);

    private Texture2D Picture(CellType type, KeyColor of)
    {
        string name = type switch
        {
            CellType.Wall => "wall", CellType.Start => "start", CellType.End => "goal",
            CellType.Door => $"door_{of}".ToLowerInvariant(), CellType.Key => $"key_{of}".ToLowerInvariant(), _ => "path"
        };
        if (!pictures.TryGetValue(name, out var picture))
        {
            var image = Sounds.Picture(name);
            image.GenerateMipmaps(); // drawn much smaller than they are
            pictures[name] = picture = ImageTexture.CreateFromImage(image);
        }
        return picture;
    }
}
