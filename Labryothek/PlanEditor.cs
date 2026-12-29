using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The level builder: rooms and corridors are drawn on a board (<see cref="Draft"/>), everything else comes by itself.
/// </summary>
public partial class PlanEditor : Control
{
    private enum Tool { Move, Room, Corridor, Start, Goal, Key, Door, Erase }

    private static readonly Color Wheat = Skin.Tint("text"), Frame = Skin.Tint("quiet"), Ink = Skin.Tint("map_wall"), Hall = Skin.Tint("map_hall"), Floor = Skin.Tint("map_floor");
    private static readonly RoomShape[] Shapes = Enum.GetValues<RoomShape>();
    private const int MostUndo = 100;

    public event Action? Leave;
    public event Action<Draft>? Play;

    private Draft draft = new();
    private Tool tool = Tool.Room;
    private RoomShape shape = RoomShape.Round;
    private KeyColor color = KeyColor.Gold;
    private readonly List<string> undo = new(), redo = new();
    private readonly string? keepIn; // the drawing survives the end of the game
    private int held = -1;           // the node that is dragged, or where a corridor begins
    private Spot pointer;
    private string before = "";      // as it was before the mouse went down
    private bool sizing;             // a new room is drawn as large as the mouse goes
    private bool building;

    private readonly Control board = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true, FocusMode = FocusModeEnum.Click };
    private readonly VBoxContainer tools = new() { CustomMinimumSize = new Vector2(330, 0) };
    private readonly Label says = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, VerticalAlignment = VerticalAlignment.Center, SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly LineEdit nameField = new() { PlaceholderText = "Name", CustomMinimumSize = new Vector2(260, 50), MaxLength = 40, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
    private readonly PopupMenu files = new() { AutoTranslateMode = AutoTranslateModeEnum.Disabled };
    private readonly Dictionary<string, Texture2D> pictures = new();

    public PlanEditor(string? keepIn, Theme theme)
    {
        (this.keepIn, Theme, Visible) = (keepIn, theme, false);
        SetAnchorsPreset(LayoutPreset.FullRect);
        var back = new ColorRect { Color = Skin.Tint("board") };
        back.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(back);
        var edge = new MarginContainer();
        edge.SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (string side in new[] { "left", "right", "top", "bottom" })
            edge.AddThemeConstantOverride("margin_" + side, 24);
        AddChild(edge);
        var all = new HBoxContainer();
        all.AddThemeConstantOverride("separation", 24);
        edge.AddChild(all);
        tools.AddThemeConstantOverride("separation", 8);
        all.AddChild(tools);
        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 12);
        all.AddChild(right);
        right.AddChild(board);
        var below = new HBoxContainer();
        below.AddThemeConstantOverride("separation", 12);
        right.AddChild(below);
        says.AddThemeFontSizeOverride("font_size", 24);
        below.AddChild(says);
        below.AddChild(nameField);
        Small(below, "Save", Save);
        Small(below, "Load", ShowFiles);
        board.Draw += DrawBoard;
        board.GuiInput += OnBoard;
        AddChild(files);
        files.IdPressed += id => LoadFrom(Path.Combine(Editor.Folder, files.GetItemText((int)id) + ".json"));
        VisibilityChanged += () =>
        {
            if (Visible)
                Refresh();
        };
        if (keepIn != null && File.Exists(keepIn) && Read(keepIn) is { } kept)
            draft = kept;
        ShowTools();
    }

    /// <summary>
    /// Reads a drawing; null if the file is none.
    /// </summary>
    public static Draft? Read(string file)
    {
        try
        {
            return new FileInfo(file).Length > 2_000_000 ? null : Draft.Read(File.ReadAllText(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// For the list of mazes.
    /// </summary>
    public static ImageTexture Picture(Draft draft)
    {
        const int size = 128;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgb8);
        double Away(DraftWay way, Spot at) => (at - draft.Nodes[way.From].At - (draft.Nodes[way.To].At - draft.Nodes[way.From].At) * Plan.Along(draft.Nodes[way.From].At, draft.Nodes[way.To].At, at)).Length - way.Half;
        for (int row = 0; row < size; row++)
            for (int column = 0; column < size; column++)
            {
                var at = new Spot((column + 0.5) * draft.Size / size, (row + 0.5) * draft.Size / size);
                int node = draft.NodeAt(at);
                image.SetPixel(column, row, node >= 0 && draft.Start == node && (draft.Nodes[node].At - at).Length < 0.8 ? new Color("5e9c4a") : node >= 0 && draft.Goal == node && (draft.Nodes[node].At - at).Length < 0.8 ? new Color("e0b23a")
                    : node >= 0 && draft.Nodes[node].Shape != null ? Hall : draft.Ways.Any(w => Away(w, at) < 0) ? Floor : Ink);
            }
        return ImageTexture.CreateFromImage(image);
    }

    // ---- The tools ----

    private static void Small(Container where, string text, Action pressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(130, 50) };
        button.Pressed += pressed;
        where.AddChild(button);
    }

    private void Pick(Container where, string text, bool now, Action pressed, string? picture = null)
    {
        var button = new Button { Text = text, ToggleMode = true, ButtonPressed = now, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 42), Icon = picture == null ? null : Load(picture), ExpandIcon = picture != null };
        button.AddThemeFontSizeOverride("font_size", 22);
        button.Pressed += () =>
        {
            pressed();
            Callable.From(ShowTools).CallDeferred();
        };
        where.AddChild(button);
    }

    private Texture2D Load(string name) => pictures.TryGetValue(name, out var known) ? known : pictures[name] = ImageTexture.CreateFromImage(Sounds.Picture(name));

    private void Title(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", 20);
        label.AddThemeColorOverride("font_color", Frame);
        tools.AddChild(label);
    }

    private GridContainer Grid(int columns)
    {
        var grid = new GridContainer { Columns = columns, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        tools.AddChild(grid);
        return grid;
    }

    private void ShowTools()
    {
        foreach (var child in tools.GetChildren())
        {
            tools.RemoveChild(child);
            child.QueueFree();
        }
        var title = new Label { Text = "Level Builder" };
        title.AddThemeFontSizeOverride("font_size", 40);
        tools.AddChild(title);
        var grid = Grid(2);
        foreach (var (one, name) in new[] { (Tool.Room, "Room"), (Tool.Corridor, "Corridor"), (Tool.Start, "Start"), (Tool.Goal, "Golden book"), (Tool.Key, "Key"), (Tool.Door, "Door"), (Tool.Move, "Move"), (Tool.Erase, "Erase") })
            Pick(grid, name, tool == one, () => tool = one);
        if (tool == Tool.Room)
        {
            Title("Shape");
            var shapes = Grid(2);
            foreach (var one in Shapes)
                Pick(shapes, one switch { RoomShape.Round => "Round", RoomShape.Oval => "Oval", RoomShape.Square => "Square", RoomShape.Cut => "Octagon", RoomShape.Apse => "Apse", RoomShape.Cross => "Cross", _ => "Bent" }, shape == one, () => shape = one);
        }
        if (tool is Tool.Key or Tool.Door)
        {
            Title("Colour");
            var colors = Grid(3);
            foreach (var one in Enum.GetValues<KeyColor>())
                Pick(colors, "", color == one, () => color = one, $"tool_{(tool == Tool.Key ? "key" : "door")}_{one.ToString().ToLowerInvariant()}");
        }
        Title("Place");
        var realms = Grid(2);
        foreach (var (realm, name) in new[] { (Realm.Library, "Library"), (Realm.Cellar, "Cellar"), (Realm.Attic, "Attic"), (Realm.Observatory, "Observatory") })
            Pick(realms, name, draft.Realm == realm, () => Change(() => draft.Realm = realm));
        Title("Size");
        var size = new HSlider { MinValue = Draft.Least, MaxValue = Draft.Most, Step = 1, Value = draft.Size, CustomMinimumSize = new Vector2(0, 40) };
        size.ValueChanged += value =>
        {
            // Never smaller than what is drawn
            draft.Size = Math.Max(value, draft.Nodes.Select(n => Math.Max(n.X, n.Z) + Draft.Rim).DefaultIfEmpty(0).Max());
            size.SetValueNoSignal(draft.Size);
            Refresh();
        };
        tools.AddChild(size);
        tools.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        var actions = Grid(2);
        foreach (var (name, action) in new (string, Action)[] { ("Undo", Undo), ("Redo", Redo), ("Empty", () => Change(() => draft = new Draft { Size = draft.Size, Realm = draft.Realm })), ("Generate", Generate) })
            Pick(actions, name, false, action);
        var ends = Grid(2);
        Pick(ends, "Play", false, TryOut);
        Pick(ends, "Back", false, () => Leave?.Invoke());
    }

    public void EmitLeave() => Leave?.Invoke();

    // ---- Changes ----

    private void Change(Action action)
    {
        string was = draft.ToJson();
        action();
        Remember(was);
    }

    private void Remember(string was)
    {
        string now = draft.ToJson();
        if (now != was)
        {
            undo.Add(was);
            if (undo.Count > MostUndo)
                undo.RemoveAt(0);
            redo.Clear();
            Keep(now);
        }
        Refresh();
    }

    private void Keep(string now)
    {
        if (keepIn == null)
            return;
        try
        {
            File.WriteAllText(keepIn, now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"The drawing is not kept: {e.Message}");
        }
    }

    private void Undo() => Step(undo, redo);

    private void Redo() => Step(redo, undo);

    private void Step(List<string> from, List<string> to)
    {
        if (from.Count == 0)
            return;
        to.Add(draft.ToJson());
        draft = Draft.Read(from[^1]) ?? draft;
        from.RemoveAt(from.Count - 1);
        held = -1;
        Keep(draft.ToJson());
        Refresh();
    }

    private async void Generate()
    {
        if (building)
            return;
        building = true;
        Say("One moment …");
        var realm = draft.Realm;
        int difficulty = draft.Size < 31 ? 0 : draft.Size < 41 ? 1 : 2;
        var made = await System.Threading.Tasks.Task.Run(() => Draft.From(Main.GeneratePlan(difficulty, new Random())));
        building = false;
        if (!IsInsideTree())
            return;
        made.Realm = realm;
        Change(() => draft = made);
        ShowTools();
    }

    private async void TryOut()
    {
        if (building)
            return;
        building = true;
        Say("One moment …");
        var copy = Draft.Read(draft.ToJson());
        string problem = "";
        bool works = await System.Threading.Tasks.Task.Run(() => copy?.Build(out problem) != null);
        building = false;
        if (!IsInsideTree() || !Visible)
            return;
        if (works)
            Play?.Invoke(copy!);
        else
            Say(problem, bad: true);
    }

    private void Save()
    {
        string name = string.Concat(nameField.Text.Trim().Split(Path.GetInvalidFileNameChars())).Trim('.', ' ');
        if (name == "")
        {
            Say("Give your maze a name first", bad: true);
            nameField.GrabFocus();
            return;
        }
        string file = Path.Combine(Editor.Folder, name + ".json");
        if (File.Exists(file) && Read(file) == null)
        {
            Say("There is another file with this name", bad: true); // an old maze of cells, or something else
            return;
        }
        try
        {
            File.WriteAllText(file, draft.ToJson());
            Say(draft.Problem() is { Length: > 0 } problem ? Languages.Say("Saved, but it cannot be played yet: {0}", Tr(problem)) : "Saved");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Say("The file could not be written", bad: true);
        }
    }

    private void ShowFiles()
    {
        files.Clear();
        foreach (string file in Menu.OwnFiles().Where(f => Read(f) != null))
            files.AddItem(Path.GetFileNameWithoutExtension(file));
        if (files.ItemCount == 0)
            Say("No saved mazes yet");
        else
            files.Popup(new Rect2I((Vector2I)GetGlobalMousePosition() - new Vector2I(0, 40 + 34 * files.ItemCount), Vector2I.Zero));
    }

    private void LoadFrom(string file)
    {
        if (Read(file) is not { } loaded)
            return;
        nameField.Text = Path.GetFileNameWithoutExtension(file);
        Change(() => draft = loaded);
        ShowTools();
    }

    private void Say(string text, bool bad = false)
    {
        says.Text = text;
        says.AddThemeColorOverride("font_color", bad ? Skin.Tint("warning") : Wheat);
    }

    private void Refresh()
    {
        string problem = draft.Problem();
        Say(draft.Nodes.Count == 0 ? "Click on the board to put a room there, or drag to choose its size" : problem == "" ? "Ready to play" : problem, bad: problem != "" && draft.Nodes.Count > 0);
        board.QueueRedraw();
    }

    // ---- The board ----

    /// <summary>
    /// For the check.
    /// </summary>
    public Vector2 OnBoardAt(Vector2 at) => On(new(at.X, at.Y));
    public NodePath BoardPath => GetPathTo(board);
    public Draft Drawn => draft;

    private float Scale1 => Math.Min(board.Size.X, board.Size.Y) / (float)draft.Size;
    private Vector2 Corner => (board.Size - Vector2.One * Scale1 * (float)draft.Size) / 2;
    private Vector2 On(Spot at) => Corner + new Vector2((float)at.X, (float)at.Z) * Scale1;
    private Spot Under(Vector2 at) => new((at.X - Corner.X) / Scale1, (at.Y - Corner.Y) / Scale1);

    private Spot Inside(Spot at)
    {
        static double Snapped(double value) => Math.Round(value * 4) / 4;
        return new(Math.Clamp(Snapped(at.X), Draft.Rim, draft.Size - Draft.Rim), Math.Clamp(Snapped(at.Z), Draft.Rim, draft.Size - Draft.Rim));
    }

    private void OnBoard(InputEvent input)
    {
        if (building)
            return;
        if (input is InputEventMouseMotion move)
        {
            pointer = Under(move.Position);
            if (held >= 0 && sizing)
            {
                var node = draft.Nodes[held];
                node.Wide = Math.Clamp(Math.Round(Math.Abs(pointer.X - node.X) * 4) / 4, Draft.LeastRoom, Draft.MostRoom);
                node.Deep = Math.Clamp(Math.Round(Math.Abs(pointer.Z - node.Z) * 4) / 4, Draft.LeastRoom, Draft.MostRoom);
                if (shape == RoomShape.Round)
                    node.Wide = node.Deep = Math.Max(node.Wide, node.Deep);
            }
            else if (held >= 0 && tool == Tool.Move)
                (draft.Nodes[held].X, draft.Nodes[held].Z) = (Inside(pointer).X, Inside(pointer).Z);
            board.QueueRedraw();
            return;
        }
        if (input is not InputEventMouseButton click)
            return;
        pointer = Under(click.Position);
        int under = draft.NodeAt(pointer);
        if (click.Pressed && click.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            // Over a room: larger or smaller, with shift turned; over a corridor: wider
            double by = click.ButtonIndex == MouseButton.WheelUp ? 1 : -1;
            if (under >= 0 && draft.Nodes[under].Shape != null)
                Change(() =>
                {
                    var node = draft.Nodes[under];
                    if (click.ShiftPressed)
                        node.Turn = Math.IEEERemainder(node.Turn + by * Math.PI / 12, 2 * Math.PI);
                    else
                        (node.Wide, node.Deep) = (Math.Clamp(node.Wide + 0.25 * by, Draft.LeastRoom, Draft.MostRoom), Math.Clamp(node.Deep + 0.25 * by, Draft.LeastRoom, Draft.MostRoom));
                });
            else if (draft.WayAt(pointer) is >= 0 and var wide)
                Change(() => draft.Ways[wide].Half = Math.Clamp(draft.Ways[wide].Half + 0.05 * by, 0.6, 1.3));
        }
        else if (click.Pressed && click.ButtonIndex == MouseButton.Right || click.Pressed && click.ButtonIndex == MouseButton.Left && tool == Tool.Erase)
            Change(() => Erase(under));
        else if (click.Pressed && click.ButtonIndex == MouseButton.Left)
            Begin(under);
        else if (!click.Pressed && click.ButtonIndex == MouseButton.Left && held >= 0)
        {
            if (tool == Tool.Corridor)
            {
                int to = under >= 0 ? under : (Inside(pointer) - draft.Nodes[held].At).Length > 0.8 ? draft.AddCrossing(Inside(pointer)) : held;
                draft.AddWay(held, to);
            }
            (held, sizing) = (-1, false);
            Remember(before);
        }
    }

    private void Begin(int under)
    {
        before = draft.ToJson();
        switch (tool)
        {
            case Tool.Room when under < 0 || draft.Nodes[under].Shape == null:
                var at = Inside(pointer);
                if (under < 0)
                    draft.Nodes.Add(new DraftNode { X = at.X, Z = at.Z });
                held = under < 0 ? draft.Nodes.Count - 1 : under; // a crossing becomes a room
                (draft.Nodes[held].Shape, draft.Nodes[held].Wide, draft.Nodes[held].Deep) = (shape, 2.5, shape is RoomShape.Oval or RoomShape.Apse ? 1.75 : 2.5);
                draft.Nodes[held].Tall = false;
                sizing = true;
                break;
            case Tool.Room or Tool.Move:
                held = under;
                break;
            case Tool.Corridor:
                held = under >= 0 ? under : draft.AddCrossing(Inside(pointer));
                break;
            case Tool.Start or Tool.Goal or Tool.Key when under >= 0:
                if (tool == Tool.Start)
                    draft.Start = under;
                else if (tool == Tool.Goal)
                    draft.Goal = under;
                else
                {
                    bool same = draft.Nodes[under].Key == color;
                    foreach (var node in draft.Nodes.Where(n => n.Key == color)) // one key of each colour
                        node.Key = null;
                    draft.Nodes[under].Key = same ? null : color;
                }
                Remember(before);
                break;
            case Tool.Door when draft.WayAt(pointer) is >= 0 and var way:
                draft.Ways[way].Door = draft.Ways[way].Door == color ? null : color;
                Remember(before);
                break;
        }
        board.QueueRedraw();
    }

    private void Erase(int under)
    {
        if (draft.WayAt(pointer) is >= 0 and var door && draft.Ways[door].Door != null && under < 0)
            draft.Ways[door].Door = null;
        else if (under >= 0 && draft.Nodes[under].Key != null)
            draft.Nodes[under].Key = null;
        else if (under >= 0)
            draft.RemoveNode(under);
        else if (draft.WayAt(pointer) is >= 0 and var way)
            draft.Ways.RemoveAt(way);
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (!Visible || nameField.HasFocus() || input is not InputEventKey { Pressed: true, CtrlPressed: true } key)
            return;
        if (key.Keycode == Key.Z && !key.ShiftPressed)
            Undo();
        else if (key.Keycode == Key.Y || key.Keycode == Key.Z)
            Redo();
        else
            return;
        GetViewport().SetInputAsHandled();
    }

    /// <summary>
    /// The outline of a room on the board.
    /// </summary>
    private Vector2[] Outline(Room room) => Enumerable.Range(0, 72).Select(i =>
    {
        var way = new Spot(Math.Cos(i * Math.PI / 36), Math.Sin(i * Math.PI / 36));
        double least = 0, most = room.Reach + 1;
        for (int step = 0; step < 18; step++)
            if ((least + most) / 2 is var half && room.Distance(room.Middle + way * half) < 0)
                least = half;
            else
                most = half;
        return On(room.Middle + way * least);
    }).ToArray();

    private void DrawBoard()
    {
        float unit = Scale1;
        var whole = new Rect2(Corner, Vector2.One * unit * (float)draft.Size);
        board.DrawRect(whole, Ink);
        for (int line = 2; line < draft.Size; line += 2)
        {
            board.DrawLine(On(new(line, 0)), On(new(line, draft.Size)), new Color(1, 1, 1, 0.04f));
            board.DrawLine(On(new(0, line)), On(new(draft.Size, line)), new Color(1, 1, 1, 0.04f));
        }
        board.DrawRect(whole, Frame, filled: false, width: 2);
        foreach (var way in draft.Ways)
        {
            Vector2 from = On(draft.Nodes[way.From].At), to = On(draft.Nodes[way.To].At);
            float half = (float)way.Half * unit;
            board.DrawLine(from, to, Floor, 2 * half);
            board.DrawCircle(from, half, Floor);
            board.DrawCircle(to, half, Floor);
        }
        if (held >= 0 && tool == Tool.Corridor)
            board.DrawLine(On(draft.Nodes[held].At), On(pointer), Floor with { A = 0.5f }, 1.5f * unit);
        foreach (var node in draft.Nodes)
            if (node.Room is { } room)
            {
                var outline = Outline(room);
                board.DrawColoredPolygon(outline, Hall);
                board.DrawPolyline(outline.Append(outline[0]).ToArray(), Frame, 2, antialiased: true);
            }
            else
                board.DrawCircle(On(node.At), 0.18f * unit, Frame);
        void Mark(Spot at, string picture, float size) => board.DrawTextureRect(Load(picture), new Rect2(On(at) - Vector2.One * size * unit / 2, Vector2.One * size * unit), false);
        foreach (var way in draft.Ways.Where(w => w.Door != null))
            Mark((draft.Nodes[way.From].At + draft.Nodes[way.To].At) * 0.5, $"tool_door_{way.Door.ToString()!.ToLowerInvariant()}", 1.5f);
        for (int i = 0; i < draft.Nodes.Count; i++)
        {
            var at = draft.Nodes[i].At;
            if (i == draft.Start)
                Mark(at, "tool_start", 1.8f);
            if (i == draft.Goal)
                Mark(at, "tool_target", 1.8f);
            if (draft.Nodes[i].Key is { } key)
                Mark(at + new Spot(i == draft.Start || i == draft.Goal ? 1 : 0, 0), $"tool_key_{key.ToString().ToLowerInvariant()}", 1.4f);
        }
        if (draft.NodeAt(pointer) is >= 0 and var under && held < 0)
            board.DrawArc(On(draft.Nodes[under].At), 0.5f * unit, 0, Mathf.Tau, 32, new Color("e0b23a"), 2, antialiased: true);
    }
}
