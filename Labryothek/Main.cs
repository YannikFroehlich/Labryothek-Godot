using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The game: a random maze from Labryothek.Core, a player with a lantern, the library ghost and a goal.
/// All rules (maze, ghost, goal) live in the core; this class only shows them and feeds in the player's movement.
/// </summary>
/// <remarks>Started with "-- --check=folder" it walks to the goal by itself, saves screenshots to the folder, prints the
/// frame rate and exits with 1 if it did not arrive. "--seed=5" picks another maze for it, "--poses=1" stops after
/// the pictures of wardrobe and ghost. "--fps=60" limits the frame rate. "--menu=1" checks the menus instead, "--maps=1" walks through all hand-made mazes, "--editor=1" builds and plays one (see Checks.cs). "--settings=1" the settings and the controller. "--quality=0" to 3 sets the graphics, "--difficulty=0" to 2 the maze, "--tower=1" makes it a tower.</remarks>
public partial class Main : Node3D
{
    // Movement
    private const float WalkSpeed = 2.2f, SprintFactor = 1.8f, SneakFactor = 0.5f, PlayerRadius = 0.3f;
    private const float EyeHeight = 0.9f, CrouchDrop = 0.4f, MouseSensitivity = 0.0025f, MaxPitch = 1.3f, PadSpeed = 3;
    private const float StepHeight = 0.7f; // between a slope and the edge of a gallery
    private const float WardrobeLook = 10 * Mathf.Pi / 180; // to each side, up and down: there is no room to turn in there
    public static readonly (int size, int keys)[] Difficulties = { (11, 1), (21, 2), (31, 3) }; // easy, medium, hard
    public static readonly (int floors, int deep, int keys)[] Towers = { (3, 3, 1), (4, 4, 2), (4, 5, 3) };

    public static List<Cell> Generate(int difficulty, bool tower, Random random)
    {
        var (floors, deep, stairKeys) = Towers[difficulty];
        var (size, keys) = Difficulties[difficulty];
        return tower ? Tower.Generate(floors, deep, stairKeys, random) : MazeGenerator.Generate(size, random, locks: keys, halls: MazeGenerator.HallsFor(size));
    }

    private GameLogic game = null!;
    private Dictionary<(int, int), Cell> cells = null!;
    private float x, z, yaw, pitch; // yaw 0 looks north (-Z), positive turns clockwise (as in the core)
    private float ground; // how high the floor is where the player stands
    private bool tower;   // the maze has several floors
    private int shownLevel; // on the minimap
    private bool floors;    // the maze has more than one
    private float crouch, stepPhase, bob, time;
    private bool sneaking, sprinting, wasBlocked, wasLocked;
    private float lean; // sideways shift of the head in cells, - = left; the body (what the ghost sees) stays
    public const float LeanRoll = 0.14f;
    private const float LeanDistance = 0.4f, LeanDrop = 0.06f, HeadRadius = 0.25f; // room for the lantern, too
    private Vector2 Head => new Vector2(x, z) + new Vector2(Mathf.Cos(yaw), Mathf.Sin(yaw)) * lean;

    private readonly Camera3D camera = new() { Fov = 75, Near = 0.05f, Far = 40 };
    private readonly OmniLight3D lantern = new()
    {
        LightColor = new Color(1, 0.8f, 0.55f), OmniRange = 9, OmniAttenuation = 0.8f, ShadowEnabled = true, LightSize = 0.04f,
        LightCullMask = ~PlayerFigure.Layer
    };
    private readonly System.Threading.Tasks.Task furnishing = Elsewhere(() => MazeMesh.Loaded).Unwrap(); // on another core, while everything else starts
    private readonly PlayerFigure hero = new();
    private readonly OmniLight3D heroLight = new() { LightColor = new Color(1, 0.8f, 0.55f), OmniRange = 5, OmniAttenuation = 0.4f, LightCullMask = PlayerFigure.Layer }; // the lantern again, for what is right beside it
    private float heroYaw;    // the body follows the view
    private float torchIn, draught; // 0..1: drawn in because there is no room ahead; how much the air tears at the flame
    private Vector2 torchLag, torchLagSpeed, torchLook; // it has weight: comes after when the view turns
    private float torchInSpeed;
    private float swingPhase; // of the steps, for hand and head: scraping along a wall the feet falter, these do not
    private Vector2 torchPlace, torchGoing;              // where the player was, how it moves
    private float strafing;                              // -1..1, softly
    private readonly FastNoiseLite unrest = new() { Frequency = 1 };
    private (Vector3 At, float Much) grab; // what the left hand holds on to
    private Vector2 walkWay;  // x = right, y = forward
    private Godot.Environment environment = null!;
    private float statusIn;   // seconds until the text at the top is written again
    private Node3D level = new(); // everything that belongs to the current maze
    private MazeMesh maze = null!;
    private Locks locks = null!;
    private readonly HBoxContainer keyIcons = new() { Position = new Vector2(20, 76) }; // one per colour, dim until found
    private Goal goal = null!;
    private float wonTime = -1; // seconds since the player reached the goal; -1 = not yet
    private const float WinSeconds = 1.9f;
    private readonly Minimap minimap = new();
    private Intro? intro;
    private HintPath hint = null!;
    private List<Cell>? hintWay; // null = the hint is off

    private Phantom? figure;          // null = no ghost in this maze
    private GhostFigure? ghostFigure; // the same one for all mazes: it takes a moment to load
    private readonly CaughtScreen caughtScreen = new();
    private int caught; // how often in this maze
    private float caughtTime = -1; // seconds since the ghost caught the player; -1 = not caught
    private float caughtYaw;
    private Vector3 caughtFrom;    // where the ghost stood
    private const float LungeSeconds = 0.22f, CaughtSeconds = 1.4f;

    // It sees you: for a moment it only stands there and screams (your chance to run), then it comes
    private float spotted;         // seconds left of that moment
    private float calmFor;         // seconds until it does that again
    private const float SpottedSeconds = 0.9f, CalmSeconds = 8;
    private float shake;           // of the camera; fades
    private bool deepened;         // the joints between the stones
    private readonly ShaderMaterial lens = new() { Shader = GD.Load<Shader>("res://lens.gdshader") };
    private Vector2 lastLook, sweep, smear; // yaw and pitch of the last frame; how fast the view turns, in radians per second; how far that smears the picture, in screens
    private const float Shutter = 0.007f; // seconds it stays open: how long the picture smears
    private readonly ColorRect lensScreen = new() { MouseFilter = Control.MouseFilterEnum.Ignore };

    private readonly AudioStreamPlayer steps = new() { Bus = Sounds.Effects }, effects = new() { Bus = Sounds.Effects }, doorSound = new() { Bus = Sounds.Effects }, ambience = new() { Bus = Sounds.Ambience }, music = new() { Bus = Sounds.Music, VolumeDb = Silence };
    private const float Silence = -50, MusicDb = -7;
    private readonly AudioStreamPlayer heart = new() { Bus = Sounds.Ghost }, scare = new() { Bus = Sounds.Ghost };
    private readonly FrameRate frameRate = new() { Position = new Vector2(20, 16) };
    private readonly Notice notice = new();
    private readonly Captions captions = new();
    private readonly KeyCaps help = new(20), prompt = new(26); // all keys (an option); what the key for doors and wardrobes does here
    private readonly Touch touch = new();
    private float hideTime = -1, dip, dim; // climbing in or out of a wardrobe; the head ducks; the lantern is turned down inside
    private bool climbingIn;
    private float pace = 1;    // how hard the steps shake the torch: 1 = walking
    private Vector2 torchTilt; // to the right and forward
    private (Vector3 Inside, Vector3 Front, float Yaw, MazeMesh.WardrobeDoors? Doors) hideout; // the wardrobe, or the place under a table (no doors)
    private const float UnderTable = 0.26f; // the eyes there
    private (Vector2 at, float yaw, float pitch) hideFrom;

    /// <summary>
    /// The player's hands are full: a key turns or they climb into a wardrobe.
    /// </summary>
    private bool Busy => locks.Busy || hideTime >= 0;
    private float crawl, crawlRound; // 0..1: on all fours; where the hands are, in rounds
    private float peer; // the head comes closer to the lock while the key turns
    private readonly ColorRect black = new() { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };

    private Options options = null!;
    private Menu menu = null!;
    private readonly CanvasLayer hud = new();
    private readonly Label clock = new() { AnchorLeft = 1, AnchorRight = 1, OffsetLeft = -240, OffsetRight = -20, OffsetTop = 252, HorizontalAlignment = HorizontalAlignment.Center };
    private double played; // seconds in this maze, without the pauses
    private bool backdrop;     // behind the main menu: nobody plays, the view just hangs in a corridor
    private float backdropYaw;

    private string? mapFile;   // the own maze being played; null = a generated one or a test run
    private string? drawing;   // what it was built from
    private List<Cell>? testMaze; // tried out from the level builder
    private Draft? testDraft;     // the same, drawn in free shapes
    private Editor editor = null!;
    private PlanEditor planEditor = null!;
    private bool InMenu => menu.Visible || editor.Visible || planEditor.Visible;
    private string? MapName => Path.GetFileNameWithoutExtension(mapFile);
    private string RecordName => fixedRecord ?? (mapFile != null && mapFile == menu.OwnFile ? Menu.FileRecord(mapFile) : MapName ?? (plan != null ? PlanRecord((int)options["difficulty"], tower, Realm) : $"{(tower ? "tower" : "plan")}{options["difficulty"]:0}"));

    private MapCode? code; // of a generated maze
    private string? fixedRecord; // the best time of a daily maze or one by code

    /// <summary>
    /// The towers of cells had best times of their own.
    /// </summary>
    /// <remarks>With the riddles the larger mazes take longer: they start anew, too.</remarks>
    public static string PlanRecord(int difficulty, bool tower, Realm realm = Realm.Library) => tower ? $"plantower{difficulty}" : $"plan{difficulty}{(difficulty > 0 ? "-riddle" : "")}{(realm == Realm.Library ? "" : $"-{realm}".ToLowerInvariant())}";

    private Discord? discord; // not in the checks
    private double discordIn;

    /// <summary>
    /// The line below "Playing Labryothek".
    /// </summary>
    private string Doing => Languages.Say(backdrop || editor.Visible || planEditor.Visible ? "Main menu" : learning ? "Tutorial" : code is { } known ?
        $"{new[] { "Easy", "Medium", "Hard" }[known.Difficulty]} {(known.Tower ? "tower" : "maze")}" : "Own maze");

    private string? checkFolder;
    private bool autopilot;    // the check that walks by itself (not the one of the menus or the maps)
    private int shotAgo;
    private float doorAt = -1;    // when the last door began to open
    private bool keyShot, lockHolds, hintFollows = true;
    private int hintsShown, goalShot, doorsOpened;
    private readonly List<double> checkTimes = new(); // of every frame while walking, in ms
    private bool ghostShot;

    public override void _Ready()
    {
        checkFolder = Argument("check");
        autopilot = checkFolder != null && new[] { "menu", "maps", "editor", "settings", "icons", "examples", "only" }.All(c => Argument(c) == null);
        Sounds.CreateBuses();
        Dice();

        AddChild(new WorldEnvironment
        {
            Environment = environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = Colors.Black,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.45f, 0.5f, 0.65f),
                AmbientLightEnergy = Ambient,
                TonemapMode = Godot.Environment.ToneMapper.Agx,
                GlowEnabled = true,
                SsaoEnabled = true,
                SdfgiCascades = 4,
                SdfgiMinCellSize = 0.08f,
                SdfgiUseOcclusion = true,
                SsrFadeIn = 0.15f,
                SsrFadeOut = 2,
                VolumetricFogEnabled = true,
                VolumetricFogDensity = Mist,
                VolumetricFogLength = 14
            }
        });

        AddChild(lantern);
        AddChild(hero);
        lantern.AddChild(heroLight);
        AddChild(camera);
        foreach (var player in new[] { steps, effects, doorSound, ambience, heart, scare, chime, music, wet })
            AddChild(player);
        AddChild(drip);
        ambience.Stream = Sounds.Loop("room");
        ambience.VolumeDb = -8;
        music.Stream = Sounds.Song("menu_music");
        ambience.Play();
        heart.Stream = Sounds.Loop("heartbeat");
        heart.VolumeDb = -80;
        heart.Play();
        AudioServer.AddBusEffect(0, new AudioEffectHardLimiter { CeilingDb = -1 }); // loud, but never painful

        CreateMood();
        lensScreen.Material = lens;
        lensScreen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var lensLayer = new CanvasLayer { Layer = 0 }; // below everything that is written on the screen
        AddChild(lensLayer);
        lensLayer.AddChild(lensScreen);
        AddChild(hud);
        black.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        foreach (var control in new Control[] { black, touch, frameRate, keyIcons, minimap, clock, notice })
            hud.AddChild(control);
        touch.Prompt = prompt;
        touch.Turned += way =>
        {
            if (!Busy && wonTime < 0)
                Look(way * TextScale * Touch.Turning * options["mouse"], options["invertmouse"] > 0);
        };
        GetTree().QuitOnGoBack = false; // of Android: goes back in the menu instead
        hud.AddChild(caughtScreen);
        Sounds.Heard = captions.Hear;
        foreach (var (caps, above, side) in new (Control, int, Control.SizeFlags)[] { (help, 20, Control.SizeFlags.ShrinkBegin), (prompt, 130, Control.SizeFlags.ShrinkCenter), (lessonCaps, 130, Control.SizeFlags.ShrinkCenter), (captions, 235, Control.SizeFlags.ShrinkCenter) })
        {
            var place = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; // keeps them in place whatever they say
            place.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            place.AddThemeConstantOverride("margin_left", 20);
            place.AddThemeConstantOverride("margin_right", 20);
            place.AddThemeConstantOverride("margin_bottom", above);
            (caps.SizeFlagsHorizontal, caps.SizeFlagsVertical) = (side, Control.SizeFlags.ShrinkEnd);
            place.AddChild(caps);
            hud.AddChild(place);
        }

        if (OS.HasFeature("mobile") && DisplayServer.GetDisplaySafeArea() is { Size.X: > 0 } free)
        {
            int wide = DisplayServer.WindowGetSize().X;
            KeepFree(Math.Max(free.Position.X, wide - free.End.X) * GetViewport().GetVisibleRect().Size.X / wide);
        }

        options = new Options(checkFolder == null ? Options.SettingsFile : null);
        if (checkFolder != null)
        {
            options["vsync"] = 0; // measure what the PC can do
            if (Argument("fps") is { } most) // or spare it
                options["fpslimit"] = Math.Max(0, Array.IndexOf(Options.FpsLimits, int.Parse(most)));
            options.SetText("options", "language", Argument("language") ?? "en"); // not that of the PC
        }
        Languages.Load();
        Languages.Apply(options);
        if (Argument("quality") is { } asked)
            options["graphics"] = int.Parse(asked);
        if (Argument("difficulty") is { } level)
            options["difficulty"] = int.Parse(level);
        if (Argument("ghost") is { } who)
            options["ghost"] = int.Parse(who);
        if (Argument("tower") != null)
            options["own"] = 2;
        ApplyOptions();
        ApplyWindow();
        if (options.Ghosts is not (Haunting.Asleep or Haunting.Balthasar))
            Figure.Prepare("geist");
        options.Changed += changed =>
        {
            ApplyOptions();
            if (changed is "fullscreen" or "size" or "screen")
                ApplyWindow();
        };

        try
        {
            Directory.CreateDirectory(Editor.Folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"No folder for own mazes: {e.Message}"); // the list stays empty
        }
        menu = new Menu(options);
        if (options["own"] == 4 && menu.Fixed == null) // the code is of an older version
            options["own"] = 0;
        menu.Start += () =>
        {
            if (Together)
                BeginTogether();
            else if (backdrop && !menu.Testing && !learning && made == Wanted)
            {
                // The maze behind the menu is the one that was asked for
                backdrop = false;
                        figure?.Forget();
                secondFigure?.Forget();
                PutPlayerAtStart();
                SayWhatToDo();
                Uncover(Play);
            }
            else
            {
                DropKept();
                Load(Play, test: testMaze, learn: learning, draft: testDraft);
            }
        };
        menu.Resume += Resume;
        menu.Learn += Learn;
        menu.Again += () => Load(Play, mapFile, testMaze, draft: testDraft);
        menu.Continue += () =>
        {
            Play();
            TellReady();
        };
        menu.ToMain += () =>
        {
            bool tested = testMaze != null, drawn = testDraft != null;
            Disconnect();
            menu.Tell(-1);
            Load(() =>
            {
                ShowBackdrop();
                if (tested)
                    menu.Visible = !(editor.Visible = true);
                else if (drawn)
                    menu.Visible = !(planEditor.Visible = true);
            });
        };
        // The older checks still build with cells
        menu.Build += () => menu.Visible = !(checkFolder != null && Argument("plan") == null ? editor.Visible = true : planEditor.Visible = true);
        menu.Quit += () => GetTree().Quit();
        Skin.Point();
        var written = (Theme)menu.Theme.Duplicate(); // on the maze, not on the menu's shade
        written.SetColor("font_color", "Label", Skin.Tint("hud_text"));
        foreach (var control in hud.GetChildren().OfType<Control>())
        {
            control.Theme = written;
            if (control != touch)
                control.MouseBehaviorRecursive = Control.MouseBehaviorRecursiveEnum.Disabled; // no finger gets caught on what is only written there
        }
        var menuLayer = new CanvasLayer();
        AddChild(menuLayer);
        menuLayer.AddChild(menu);
        editor = new Editor(checkFolder == null ? ProjectSettings.GlobalizePath("user://draft.json") : null, menu.Theme);
        editor.Leave += () =>
        {
            editor.Visible = false;
            menu.Open(Menu.Page.Main);
        };
        editor.Play += maze => Load(Play, test: maze);
        menuLayer.AddChild(editor);
        planEditor = new PlanEditor(checkFolder == null ? ProjectSettings.GlobalizePath("user://plan-draft.json") : null, menu.Theme);
        planEditor.Leave += () =>
        {
            planEditor.Visible = false;
            menu.Open(Menu.Page.Main);
        };
        planEditor.Play += draft => Load(Play, draft: draft);
        menuLayer.AddChild(planEditor);
        CreateTogether();
        var loadingLayer = new CanvasLayer { Layer = 2 }; // over everything
        AddChild(loadingLayer);
        loadingLayer.AddChild(loading);
        loading.Theme = menu.Theme;
        if (checkFolder == null || Argument("only") == "intro")
            loadingLayer.AddChild(intro = new Intro(() => Loading && tour == null, menu.Theme));
        editor.VisibilityChanged += () =>
        {
            if (editor.Visible)
                editor.View.Enter(environment);
            else
            {
                editor.View.Visible = false;
                camera.MakeCurrent();
            }
        };

        Input.JoyConnectionChanged += (_, connected) =>
        {
            if (!connected && Controls.UsingPad)
                Interrupt();
        };

        if (autopilot)
        {
            NewMaze();
            Play();
            return;
        }
        if (checkFolder == null)
        {
            if (!OS.HasFeature("mobile")) // there it cannot be told
                menu.Friends = discord = new Discord("1585783911492096044");
            if (!menu.Welcomed)
                ChoosePreset();
            menu.Visible = false;
            Load(() =>
            {
                ShowBackdrop();
                if (!menu.Welcomed)
                    menu.ShowWelcome(0);
            });
            return;
        }
        ShowMainMenu();
        if (Argument("only") != null)
            CheckOnly(Argument("only")!);
        else if (Argument("icons") != null)
            TakeIcons();
        else if (Argument("examples") != null)
        {
            Menu.DrawExamples(Argument("examples")!);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            menu.Open(Menu.Page.NewGame);
            GD.Print($"the page to choose a maze: {watch.ElapsedMilliseconds} ms");
            GetTree().Quit();
        }
        else if (Argument("maps") != null)
            CheckMaps();
        else if (Argument("editor") != null)
            CheckEditor();
        else if (Argument("settings") != null)
            CheckSettings();
        else if (checkFolder != null)
            CheckMenu();
    }

    private void Play()
    {
        menu.Visible = editor.Visible = planEditor.Visible = false;
        hud.Visible = true;
        if (checkFolder == null) // the check never takes the mouse
            Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void Pause() => OpenMenu(Menu.Page.Pause);

    /// <summary>
    /// Something came between the player and the game.
    /// </summary>
    private void Interrupt()
    {
        if (!InMenu && !Loading && wonTime < 0)
            Pause();
    }

    private void OpenMenu(Menu.Page page)
    {
        if (page == Menu.Page.Pause)
            Keep();
        hud.Visible = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        menu.Open(page);
    }

    /// <summary>
    /// The main menu, in front of the longest corridor of a new maze.
    /// </summary>
    private void ShowMainMenu()
    {
        NewMaze();
        ShowBackdrop();
    }

    private void ShowBackdrop()
    {
        backdrop = true;
        if (plan != null)
        {
            var (from, view) = plan.Corridors.Select(c => c.Line[c.Line.Count / 2]).Select(s => (s, LongestView(s)))
                .MaxBy(v => (Flat(v.s, v.Item2.Yaw), v.Item2.Far)); // on stairs the figures would stand in the steps
            (x, z, backdropYaw) = ((float)from.X, (float)from.Z, view.Yaw);
        }
        int longest = plan != null ? 99 : 0;
        foreach (var cell in game.Map.Where(game.IsPassable))
            foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
            {
                int length = 0;
                while (cells.TryGetValue((cell.X + (length + 1) * dx, cell.Y + (length + 1) * dy), out var next) && game.IsPassable(next) && next.Stairs == null && cell.Stairs == null && next.Level == cell.Level)
                    length++;
                if (length > longest)
                    (longest, x, z, backdropYaw) = (length, cell.X + 0.5f, cell.Y + 0.5f, Mathf.Atan2(dx, -dy));
            }
        OpenMenu(Menu.Page.Main);
    }

    /// <summary>
    /// Whether the floor stays level from here to where the figures of the main menu stand.
    /// </summary>
    private bool Flat(Core.Spot from, float way) => Enumerable.Range(1, 10).All(i =>
        Mathf.IsEqualApprox(FloorAt((float)from.X + Mathf.Sin(way) * i * 0.3f, (float)from.Z - Mathf.Cos(way) * i * 0.3f), FloorAt((float)from.X, (float)from.Z)));

    /// <summary>
    /// The view sways a little, and far down the corridor something listens.
    /// </summary>
    private void AnimateBackdrop(float dt)
    {
        yaw = backdropYaw - 0.22f + 0.05f * Mathf.Sin(time * 0.3f); // the corridor lies beside the menu
        // The player's figure stands to the right, half turned to the viewer
        var turn = new Basis(Vector3.Up, -backdropYaw);
        hero.Visible = true;
        hero.FirstPerson = false;
        (hero.Position, hero.Rotation) = (new Vector3(x, ground, z) + turn * new Vector3(0.23f, 0, -1.12f), new Vector3(0, -backdropYaw + Mathf.Pi - 0.3f - hero.TurnedAway, 0));
        hero.Idle(dt, camera.Position, figure == null ? null : new Vector3(x, ground + EyeHeight, z) + turn * new Vector3(-0.2f, 0, -2.1f));
        if (figure == null)
            return;
        figure.Visible = true;
        figure.Animate(dt, new Vector3(x, ground, z) + turn * new Vector3(-0.2f, 0, -2.1f), backdropYaw + Mathf.Pi, GhostMood.Listening);
    }

    /// <summary>
    /// Everything but the window: that one only when it was asked for, so a window the player dragged stays as it is.
    /// </summary>
    private void ApplyOptions()
    {
        Controls.Apply(options);

        environment.AdjustmentEnabled = options["brightness"] != 1 || options["contrast"] != 1 || options["saturation"] * Skin.Number("saturation") != 1;
        environment.AdjustmentBrightness = options["brightness"];
        environment.AdjustmentContrast = options["contrast"];
        environment.AdjustmentSaturation = options["saturation"] * Skin.Number("saturation");
        var vsync = (Argument("hidden") != null ? 0 : options["vsync"]) switch { 0 => DisplayServer.VSyncMode.Disabled, 1 => DisplayServer.VSyncMode.Enabled, _ => DisplayServer.VSyncMode.Adaptive };
        if (DisplayServer.WindowGetVsyncMode() != vsync)
            DisplayServer.WindowSetVsyncMode(vsync);
        Engine.MaxFps = Options.FpsLimits[(int)options["fpslimit"]];

        lens.SetShaderParameter("film", options["film"]);
        lens.SetShaderParameter("gamma", options["gamma"]);
        environment.VolumetricFogEnabled = mistPlace.Visible = options["fog"] > 0;
        int cells = options["fog"] > 1 ? 96 : 64; // finer shafts of light
        RenderingServer.EnvironmentSetVolumetricFogVolumeSize(cells, cells);
        environment.SsaoEnabled = options["ssao"] > 0;
        // In half the size: next to the textures nobody sees the difference, and it takes less than half the time
        RenderingServer.EnvironmentSetSsaoQuality(options["ssao"] > 1 ? RenderingServer.EnvironmentSsaoQuality.High : RenderingServer.EnvironmentSsaoQuality.Medium, true, 0.5f, 2, 50, 300);
        RenderingServer.GISetUseHalfResolution(true);
        environment.SsilEnabled = options["ssil"] > 0; // light that comes back from what it falls on
        environment.GlowEnabled = options["glow"] > 0;
        ApplyAir();
        environment.SdfgiEnabled = options["ssil"] > 1; // and from the whole room, even from behind
        environment.SsrEnabled = options["reflect"] > 0;
        if (options["relief"] > 0 || deepened) // or it would wait for the surfaces
            MazeMesh.Deepen(deepened = options["relief"] > 0);
        int shadows = (int)options["shadows"], fsr = (int)options["fsr"], smooth = fsr == 2 ? 0 : (int)options["aa"]; // FSR 2 smooths the edges itself
        lantern.ShadowEnabled = shadows >= 0; // it takes a picture of the maze for each of its six sides
        lantern.LightSize = shadows > 1 ? 0.04f : 0; // shadows that get softer with distance
        RenderingServer.PositionalSoftShadowFilterSetQuality(shadows switch
        {
            <= 0 => RenderingServer.ShadowQuality.Hard, 1 => RenderingServer.ShadowQuality.SoftLow,
            2 => RenderingServer.ShadowQuality.SoftMedium, _ => RenderingServer.ShadowQuality.SoftHigh
        });
        var view = GetViewport();
        view.ScreenSpaceAA = smooth == 1 ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Disabled;
        view.UseTaa = smooth == 5;
        view.Msaa3D = smooth switch { 2 => Viewport.Msaa.Msaa2X, 3 => Viewport.Msaa.Msaa4X, 4 => Viewport.Msaa.Msaa8X, _ => Viewport.Msaa.Disabled };
        view.Scaling3DMode = fsr switch { 1 => Viewport.Scaling3DModeEnum.Fsr, 2 => Viewport.Scaling3DModeEnum.Fsr2, _ => Viewport.Scaling3DModeEnum.Bilinear };
        view.FsrSharpness = 2 * (1 - options["sharp"]); // there 0 is the sharpest
        ApplySpeed();

        foreach (var (bus, name) in new[] { ("Master", "volume"), (Sounds.Ambience, "ambience"), (Sounds.Effects, "effects"), (Sounds.Ghost, "voices"), (Sounds.Interface, "interface"), (Sounds.Music, "music") })
            AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex(bus), Mathf.LinearToDb(Math.Max(0.0001f, options[name])));
        string device = options.Text("audio", "device") ?? "Default";
        if (!AudioServer.GetOutputDeviceList().Contains(device)) // unplugged
            device = "Default";
        if (AudioServer.OutputDevice != device)
            AudioServer.OutputDevice = device;

        if (GetWindow().ContentScaleFactor != TextScale)
            GetWindow().ContentScaleFactor = TextScale;
        captions.Visible = options["captions"] > 0;
        minimap.Visible = options["minimap"] > 0;
        clock.Visible = options["clock"] > 0;
        frameRate.Visible = options["fps"] > 0;
        touch.Arrange(options["touchsize"], options["touchalpha"]);
        foreach (var lighter in lighters)
            lighter.Visible = BurnsDown;
        statusIn = 0;
    }

    /// <summary>
    /// Larger texts, and everything around them: there is room for less. A movement of the mouse or a finger counts less then.
    /// </summary>
    private float TextScale => 1 + 0.15f * options["textsize"];

    /// <summary>
    /// Moves away from both sides of the screen what lies there: a phone has its camera in it, on the one side or, turned round, on the other.
    /// </summary>
    private void KeepFree(float edge)
    {
        touch.Edge = edge;
        foreach (var control in new Control[] { frameRate, keyIcons, minimap, clock })
        {
            control.OffsetLeft += edge * (1 - 2 * control.AnchorLeft);
            control.OffsetRight += edge * (1 - 2 * control.AnchorRight);
        }
    }

    private void ApplyWindow()
    {
        if (OS.HasFeature("mobile"))
            return; // always the whole screen
        if (Argument("hidden") != null) // a check beside other work: off the screen, as fast as it can
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, true); // or it cannot be larger than the screen
            int tall = int.Parse(Argument("tall") ?? "900");
            DisplayServer.WindowSetSize(new(int.Parse(Argument("wide") ?? $"{tall * 16 / 9}"), tall));
            DisplayServer.WindowSetPosition(new(-20000, -20000));
            return;
        }
        int screen = (int)options["screen"];
        if (screen < 0 || screen >= DisplayServer.GetScreenCount())
            screen = DisplayServer.GetPrimaryScreen();
        if (DisplayServer.WindowGetCurrentScreen() != screen)
            DisplayServer.WindowSetCurrentScreen(screen);

        var mode = options["fullscreen"] switch { 0 => DisplayServer.WindowMode.Windowed, 1 => DisplayServer.WindowMode.Fullscreen, _ => DisplayServer.WindowMode.ExclusiveFullscreen };
        if (DisplayServer.WindowGetMode() != mode)
            DisplayServer.WindowSetMode(mode);
        if (mode != DisplayServer.WindowMode.Windowed)
            return;
        var room = DisplayServer.ScreenGetUsableRect(screen);
        var size = Options.Sizes[(int)options["size"]].Min(room.Size);
        if (DisplayServer.WindowGetSize() == size)
            return;
        DisplayServer.WindowSetSize(size);
        DisplayServer.WindowSetPosition(room.Position + (room.Size - size) / 2);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut || what == NotificationApplicationFocusIn)
            AudioServer.SetBusMute(0, what == NotificationApplicationFocusOut && options?["mute"] > 0);
        else if (what == NotificationApplicationPaused && IsNodeReady()) // only on phones and tablets: into the background, where the engine stands still and is silent
        {
            Interrupt();
            slowFor = -2; // afterwards the pictures per second are wrong for a moment
            Mods.Watch(false);
        }
        else if (what == NotificationApplicationResumed)
            Mods.Watch(true);
    }

    /// <param name="strength">0 to 1.</param>
    private void Rumble(float strength, float seconds)
    {
        if (Controls.Touching)
            Buzz(strength * options["vibration"], seconds);
        else if (Controls.UsingPad && options["vibration"] > 0)
            foreach (int pad in Input.GetConnectedJoypads())
                Input.StartJoyVibration(pad, strength * options["vibration"], strength * strength * options["vibration"], seconds);
    }

    private const float LeastBuzz = 0.1f; // weaker nobody feels it; and a phone that only knows on and off would shake as hard as ever
    private static (float Strength, ulong Until) buzzing;

    /// <summary>
    /// The phone itself vibrates. Each time ends the one before, so a weaker one does not cut off a stronger one.
    /// </summary>
    public static void Buzz(float strength, float seconds)
    {
        ulong now = Time.GetTicksMsec();
        if (strength < LeastBuzz || now < buzzing.Until && strength < buzzing.Strength)
            return;
        buzzing = (strength, now + (ulong)(seconds * 1000));
        Input.VibrateHandheld((int)(seconds * 1000), Math.Min(1, strength));
    }

    public static string? Argument(string name) =>
        OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith($"--{name}="))?[(name.Length + 3)..];

    /// <param name="map">The file of a maze; null = whatever is chosen in the menu.</param>
    /// <param name="test">A maze from the level builder to try out instead.</param>
    /// <param name="learn">The tutorial.</param>
    /// <remarks>All at once, for the checks; the game takes it piece by piece (<see cref="Load"/>).</remarks>
    private void NewMaze(string? map = null, List<Cell>? test = null, bool learn = false, Draft? draft = null)
    {
        foreach (int _ in MakeMaze(map, test, learn, draft)) { }
    }

    /// <summary>
    /// Makes a maze in pieces that take a few milliseconds each, so something can move on the screen meanwhile.
    /// </summary>
    private IEnumerable<int> MakeMaze(string? map, List<Cell>? test, bool learn, Draft? draft = null)
    {
        if (!counted && game != null)
            CountRun(won: false);
        (counted, partnerWon) = (false, false);
        made = Wanted;
        var left = resuming;
        resuming = null;

        (testMaze, testDraft) = (test, draft);
        menu.Testing = test != null || draft != null;
        menu.Learning = learning = learn;
        mapFile = left != null ? left.File : test != null || draft != null || learn ? null : map ?? (options["own"] == 1 && menu.Fixed == null ? menu.OwnFile : null);
        var sketch = left != null ? Draft.Read(left.Drawing ?? "") : draft ?? (mapFile != null ? PlanEditor.Read(mapFile) : null);
        drawing = sketch?.ToJson();
        var sketching = System.Threading.Tasks.Task.Run(() => sketch?.Build(out _));
        while (!Done(sketching))
            yield return 0;
        var drawn = sketching.Result;
        drawnRealm = sketch?.Realm ?? Realm.Library;
        if (left?.Maze == null && drawn == null)
            left = null;
        // A file that got lost or damaged since it was chosen: a generated maze instead
        var chosen = learn ? Tutorial.Map() : test ?? (mapFile != null && Editor.LoadMaze(mapFile, out string problem) is { } loaded && problem == "" ? loaded : null);
        if (chosen == null && drawn == null)
            mapFile = null;
        // A daily maze or one by code, or a new one; the checks always get the same
        code = chosen != null || drawn != null ? null : left?.Maze ?? menu.Fixed ?? (checkFolder == null ? MapCode.New(options["own"] == 2, (int)options["difficulty"], new Random(), (Realm)options["realm"]) : new(options["own"] == 2, (int)options["difficulty"], int.Parse(Argument("seed") ?? "3"), High: Argument("realm") == "3"));
        fixedRecord = left != null ? left.Record : code != null && menu.Fixed != null ? menu.FixedRecord((int)options["difficulty"]) : null;
        var random = code is { } known ? new Random(known.Seed) : new Random();
        int difficulty = code?.Difficulty ?? (int)options["difficulty"];
        tower = code?.Tower == true;
        menu.Code = code;
        // The older checks play in cells, "--plan=star" (or any other word) in a free ground plan
        bool free = chosen == null && drawn == null && (checkFolder == null || Argument("plan") != null || Argument("scores") != null || menu.Shared != null || menu.Story != null || left != null), high = tower;
        var thinking = System.Threading.Tasks.Task.Run(() =>
        {
            var plan = drawn != null ? drawn : !free ? null : high ? GenerateTowerPlan(difficulty, random) : GeneratePlan(difficulty, random);
            if (code is { } its)
                plan?.Dress(its);
            var cells = plan != null ? CellsOf(plan) : chosen ?? Generate(difficulty, high, random);
            if (plan != null)
                left?.ApplyTo(plan);
            return (plan, cells);
        });
        while (!Done(thinking) || !Done(furnishing))
            yield return 0;
        plan = thinking.Result.plan;
        planWay.Clear();
        if (plan != null)
            chosen = thinking.Result.cells;
        game = new GameLogic(thinking.Result.cells, furnished: plan == null) { UnlockByHand = true, TakeKeysByHand = true };
        foreach (var color in left?.Keys ?? Array.Empty<KeyColor>())
            game.TakeKey(color); // nobody listens yet: without sound and notice
        cells = game.Map.ToDictionary(c => (c.X, c.Y));
        floors = plan?.Storeys.Count > 1 || game.Map.Any(c => c.Level > 0);
        var haunting = learn ? Haunting.Asleep : options.Ghosts;
        game.Ghost = haunting == Haunting.Asleep ? null : plan != null ? Ghost.Create(game, plan, random, haunting == Haunting.Tilda, haunting == Haunting.Balthasar) : Ghost.Create(game, random, haunting == Haunting.Tilda, haunting == Haunting.Balthasar);
        second = haunting == Haunting.Nightmare && plan != null ? Ghost.Create(game, plan, random, blind: true) : null;
        run = left?.Run ?? new Run { Tower = tower, Difficulty = difficulty, Ghosts = haunting, Realm = Realm, Daily = options["own"] == 3 && menu.Chapter < 0 };
        backdrop = sneaking = sprinting = false;
        (played, caught) = countedBefore = (run.Seconds, run.Caught);
        kept = left != null;
        caughtScreen.Stop();

        yield return 0;
        level.QueueFree();
        level = new Node3D();
        AddChild(level);
        yield return 0;
        var building = System.Diagnostics.Stopwatch.StartNew();
        foreach (int part in BuildMaze(generated: chosen == null))
            yield return part;
        buildTime = building.ElapsedMilliseconds;
        taking = -1;
        yield return 0;
        locks = plan != null ? new Locks(game, plan, maze.Nooks) : new Locks(game, maze.Nooks);
        level.AddChild(locks);
        locks.DoorOpens += place =>
        {
            doorSound.Vary("door_open"); // of its own: a bump or a key right after it would cut it off
            Rumble(0.3f, 0.2f);
            ShowHint(hintWay != null); // the map shows the open door
            TellDoor(plan?.Doors.MinBy(d => (d.At - new Spot(place.X, place.Z)).Length));
            Noise(place.X, place.Z, Ghost.DoorNoise);
        };
        locks.KeyTurns += () => effects.Vary("door_unlock");
        game.KeyCollected += color =>
        {
            locks.Take(color);
            TellKey(color);
            effects.Play("key_found");
            if (!told)
                Noise(x, z, Ghost.KeyNoise);
            notice.Show($"{color} key", $"Opens every {ColorName(color)} door", Picture($"key_{ColorName(color)}"), KeyLight(color), to: keyIcons.GetNode<Control>(color.ToString()));
            ShowHint(false); // it led here and is used up; H shows the next part
        };
        foreach (var icon in keyIcons.GetChildren())
        {
            keyIcons.RemoveChild(icon);
            icon.QueueFree();
        }
        foreach (var color in game.Map.Where(c => c.Type == CellType.Key).Select(c => c.KeyColor).Concat(plan?.Keys.Select(k => k.Color) ?? Array.Empty<KeyColor>()).Distinct().Order())
            keyIcons.AddChild(new TextureRect
            {
                Name = color.ToString(), Texture = Picture($"key_{ColorName(color)}"), CustomMinimumSize = new Vector2(76, 76),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Modulate = new Color(1, 1, 1, game.HasKey(color) ? 1 : 0.2f)
            });

        var end = game.Map.First(c => c.Type == CellType.End);
        yield return 0;
        goal = new Goal { Position = plan != null ? new Vector3((float)plan.Goal.X, (float)plan.FloorAt(plan.Goal.X, plan.Goal.Z), (float)plan.Goal.Z) : new Vector3(end.X + 0.5f, end.Level * Cell.LevelHeight, end.Y + 0.5f) };
        level.AddChild(goal);
        wonTime = -1;

        yield return 0;
        hint = new HintPath();
        level.AddChild(hint);
        ShowHint(false);

        yield return 0;
        CreateGhosts();
        yield return 0;
        PutPlayerAtStart();
        yield return 0;
        LayLighters();
        LayPage();
        LayRiddle();
        if (left != null)
            GoOnWith(left);
        DressRealm();
        yield return 0;
        StartLessons();
        SayWhatToDo();
        while (!Figure.Settle())
            yield return 0;
    }

    /// <summary>
    /// The subtitles for what sounds without a pause.
    /// </summary>
    private void HearOn()
    {
        foreach (var its in new[] { figure, secondFigure }.OfType<Phantom>())
            if (its.Murmur is { } murmur)
                captions.Hear(murmur, its.Position, 9);
        if (!goal.Taken)
            captions.Hear("goal_hum", goal.Eye, 7);
        if (heart.VolumeDb > -12)
            captions.Hear("heartbeat", null, 0);
    }

    private void SayWhatToDo()
    {
        if (learning)
            notice.Stop();
        else if (plan?.Homewards == true)
            notice.Show("You have the golden book", "Carry it back to where you came in", Picture("tool_target"), KeyLight(KeyColor.Gold));
        else
            notice.Show("Find the golden book", Nightmare ? "Ansgar and Tilda are both awake" : game.Ghost?.Blind == true ? "Tilda is blind, but she hears every step" : game.Ghost?.Clockwork == true ? "Balthasar only moves while nobody looks at him" : tower ? "It lies at the very top of the tower" : game.Map.Any(c => c.Type == CellType.Door) || plan?.Doors.Count > 0 ? "Its doors need a key" : "It lies somewhere in the dark", Picture("tool_target"), KeyLight(KeyColor.Gold));
    }

    /// <summary>
    /// Shows the way from the player to the next key or the goal, on the floor and on the minimap, or hides it.
    /// </summary>
    private void ShowHint(bool on)
    {
        if (plan != null)
        {
            hintWay = on ? new() : null;
            LayPlanHint(on);
            return;
        }
        hintWay = on ? game.GetPathToGoal() : null;
        var here = cells[(game.Player.X, game.Player.Y)];
        hint.Lay(here, hintWay);
        minimap.Paint(game, hintWay, shownLevel = here.Level);
    }

    private static string ColorName(KeyColor color) => color.ToString().ToLowerInvariant();

    private static Color KeyLight(KeyColor color) => new(color switch { KeyColor.Blue => "5aa0ff", KeyColor.Purple => "b26bff", _ => "ffc24a" });

    private static Texture2D Picture(string name) => ImageTexture.CreateFromImage(Sounds.Picture(name));

    private void PutPlayerAtStart()
    {
        (x, z) = (game.Player.X + 0.5f, game.Player.Y + 0.5f);
        pitch = lean = dip = 0;
        hideTime = -1;
        crawl = 0;
        foreach (var wardrobe in maze.Wardrobes.Values)
            wardrobe.Doors.Open = false;
        yaw = game.StartFacing(cells[(game.Player.X, game.Player.Y)]) * Mathf.Pi / 2;
        if (plan != null)
            (x, z, yaw) = ((float)plan.Start.X, (float)plan.Start.Z, LongestView(plan.Start).Yaw);
    }

    public override void _ExitTree()
    {
        Mods.Watch(false);
        discord?.Dispose();
        Keep();
        if (!counted && game != null)
            CountRun(won: false);
        while (elsewhere > 0) // they would go on with an engine that is gone
        {
            OS.DelayMsec(2);
            RenderingServer.ForceSync();
        }
        // Godot hangs if it ends while work of its own still stands in line, such as the pipelines of new things: this one is the last in that line
        WorkerThreadPool.WaitForTaskCompletion(WorkerThreadPool.AddTask(Callable.From(() => { })));
        // Lights and meshes outside of the tree: one left over, and Godot crashes now and then while it takes the renderer down
        making?.Dispose();
        foreach (var one in new Node?[] { ghostFigure, secondGhostFigure, brassFigure, level, partner.Light, partner.Figure }.Concat(Figure.Unused))
            if (IsInstanceValid(one) && one!.GetParent() == null)
                one.Free();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (wonTime >= 0 || Loading)
            return; // nothing interrupts that
        if (input is InputEventMouseMotion motion && !InMenu && !Busy && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            Look(motion.Relative * TextScale * MouseSensitivity * options["mouse"], options["invertmouse"] > 0);
            return;
        }
        if (!Controls.Fresh)
            return;
        bool escape = input is InputEventKey { PhysicalKeycode: Key.Escape or Key.Back }; // always works, whatever the other keys are
        if (input.IsActionPressed("fullscreen"))
        {
            options["fullscreen"] = options["fullscreen"] > 0 ? 0 : 1;
            menu.Refresh();
        }
        else if (InMenu)
        {
            bool back = escape || input is InputEventJoypadButton { ButtonIndex: JoyButton.B };
            if (editor.Visible && back)
                editor.EmitLeave();
            else if (planEditor.Visible && back)
                planEditor.EmitLeave();
            else if (menu.Visible && (back || input.IsActionPressed("pause")))
                menu.Back();
        }
        else if (escape || input.IsActionPressed("pause"))
            Pause();
        else if (input.IsActionPressed("new_maze") && Together)
            BeginTogether();
        else if (input.IsActionPressed("new_maze"))
        {
            DropKept();
            Load(Play, test: testMaze, learn: learning, draft: testDraft);
        }
        else if (input.IsActionPressed("hide"))
            Interact();
        else if (input.IsActionPressed("sign"))
            GiveSign();
        else if (input.IsActionPressed("hint"))
        {
            if (Nightmare)
                notice.Show("Nobody helps you here", "There is no hint in the nightmare", no: true);
            else
                ShowHint(hintWay == null);
            run = run with { Hinted = run.Hinted || hintWay != null };
        }
        else if (input.IsActionPressed("graphics"))
        {
            options.Preset = (options.Preset + 1) % Menu.Presets.Length;
            notice.Show(Languages.Say("Graphics: {0}", Tr(Menu.Presets[options.Preset])));
        }
    }

    private void Look(Vector2 turn, bool inverted)
    {
        yaw += turn.X;
        float most = MaxPitch;
        if (game.PlayerHidden)
        {
            if (hideout.Doors != null)
                yaw = hideout.Yaw + Mathf.Clamp(Mathf.AngleDifference(hideout.Yaw, yaw), -WardrobeLook, WardrobeLook);
            else
                crawlRound += Mathf.Abs(turn.X) * 0.3f; // turns round on hands and knees
            most = hideout.Doors != null ? WardrobeLook : 0.6f;
        }
        pitch = Mathf.Clamp(pitch - (inverted ? -turn.Y : turn.Y), -most, most);
    }

    /// <summary>
    /// The music belongs to the main menu, from the title on; in a maze one has to hear the ghost. It also plays in the settings, for its slider.
    /// </summary>
    private void PlayMusic(float dt)
    {
        bool wanted = backdrop ? !IsInstanceValid(intro) || intro!.Page == 2 : menu.Visible && menu.Current == Menu.Page.Settings;
        if (wanted && !music.Playing)
            music.Play();
        // It comes in 1.5 seconds and goes in 2.5; as loudness, not in dB, or the end would be cut off
        float loud = Mathf.MoveToward(Mathf.DbToLinear(music.VolumeDb), Mathf.DbToLinear(wanted ? MusicDb : Silence), dt * Mathf.DbToLinear(MusicDb) / (wanted ? 1.5f : 2.5f));
        music.VolumeDb = Mathf.LinearToDb(loud);
        if (!wanted && music.VolumeDb <= Silence + 0.1f)
            music.Stop();
    }

    public override void _Process(double delta)
    {
        PlayMusic((float)Math.Min(delta, 0.1));
        Figure.Settle();
        Simplify();
        KeepSpeed((float)Math.Min(delta, 0.1)); // not the hours in the background
        if (Loading && KeepLoading(delta))
            return;
        if (discord != null && (discordIn -= delta) < 0)
        {
            discordIn = 1;
            discord.Doing = Doing;
        }
        // The world stands still in the pause menu, but not if two play; those begin together
        bool playing = Together && !backdrop ? partnerReady && ready && !(menu.Visible && menu.Current == Menu.Page.Victory) : !InMenu;
        float dt = (float)Math.Min(delta, 0.1);
        if (backdrop)
        {
            time += dt;
            AnimateBackdrop(dt);
        }
        else if (playing)
        {
            time += dt;
            if (wonTime < 0)
                played += delta;
            locks.Animate(dt);
            maze.SwingDoors(dt);
            UpdateLean(caughtTime >= 0 || wonTime >= 0 || Busy || game.PlayerHidden ? 0 : Input.GetAxis("lean_left", "lean_right"), dt);
            if (caughtTime < 0 && wonTime < 0 && !autopilot && !Busy && !InMenu)
            {
                var stick = Input.GetVector("look_left", "look_right", "look_up", "look_down");
                Look(stick * stick.Length() * PadSpeed * options["padlook"] * dt, options["invertpad"] > 0); // finer near the middle
            }
            if (wonTime >= 0)
                AnimateWin(dt);
            else if (caughtTime >= 0)
                AnimateCaught(dt);
            else if (locks.Busy)
                FaceLock(dt);
            else if (hideTime >= 0)
                AnimateHide(dt);
            else if (autopilot)
                MoveByItself(dt, delta);
            else if (!game.PlayerHidden && !InMenu)
                MoveByKeys(dt);
            if (caughtTime < 0 && wonTime < 0 && (!autopilot || time > PoseSeconds))
                UpdateGhost(dt);
            if (caughtTime < 0 && wonTime < 0)
                BurnTorch(dt);
            if (taking >= 0)
                AnimateTaking(dt);
            if (caughtTime < 0 && wonTime < 0)
                ShiftShelves(dt);
            AnimateRealm(dt);
            AnimateTogether(dt);
        }

        ground = FloorAt(x, z);
        crouch = Mathf.Lerp(crouch, sneaking ? 1 : 0, Math.Min(1, 8 * dt));
        swingPhase = Mathf.Abs(stepPhase - swingPhase) > 2 ? stepPhase : Mathf.Lerp(swingPhase, stepPhase, 1 - Mathf.Exp(-25 * dt));
        // Up over the standing leg and softly down again, the weight from one foot to the other
        float nods = options["headbob"] * bob * Mathf.Lerp(1, pace, 0.35f), lift = nods * 0.036f * Mathf.Pow(Mathf.Sin(swingPhase), 2);
        strafing = Mathf.Lerp(strafing, bob * walkWay.X, 1 - Mathf.Exp(-7 * dt));
        float leaning = lean / LeanDistance; // -1..1
        camera.Position = new Vector3(Head.X, ground + EyeHeight - CrouchDrop * crouch - LeanDrop * Mathf.Abs(leaning) + lift - dip, Head.Y);
        peer = Mathf.Lerp(peer, locks.Busy ? 0.3f : 0, Math.Min(1, 6 * dt));
        camera.Position += new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)) * 0.011f * nods * Mathf.Sin(swingPhase);
        camera.Position += new Vector3(Mathf.Sin(yaw), 0, -Mathf.Cos(yaw)) * peer + Vector3.Up * 0.35f * peer;
        // On all fours the head goes from one arm to the other, on one knee it bends for the lighter
        float hands = crawl * Mathf.Sin(crawlRound * Mathf.Tau);
        camera.Position += new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)) * 0.018f * hands + Vector3.Up * (0.012f * crawl * Mathf.Cos(crawlRound * 2 * Mathf.Tau) - 0.4f * bow);
        // In its grip the view shakes and narrows
        float grip = Mathf.Clamp(caughtTime / LungeSeconds, 0, 1);
        // Nobody stands like a statue: the head drifts and breathes, less while it bobs anyway
        float alive = options["headbob"] * (1 - 0.6f * bob) * (1 - grip);
        float Drift(float pace) => 0.6f * Mathf.Sin(time * pace) + 0.4f * Mathf.Sin(time * pace * 1.73f + 1);
        camera.Position += alive * new Vector3(0.007f * Drift(0.61f) * Mathf.Cos(yaw), 0.006f * Mathf.Sin(time * 1.5f), 0.007f * Drift(0.61f) * Mathf.Sin(yaw));
        var sway = alive * new Vector3(0.011f * Drift(0.83f), 0.015f * Drift(0.52f), 0.006f * Drift(0.43f))
            + nods * new Vector3(0.0035f * Mathf.Cos(2 * swingPhase), 0, -0.0045f * Mathf.Sin(swingPhase)) + options["headbob"] * new Vector3(0, 0, -0.012f * strafing);
        shake = Mathf.MoveToward(shake, 0, dt * 1.6f);
        float jolt = Math.Max(grip, shake * 0.45f) * options["shake"];
        camera.Rotation = new Vector3(pitch + jolt * 0.03f * Mathf.Sin(time * 71), -yaw + jolt * 0.03f * Mathf.Sin(time * 59), jolt * 0.05f * Mathf.Sin(time * 47) - LeanRoll * leaning) + sway + new Vector3(-0.55f * bow - 0.09f * offer, -bowAside * bow + 0.03f * offer, 0.035f * hands + 0.12f * bow * (0.4f - bowAside));
        FilmTurning((float)delta);
        // Held to the right, so corners throw visible shadows, and ahead of the body
        if (backdrop)
            lantern.Position = hero.Transform * hero.Torch.Fire;
        else
        {
            lantern.Position = TorchPlace(dt);
            MoveHero(dt);
            for (int i = 0; i < 8 && !Free(lantern.Position.X, lantern.Position.Z, 0.02f, over: true); i++)
                lantern.Position = lantern.Position.Lerp(camera.Position, 0.15f); // the light at least never gets into a wall
        }
        camera.Fov = options["view"] - 17 * grip;
        dim = Mathf.Lerp(dim, game.PlayerHidden || climbingIn && hideTime > 1.3f ? 0.75f : 0, Math.Min(1, 6 * dt));
        // Torn along quickly it burns low, and recovers when the hand is still again
        float rush = backdrop ? 0 : Mathf.Clamp((sweep.Length() - 1.6f) / 6, 0, 1) + 0.3f * Mathf.Clamp((pace - 1) / 1.6f, 0, 1) * bob;
        draught = Mathf.Lerp(draught, Math.Min(1, rush), 1 - Mathf.Exp((rush > draught ? -9 : -2.2f) * dt));
        lantern.LightEnergy = (1 - dim) * 1.5f * TorchLight() * (1 - 0.45f * draught);
        lantern.LightEnergy *= (1 - 0.75f * grip) * (dear ? 1 : Handy ? 1.4f : 1.1f); // plain surfaces throw back less, but nobody shall see less for it
        heroLight.LightEnergy = lantern.LightEnergy * 0.45f;
        SeeInTheDark(dt);
        // The flame fears the ghost: the closer it is, the more often it almost goes out
        float dread = 0;
        if (figure != null)
        {
            float near = Mathf.Clamp(1 - Distance(Closest!) / 5, 0, 1);
            bool hunted = Hunted;
            dread = Math.Max(grip, Math.Max(Startled ? 0.7f : 0, near * (hunted ? 0.8f : 0.25f)));
            heart.VolumeDb = Mathf.LinearToDb(Math.Max(0.0001f, playing && grip == 0 ? Mathf.Clamp(1.4f * near + (hunted ? 0.3f : 0), 0, 1) : 0));
            heart.PitchScale = 1 + 0.6f * dread;
            lantern.LightEnergy *= 1 - 0.75f * Math.Max(near, Startled ? 1 : 0) * Mathf.SmoothStep(0.3f, 0.9f, Mathf.Sin(time * 13) * Mathf.Sin(time * 5.1f) + 0.4f * Mathf.Sin(time * 31));
        }

        hero.Burn(lantern.LightEnergy / 1.6f, relight >= SparkAt ? Mathf.Lerp(leftBefore, 1, Mathf.SmoothStep(SparkAt, RelightSeconds, relight)) : fuel / BurnSeconds, dt);
        outFor = fuel > 0 ? 0 : outFor + dt;
        hero.Embers = fuel > 0 ? 0 : Mathf.Exp(-outFor / 8);
        hero.Fumes = outFor is > 0 and < 6 || relight is > 1.6f and < SparkAt + 0.1f; // before it burns it smokes
        if (hideout.Doors == null)
            RaiseCloth(dt);
        AnimateMood(dt, figure == null || backdrop ? 0 : Mathf.Clamp(1 - Distance(Closest!) / 6, 0, 1));
        lantern.LightEnergy += Ember * eyes; // glows on without a flame
        lantern.Position += 0.012f * new Vector3(unrest.GetNoise1D(time * 2.2f), unrest.GetNoise1D(time * 2.6f + 100), unrest.GetNoise1D(time * 2.2f + 200)); // the shadows dance

        if (playing)
            maze.Decor.Animate(dt, new Vector3(x, ground, z), new Vector3(Mathf.Sin(yaw), 0, -Mathf.Cos(yaw)), Closest?.Position, InSight);

        dread *= options["fear"];
        lens.SetShaderParameter("amount", hud.Visible ? dread : 0);
        ChooseLens(dread);

        goal.Animate(dt, new Vector3(x, ground, z));
        maze.UpdateShadows(x, z);
        minimap.Follow(x, z, yaw);

        statusIn -= dt;
        if (statusIn <= 0)
        {
            statusIn = 0.25f;
            clock.Text = (floors ? Tr($"Floor {cells[(game.Player.X, game.Player.Y)].Floor + 1}") + "\n" : "") + Menu.Time(played)[..^3]; // whole seconds
            frameRate.Show(Engine.GetFramesPerSecond());
            if (playing)
                HearOn();
            help.Show(options["help"] > 0 && !Controls.Touching ? Controls.Help(options, PartnerPlays) : Array.Empty<(string[], string)>());
        }
        ShowPrompt();
        captions.Animate(playing ? dt : 0, new Vector3(x, ground, z), yaw);
        touch.Visible = Controls.Touching;
        touch.Offer("sign", PartnerPlays);
        touch.Glow(("hide", prompt.Visible && prompt.Shown.StartsWith("Touch")), ("sneak", sneaking), ("sprint", sprinting), ("hint", hintWay != null));
        if (learning && playing)
            Teach(dt);
        caughtScreen.Animate(dt);
        black.Color = black.Color with { A = Mathf.MoveToward(black.Color.A, 0, dt) };
        notice.Animate(dt);
    }

    /// <summary>
    /// The body below the eyes: turns along when the view goes far to the side or the player walks.
    /// </summary>
    private void MoveHero(float dt)
    {
        if (locks.Busy)
            grab = (locks.Hand.At, locks.Hand.Much);
        else if ((hideTime < 0 || hideout.Doors == null) && relight < 0 && taking < 0)
            grab.Much = Mathf.MoveToward(grab.Much, 0, 5 * dt);
        float down = Mathf.Clamp(-pitch / MaxPitch, 0, 1);
        float off = Mathf.AngleDifference(heroYaw, yaw), most = 0.45f * (1 - Math.Max(bob, down));
        if (Mathf.Abs(off) > most)
            heroYaw = Mathf.LerpAngle(heroYaw, yaw - Mathf.Sign(off) * most, Mathf.Abs(off) > 1.6f ? 1 : 1 - Mathf.Exp(-12 * dt));
        hero.Visible = !game.PlayerHidden || hideout.Doors == null;
        hero.Crawl = (crawl, crawlRound);
        hero.FirstPerson = true;
        // Looking down the head comes forward over the chest: otherwise there would be nothing but chest
        (hero.Position, hero.Rotation) = (new Vector3(x, ground, z), new Vector3(0, -heroYaw, 0));
        var inside = hero.Transform.AffineInverse();
        hero.Torch = (inside * lantern.Position, inside.Basis * new Basis(Vector3.Up, -yaw) * LeanTilt * StickWay);
        hero.Reach = (inside * grab.At, grab.Much, locks.Busy ? locks.Hand.Turn : 0, locks.Busy ? new Vector3(0.55f, 0.3f, -1) : new Vector3(0.15f, 0, -1));
        hero.Hold = relight >= 0 ? (lighterCurl, lighterThumb) : (0.95f, 0);
        var eyes = inside * camera.Position + new Vector3(0, 0, 0.03f + 0.12f * down + 0.03f * crouch - 0.4f * peer) * (1 - crawl); // at a lock the shoulder goes along with the arm
        hero.Animate(dt, eyes, Math.Max(crouch, bow), lean / LeanDistance, stepPhase, bob, sprinting, walkWay);
    }

    /// <summary>
    /// How bright the fire of the torch is, around 1: never still, and now and then a draught gets it.
    /// </summary>
    private float Flicker(float time) => Math.Max(0.4f, 1 + 0.42f * unrest.GetNoise1D(time * 1.2f) + 0.22f * unrest.GetNoise1D(time * 3.4f + 300))
                             * (1 - 0.45f * Mathf.SmoothStep(0.35f, 0.65f, unrest.GetNoise1D(time * 0.45f + 700)));

    /// <summary>
    /// The torch is held out to the right, so corners throw visible shadows. Where there is no room it is drawn in at once,
    /// at most to within HeadRadius, and held out again softly.
    /// </summary>
    private Vector3 TorchPlace(float dt)
    {
        var turn = new Basis(Vector3.Up, -yaw) * LeanTilt; // the arm bends over with the body
        Vector3 At(float drawn) => camera.Position + turn * new Vector3(0.21f, -0.1f, -0.31f).Lerp(new Vector3(0.22f, -0.18f, -0.11f), drawn);
        float was = torchIn;
        float Needed(float room)
        {
            bool Fits(float drawn) => Free(At(drawn).X, At(drawn).Z, room, over: true);
            float need = 0, less = 0;
            while (need < 1 && !Fits(need))
                (less, need) = (need, Math.Min(1, need + 0.125f));
            for (int i = 0; i < 6 && need > less; i++) // exactly, not in steps
                if ((need + less) / 2 is var half && Fits(half))
                    need = half;
                else
                    less = half;
            return need;
        }
        // It gives way in good time and softly
        float goal = Needed(0.2f), quick = goal > torchIn ? 9 + 2.5f * pace : 6;
        for (float left = dt; left > 0; left -= 0.008f)
        {
            float step = Math.Min(left, 0.008f);
            torchInSpeed += ((goal - torchIn) * quick - 2 * torchInSpeed) * quick * step;
            torchIn = Mathf.Clamp(torchIn + torchInSpeed * step, 0, 1);
        }
        if (game.PlayerHidden || hideTime >= 0 && (climbingIn ? hideTime > 0.6f : hideTime < 0.7f)) // no room in the wardrobe
            torchIn = Mathf.MoveToward(was, 1, 5 * dt);
        if (crawl > 0) // the fist with the torch goes along the floor
            torchIn = Mathf.Max(torchIn, crawl);
        // The arm swings with the steps: once to and fro for two of them, and down with each
        pace = Mathf.Lerp(pace, sprinting ? 2.6f : sneaking ? 0.4f : 1, 1 - Mathf.Exp(-7 * dt));
        SwingTorch(dt);
        float much = pace * bob * (1 - 0.7f * torchIn), swing = Mathf.Sin(swingPhase + 0.9f);
        torchTilt = much * new Vector2(0.06f * Mathf.Sin(swingPhase), 0.08f * swing) + 2.4f * new Vector2(-torchLag.X, torchLag.Y);
        var held = At(torchIn).Lerp(camera.Position + turn * new Vector3(0.045f, -0.085f, -0.36f), offer); // held out to the lighter
        var floor = new Transform3D(new Basis(Vector3.Up, -yaw), new Vector3(x, ground, z));
        // Running it is held ahead and leans forward, sneaking low and close; near the ghost the hand trembles
        float run = Mathf.Clamp((pace - 1) / 1.6f, 0, 1), sneak = Mathf.Clamp((1 - pace) / 0.6f, 0, 1), fear = chill * chill;
        torchTilt.Y += (0.16f * run - 0.05f * sneak) * (1 - torchIn);
        held += turn * ((1 - torchIn) * (new Vector3(-0.012f, 0.016f, -0.025f) * run * bob + new Vector3(-0.02f, -0.03f, 0.02f) * sneak) + new Vector3(-0.03f, 0.05f, -0.03f) * flourish
            + 0.005f * fear * new Vector3(unrest.GetNoise1D(time * 90), unrest.GetNoise1D(time * 90 + 300), 0));
        held = held.Lerp(floor * (PlayerFigure.CrawlHand(false, crawlRound, floor.AffineInverse() * camera.Position) + CrawlStick * PlayerFigure.TorchLength), crawl);
        return held + turn * (much * new Vector3(0.01f * Mathf.Sin(swingPhase), 0.009f * Mathf.Cos(2 * swingPhase), -0.015f * swing) + (1 - 0.6f * torchIn) * (1 - crawl) * new Vector3(torchLag.X, torchLag.Y + 0.004f * Mathf.Sin(time * 1.5f - 0.6f), 0));
    }

    /// <summary>
    /// The torch hangs on a spring behind the view.
    /// </summary>
    private void SwingTorch(float dt)
    {
        // Setting off, stopping, stepping aside: it goes on for a moment
        var place = new Vector2(x, z);
        if (dt > 0)
        {
            var going = place.DistanceTo(torchPlace) > 0.5f ? torchGoing : torchGoing.Lerp((place - torchPlace) / dt, 1 - Mathf.Exp(-6 * dt));
            var change = (going - torchGoing).Rotated(-yaw);
            torchLagSpeed += new Vector2(-0.08f * change.X, 0.06f * change.Y);
            torchGoing = going;
        }
        torchPlace = place;
        var turned = new Vector2(Mathf.AngleDifference(torchLook.X, yaw), pitch - torchLook.Y);
        torchLook = new Vector2(yaw, pitch);
        if (dt <= 0 || turned.Length() > 0.6f) // put somewhere else, not turned
            return;
        var pull = (turned / dt * -0.009f).LimitLength(0.04f);
        for (float left = dt; left > 0; left -= 0.008f) // small steps, or it would swing up at a low frame rate
        {
            float step = Math.Min(left, 0.008f);
            torchLagSpeed += ((pull - torchLag) * 70 - torchLagSpeed * 16) * step; // it settles without swinging back
            torchLag += torchLagSpeed * step;
        }
    }

    private static readonly Vector3 CrawlStick = new Vector3(0.1f, 0.42f, -0.9f).Normalized(); // which way the torch points then

    private Basis LeanTilt => new(Vector3.Back, -LeanRoll * lean / LeanDistance);

    /// <summary>
    /// Turning the view smears the picture, as much at 60 frames per second as at 500.
    /// </summary>
    private void FilmTurning(float dt)
    {
        var turned = new Vector2(Mathf.AngleDifference(lastLook.X, yaw), pitch - lastLook.Y);
        lastLook = new Vector2(yaw, pitch);
        if (dt <= 0 || turned.Length() > 0.6f) // put somewhere else, not turned
            turned = Vector2.Zero;
        sweep = sweep.Lerp(turned / Math.Max(dt, 0.0001f), 1 - Mathf.Exp(-30 * dt)); // the mouse reports less often than there are frames
        float high = Mathf.DegToRad(camera.Fov), wide = high * GetViewport().GetVisibleRect().Size.Aspect();
        lens.SetShaderParameter("pixels", GetViewport().GetVisibleRect().Size);
        smear = (new Vector2(sweep.X / wide, sweep.Y / high) * Shutter * options["blur"]).LimitLength(0.05f);
        lens.SetShaderParameter("sweep", smear);
    }

    /// <summary>
    /// Leaning: the head eases sideways, as far as it can without going into a wall.
    /// </summary>
    private void UpdateLean(float direction, float dt)
    {
        bool HeadFree(float offset) => Free(x + Mathf.Cos(yaw) * offset, z + Mathf.Sin(yaw) * offset, HeadRadius, over: true);

        float target = direction * LeanDistance;
        while (target != 0 && !HeadFree(target))
            target = Mathf.MoveToward(target, 0, 0.02f);
        lean = Mathf.Lerp(lean, target, Math.Min(1, 10 * dt));
        if (!HeadFree(lean))
            lean = target; // walked up to a wall while leaning: the head stays out of it
    }

    private void MoveByKeys(float dt)
    {
        var walk = Input.GetVector("left", "right", "back", "forward"); // a stick also in between
        // Held down, or switched on and off
        bool Held(string action, string toggle, bool now) => options[toggle] > 0 ? now != Input.IsActionJustPressed(action) : Input.IsActionPressed(action);
        sneaking = Held("sneak", "sneaktoggle", sneaking);
        sprinting = Held("sprint", "sprinttoggle", sprinting) && walk.Y > 0.3f && !sneaking;
        Move(walk.Y, walk.X, sprinting, dt);
    }

    private void Move(float forward, float strafe, bool sprinting, float dt)
    {
        bob = Mathf.Lerp(bob, forward == 0 && strafe == 0 ? 0 : 1, 1 - Mathf.Exp(-6 * dt));
        walkWay = new Vector2(strafe, forward);
        if (forward == 0 && strafe == 0)
        {
            wasBlocked = false;
            return;
        }

        float speed = WalkSpeed * (sprinting ? SprintFactor : sneaking ? SneakFactor : 1);
        var walk = new Vector2(strafe, -forward).LimitLength();
        var step = walk.Rotated(yaw) * speed * dt; // x, z

        // Each axis on its own, so the player slides along walls
        float oldX = x, oldZ = z;
        if (plan != null)
            Slide(step);
        else
        {
            if (Free(x + step.X, z)) x += step.X;
            if (Free(x, z + step.Y)) z += step.Y;
        }
        bool blocked = plan != null ? new Vector2(x - oldX, z - oldZ).Length() < 0.15f * step.Length() : x == oldX && z == oldZ;
        if (blocked && !wasBlocked)
        {
            effects.Vary("bump");
            Noise(x, z, Ghost.BumpNoise);
        }
        wasBlocked = blocked;

        // Against a locked door, also when sliding along it: say which key it needs, once per try
        var ahead = new Vector2(x, z) + step.Normalized() * 0.6f;
        bool locked = cells.TryGetValue(((int)ahead.X, (int)ahead.Y), out var door) && door.Type == CellType.Door && !game.IsPassable(door);
        if (plan != null)
            (door, locked) = blocked && DoorAhead() is { } shut ? (shut, true) : (null, false);
        if (locked && !wasLocked && !game.HasKey(door!.KeyColor))
            SayLocked(door);
        wasLocked = locked;
        if (blocked)
            return;

        int before = (int)(stepPhase / Mathf.Pi);
        var gait = sprinting ? PlayerFigure.Running : sneaking ? PlayerFigure.Sneaking : PlayerFigure.Walking;
        stepPhase += Mathf.Tau * new Vector2(x - oldX, z - oldZ).Length() / gait.Round; // as many steps as the way takes, or the feet would slide
        if ((int)(stepPhase / Mathf.Pi) != before)
        {
            steps.Vary(sprinting ? "step_run" : sneaking ? "step_sneak" : "step_walk", 5);
            Noise(x, z, (sprinting ? Ghost.SprintNoise : sneaking ? Ghost.SneakNoise : Ghost.WalkNoise) * Realm.Steps());
            Splash();
        }
        wayGone += new Vector2(x - oldX, z - oldZ).Length();
        if (sprinting && !run.Sprinted)
            run = run with { Sprinted = true };
        StepOnBoards();

        var cell = (x: (int)x, y: (int)z);
        bool goalReached = plan != null && new Vector2(x, z).DistanceTo(new((float)plan.Target.X, (float)plan.Target.Z)) < GoalNear;
        if (cell == (game.Player.X, game.Player.Y) && !goalReached)
            return;
        bool moved = game.MovePlayerTo(cell.x, cell.y); // picks up a key lying there
        goalReached = plan != null ? goalReached : moved;
        if (autopilot && plan == null && cells[cell].Type == CellType.Key)
            game.TakeKey(cells[cell].KeyColor);
        if (hintWay != null)
            ShowHint(true); // the hint follows the player
        else if ((plan?.LevelAt(x, z) ?? cells[cell].Level) != shownLevel)
            ShowHint(false); // another level on the map
        if (!goalReached || plan?.Homewards == true && !carries)
            return;

        // The goal
        if (autopilot)
        {
            if (plan != null)
                FinishPlan(true);
            else
                FinishCheck(true);
            return;
        }
        if (menu.Story is { Escape: true } && !plan!.Homewards)
        {
            TakeBook();
            return;
        }
        Finish();
        if (Together)
            Rpc(MethodName.PartnerWon);
    }

    private void Finish()
    {
        wonTime = 0;
        if (plan?.Homewards != true)
            goal.Found();
        Rumble(0.4f, 0.8f);
    }

    /// <summary>
    /// The player looks at the book while it bursts into light; behind the flash the victory screen appears.
    /// </summary>
    private void AnimateWin(float dt)
    {
        wonTime += dt;
        var way = (plan?.Homewards == true || partnerWon ? new Vector3(x, ground, z) + new Vector3(Mathf.Sin(yaw), 1.4f, -Mathf.Cos(yaw)) : goal.Eye) - camera.Position; // out of the door
        float follow = Math.Min(1, 6 * dt);
        yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(way.X, -way.Z), follow);
        pitch = Mathf.Lerp(pitch, Mathf.Atan2(way.Y, new Vector2(way.X, way.Z).Length()), follow);
        bob = Mathf.Lerp(bob, 0, follow);
        float progress = wonTime / WinSeconds;
        black.Color = new Color(1, 0.86f, 0.55f, 0.95f * Mathf.SmoothStep(0.6f, 0.95f, progress));
        if (progress < 1)
            return;

        wonTime = -1;
        effects.Play("victory");
        hud.Visible = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        DropKept();
        var before = !menu.Testing && !learning ? options.RecordTime(RecordName, played) : null;
        menu.OpenVictory(MapName, played, before, caught, learning || menu.Testing ? new() : Earn());
        if (run.Daily && !Together && !autopilot && fixedRecord is ['d', 'a', 'i', 'l', 'y', ..] && DateOnly.TryParseExact(fixedRecord[5..13], "yyyyMMdd", out var day))
            menu.SendScore(day, run.Difficulty, run.Ghosts, played);
    }

    private float FloorAt(float atX, float atZ) => plan != null ? (float)plan.FloorAt(atX, atZ) : cells.TryGetValue(((int)atX, (int)atZ), out var cell) ? (float)cell.FloorAt(atX, atZ) : 0;

    /// <param name="over">Also over a railing, where the floor lies lower: for a head or a torch.</param>
    private bool Walkable(float atX, float atZ, bool over = false) =>
        plan != null ? plan.Distance(atX, atZ) < 0 : cells.TryGetValue(((int)atX, (int)atZ), out var cell) && (game.IsPassable(cell) || maze.Couches.TryGetValue((cell.X, cell.Y), out var couch) && !couch.HasPoint(new Vector2(atX, atZ)))
        && (float)cell.FloorAt(atX, atZ) - FloorAt(x, z) is < StepHeight and var up && (up > -StepHeight || over && game.TopOf(cell) * Cell.LevelHeight > ground + EyeHeight)
        && !(maze.Wardrobes.TryGetValue(((int)atX, (int)atZ), out var wardrobe) && wardrobe.Area.HasPoint(new Vector2(atX, atZ)));

    /// <summary>
    /// The closed door the player stands at and looks at, or null.
    /// </summary>
    private Cell? DoorAhead()
    {
        if (game.PlayerHidden)
            return null;
        if (plan != null)
            return DoorBlockAhead() is { } block ? locks.DoorOf(block) : null;
        foreach (float far in new[] { 0.5f, 0.8f, 1.1f, 1.3f })
            if (!cells.TryGetValue(((int)(x + Mathf.Sin(yaw) * far), (int)(z - Mathf.Cos(yaw) * far)), out var cell) || !game.IsPassable(cell) || Mathf.Abs((float)cell.FloorAt(x, z) - ground) > 1.5f)
                return cell?.Type == CellType.Door && cell.Level == cells[(game.Player.X, game.Player.Y)].Level ? cell : null; // the first thing in the way
        return null;
    }

    /// <summary>
    /// Says what the key for doors and wardrobes would do here.
    /// </summary>
    private void ShowPrompt()
    {
        var keys = new[] { Controls.Name(options, "hide") };
        if (caughtTime >= 0 || wonTime >= 0 || Busy || relight >= 0 || learning && lesson == Lesson.Wait)
            prompt.Show();
        else if (Together && !partnerReady)
            prompt.Show((Array.Empty<string>(), "Waiting for your partner …"));
        else if (game.PlayerHidden)
            prompt.Show((keys, hideout.Doors == null ? "Crawl out" : "Leave the wardrobe"));
        else if (notice.Text == "Locked" && DoorAhead() != null)
            prompt.Show(); // it says so already
        else if (DoorAhead() is { } door)
            prompt.Show(game.HasKey(door.KeyColor) ? (keys, "Unlock the door") : (Array.Empty<string>(), $"Locked. You need the {ColorName(door.KeyColor)} key"));
        else if (KeyNear() != null)
            prompt.Show((keys, "Take the key"));
        else if (PageNear() != null)
            prompt.Show((keys, "Take the page"));
        else if (BookNear() != null)
            prompt.Show((keys, "Pull the book"));
        else if (NoteNear())
            prompt.Show((keys, "Read the note"));
        else if (SecretAhead())
            prompt.Show((Array.Empty<string>(), "There is a draught behind this bookcase"));
        else if (WardrobeNear() != null && !(learning && lesson > Lesson.Hide)) // that is learnt
            prompt.Show((keys, "Hide in the wardrobe"));
        else if (TableAhead() != null)
            prompt.Show((keys, "Hide under the table"));
        else if (LighterNear() != null)
            prompt.Show((keys, "Light the torch"));
        else
            prompt.Show();
    }

    private void Interact()
    {
        if (caughtTime >= 0 || Busy || relight >= 0 || taking >= 0)
            return;
        if (DoorAhead() is not { } door)
        {
            if (KeyNear() is { } key)
                (taking, takes) = (0, key);
            else if (PageNear() is { } page)
                TakePage(page);
            else if (BookNear() is { } book)
                PullBook(book);
            else if (NoteNear())
                ReadNote();
            else
                ToggleHide();
        }
        else if (game.HasKey(door.KeyColor))
        {
            notice.Stop();
            locks.Unlock(door, new Vector3(x, 0, z));
        }
        else
            SayLocked(door);
    }

    // ---- Keys ----

    private const float KeyReach = 0.95f, TakeSeconds = 0.42f;

    private float taking = -1; // seconds since the hand went out for a key; -1 = does not
    private (KeyColor Color, Vector3 At, Vector3 Front) takes;

    /// <summary>
    /// Whether the player stands in front of something that lies in a bookcase, and looks that way.
    /// </summary>
    private bool AtHand(Vector3 at, Vector3 front, float reach)
    {
        var way = new Vector2(at.X - x, at.Z - z);
        return way.Length() < reach && Mathf.Abs(front.Y - ground) < 0.5f && (way.Length() < 0.3f || way.Normalized().Dot(new Vector2(Mathf.Sin(yaw), -Mathf.Cos(yaw))) > 0.55f) && InSight(front + Vector3.Up * EyeHeight);
    }

    private (KeyColor Color, Vector3 At, Vector3 Front)? KeyNear() => game.PlayerHidden || taking >= 0 ? null
        : locks.Keys.Where(k => AtHand(k.At, k.Front, KeyReach)).Select(k => ((KeyColor, Vector3, Vector3)?)k).FirstOrDefault();

    /// <summary>
    /// The left hand goes to the key and comes back with it.
    /// </summary>
    private void AnimateTaking(float dt)
    {
        taking += dt;
        float there = Mathf.SmoothStep(0, 0.2f, taking), back = Mathf.SmoothStep(0.22f, TakeSeconds, taking);
        var home = camera.Position + new Basis(Vector3.Up, -yaw) * new Vector3(-0.12f, -0.24f, -0.3f);
        grab = (takes.At.Lerp(home, back), there);
        if (back > 0)
            locks.Lift(takes.Color, grab.At);
        if (taking < TakeSeconds)
            return;
        taking = -1;
        game.TakeKey(takes.Color);
    }

    private void SayLocked(Cell door)
    {
        effects.Vary("door_locked");
        notice.Show("Locked", $"You need the {ColorName(door.KeyColor)} key", Picture($"key_{ColorName(door.KeyColor)}"), no: true);
    }

    /// <summary>
    /// While the key turns, the player stands in front of the lock and looks at it. The ghost does not wait.
    /// </summary>
    private void FaceLock(float dt)
    {
        float follow = Math.Min(1, 7 * dt);
        var (spot, way) = (locks.Spot, locks.Keyhole - camera.Position);
        (x, z) = (Mathf.Lerp(x, spot.X, follow), Mathf.Lerp(z, spot.Z, follow));
        yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(way.X, -way.Z), follow);
        pitch = Mathf.Lerp(pitch, Mathf.Atan2(way.Y, new Vector2(way.X, way.Z).Length()), follow);
        bob = Mathf.Lerp(bob, 0, follow);
    }

    /// <summary>
    /// The table the player stands at and looks at.
    /// </summary>
    private (Vector3 Inside, Vector3 Front, float Yaw, MazeMesh.WardrobeDoors? Doors)? TableAhead()
    {
        var look = new Vector2(Mathf.Sin(yaw), -Mathf.Cos(yaw));
        foreach (var table in plan?.Things.Where(t => t.Kind == "roundtable") ?? Array.Empty<Thing>())
        {
            var middle = new Vector2((float)table.At.X, (float)table.At.Z);
            var from = new Vector2(x, z) - middle;
            if (from.Length() < 1.25f && from.Normalized().Dot(look) < -0.7f && WayOut(middle, from.Angle()) is { } way && Mathf.Abs(Mathf.AngleDifference(way.Angle, from.Angle())) < 1.1f)
                return (new Vector3(middle.X, 0, middle.Y), way.Front, way.Yaw, null);
        }
        foreach (var way in new[] { Vector2I.Up, Vector2I.Right, Vector2I.Down, Vector2I.Left })
            if (game.Furniture.TryGetValue((game.Player.X + way.X, game.Player.Y + way.Y), out var piece) && piece == Furniture.Table && look.Dot(way) > 0.6f)
            {
                var back = new Vector3(-way.X, 0, -way.Y);
                var middle = new Vector3(game.Player.X + way.X + 0.5f, 0, game.Player.Y + way.Y + 0.5f);
                return (middle, middle + back * 0.8f, Mathf.Atan2(back.X, -back.Z), null);
            }
        return null;
    }

    /// <summary>
    /// Where one gets in or out under a table: between two of its legs, where there is room to stand up; the one closest to a direction.
    /// </summary>
    private (Vector3 Front, float Yaw, float Angle)? WayOut(Vector2 middle, float wanted)
    {
        var table = plan?.Things.FirstOrDefault(t => t.Kind == "roundtable" && new Vector2((float)t.At.X, (float)t.At.Z).DistanceTo(middle) < 0.1f);
        var ways = from side in Enumerable.Range(0, 4)
                   let gap = (float)(table?.Turn ?? 0) + side * Mathf.Pi / 2
                   let angle = gap + (table == null ? 0 : Mathf.Clamp(Mathf.AngleDifference(gap, wanted), -0.3f, 0.3f)) // the legs are not far
                   let front = new[] { 0.74f, 0.82f, 0.9f, 1 }.Select(far => middle + Vector2.FromAngle(angle) * far).FirstOrDefault(f => Free(f.X, f.Y))
                   where front != default
                   orderby Mathf.Abs(Mathf.AngleDifference(angle, wanted))
                   select ((Vector3, float, float)?)(new Vector3(front.X, 0, front.Y), Mathf.Atan2(Mathf.Cos(angle), -Mathf.Sin(angle)), angle);
        return ways.FirstOrDefault();
    }

    private float outFor, raised, raisedAt; // seconds since the torch went out; how far the cloth of the table is lifted, and on which side

    /// <summary>
    /// The cloth gives way to whoever crawls through; from below the player lifts it a little to look out.
    /// </summary>
    private void RaiseCloth(float dt)
    {
        float Part(float from, float to) => Mathf.SmoothStep(from, to, hideTime);
        bool below = hideTime < 0 && game.PlayerHidden;
        float goal = below ? 0.42f : hideTime < 0 ? 0 : climbingIn ? Part(0.3f, 0.65f) * (1 - 0.58f * Part(1.5f, 2.1f)) : Mathf.Lerp(0.42f, 1, Part(0.05f, 0.4f)) * (1 - Part(1.25f, 1.65f));
        if (goal == 0 && raised == 0)
            return;
        raised = hideTime < 0 ? Mathf.MoveToward(raised, goal, 2.5f * dt) : goal;
        raisedAt = below ? Mathf.LerpAngle(raisedAt, yaw, 1 - Mathf.Exp(-7 * dt)) : hideTime >= 0 ? climbingIn ? hideout.Yaw : Mathf.LerpAngle(raisedAt, hideout.Yaw, Math.Min(1, 9 * dt)) : raisedAt;
        maze.LiftCloth(hideout.Inside, raisedAt, raised);
    }

    /// <summary>
    /// F at a wardrobe or a table: starts to climb in or out.
    /// </summary>
    private void ToggleHide()
    {
        if (!game.PlayerHidden)
        {
            if (WardrobeNear() is { } wardrobe)
                hideout = wardrobe;
            else if (TableAhead() is { } table)
                hideout = table;
            else
            {
                if (LighterNear() is { } lighter)
                    TakeLighter(lighter);
                return;
            }
        }
        else if (hideout.Doors == null && WayOut(new Vector2(hideout.Inside.X, hideout.Inside.Z), new Vector2(Mathf.Sin(yaw), -Mathf.Cos(yaw)).Angle()) is { } way)
            (hideout.Front, hideout.Yaw) = (way.Front, way.Yaw); // out where one looks
        hideTime = 0;
        hideFrom = (new Vector2(x, z), yaw, pitch);
        climbingIn = !game.PlayerHidden;
        game.LeaveHiding(); // seen until the doors are shut
    }

    private void SwingWardrobe(MazeMesh.WardrobeDoors doors, bool open)
    {
        if (doors.Open == open)
            return;
        doors.Open = open;
        effects.Vary(open ? "wardrobe_open" : "wardrobe_close");
    }

    /// <summary>
    /// In: the hand takes the knob and pulls the doors open, the player steps in, turns round and pulls them shut; only then
    /// the core hides them from a ghost that is not hunting. Out: the hand pushes them open, a step forward, and they fall shut.
    /// </summary>
    private void AnimateHide(float dt)
    {
        float before = hideTime;
        hideTime += dt;
        float Part(float from, float to) => Mathf.SmoothStep(from, to, hideTime);
        var wardrobe = hideout;
        if (wardrobe.Doors == null)
        {
            Crawl(before, Part);
            return;
        }
        Vector2 inside = new(wardrobe.Inside.X, wardrobe.Inside.Z), front = new(wardrobe.Front.X, wardrobe.Front.Z);
        float step = climbingIn ? Part(0.85f, 1.3f) : Part(0.45f, 0.95f);
        if (climbingIn)
        {
            float there = Part(0, 0.35f);
            var at = hideFrom.at.Lerp(front + (front - inside).Normalized() * 0.12f * Part(0.35f, 0.75f), there).Lerp(inside, step);
            (x, z) = (at.X, at.Y);
            yaw = Mathf.LerpAngle(hideFrom.yaw, wardrobe.Yaw + Mathf.Pi, there) + Mathf.Pi * Part(1.15f, 1.6f);
            grab = (wardrobe.Doors.Handle(left: hideTime < 1, inside: hideTime > 1), Part(0.05f, 0.33f) * (1 - Part(0.62f, 0.82f)) + Part(1.35f, 1.62f) * (1 - Part(2.02f, 2.15f)));
        }
        else
        {
            var at = inside.Lerp(front, step);
            (x, z) = (at.X, at.Y);
            yaw = Mathf.LerpAngle(hideFrom.yaw, wardrobe.Yaw, Part(0, 0.25f));
            grab = (wardrobe.Doors.Handle(left: false, inside: true), Part(0, 0.22f) * (1 - Part(0.5f, 0.72f)));
        }
        pitch = Mathf.Lerp(hideFrom.pitch, 0, Part(0, 0.3f)) - 0.12f * grab.Much; // looks at what the hand does
        (sneaking, bob) = (false, 0);
        dip = 0.07f * Mathf.Sin(Mathf.Pi * step); // the head ducks under the frame

        SwingWardrobe(wardrobe.Doors, open: climbingIn ? hideTime is >= 0.35f and < 1.62f : hideTime >= 0.22f);
        if (hideTime < (climbingIn ? 2.15f : 0.95f))
            return;
        SwingWardrobe(wardrobe.Doors, open: false);
        hideTime = -1;
        dip = 0;
        if (climbingIn)
            timesHidden += game.TryHide(atHand: plan != null) ? 1 : 0;
    }

    /// <summary>
    /// Down on hands and knees, crawls under the table hand by hand and turns round to look out; or crawls out again and gets up.
    /// </summary>
    private void Crawl(float before, Func<float, float, float> part)
    {
        Vector2 inside = new(hideout.Inside.X, hideout.Inside.Z), front = new(hideout.Front.X, hideout.Front.Z), was = new(x, z);
        float yawWas = yaw, roundWas = crawlRound;
        // Evenly while the hands work: each stays where it is put down
        float Evenly(float from, float to) => Mathf.Clamp((hideTime - from) / (to - from), 0, 1);
        // Round the table to the gap between its legs, not through a corner of it
        Vector2 stood = hideFrom.at - inside, gap = front - inside;
        float there = part(0, 0.45f);
        var beside = inside + Vector2.FromAngle(Mathf.LerpAngle(stood.Angle(), gap.Angle(), there)) * Mathf.Lerp(stood.Length(), gap.Length(), there);
        var at = climbingIn ? beside.Lerp(inside, Evenly(0.6f, 1.5f)) : inside.Lerp(front, Evenly(0.35f, 1.25f));
        (x, z) = (at.X, at.Y);
        yaw = climbingIn ? Mathf.LerpAngle(hideFrom.yaw, hideout.Yaw + Mathf.Pi, part(0, 0.35f)) + Mathf.Pi * part(1.5f, 2.15f)
                         : Mathf.LerpAngle(hideFrom.yaw, hideout.Yaw, part(0, 0.35f));
        // On the way in the eyes are on the hands
        float down = climbingIn ? part(0.15f, 0.55f) * (1 - part(1.6f, 2.1f)) : part(0.2f, 0.45f) * (1 - part(1, 1.4f));
        pitch = Mathf.Lerp(hideFrom.pitch, 0, part(0, 0.3f)) - 0.62f * down;
        crawl = climbingIn ? part(0.15f, 0.55f) : 1 - part(1.2f, 1.65f);
        dip = (EyeHeight - UnderTable) * crawl;
        crawlRound += was.DistanceTo(at) / PlayerFigure.CrawlRound * (crawl > 0.5f ? 1 : 0) + Mathf.Abs(Mathf.AngleDifference(yawWas, yaw)) * 0.3f * crawl;
        (sneaking, bob) = (false, 0);
        if ((int)(roundWas * 2) != (int)(crawlRound * 2)) // a hand comes down
            steps.Vary("step_sneak", 5);
        if (hideTime < (climbingIn ? 2.2f : 1.7f))
            return;
        hideTime = -1;
        if (climbingIn)
            timesHidden += game.TryHide(atHand: plan != null) ? 1 : 0;
        else
            (dip, crawl) = (0, 0);
    }

    private bool Free(float atX, float atZ, float radius = PlayerRadius, bool over = false) => plan != null ? plan.Distance(atX, atZ) < -radius :
        Walkable(atX - radius, atZ - radius, over) && Walkable(atX + radius, atZ - radius, over)
        && Walkable(atX - radius, atZ + radius, over) && Walkable(atX + radius, atZ + radius, over);

    private bool InSight(float toX, float toZ) => InSight(new Vector3(toX, FloorAt(toX, toZ) + EyeHeight, toZ));

    private bool InSight(Vector3 to) => plan != null ? plan.Clear(new(Head.X, Head.Y), new(to.X, to.Z)) : GameLogic.ClearLine(game, cells, (Head.X, ground + EyeHeight, Head.Y), (to.X, to.Y, to.Z));

    /// <summary>
    /// The ghost has the player: the view is torn round to it, it lunges into the face, then everything goes black and
    /// the player is back at the start.
    /// </summary>
    private void AnimateCaught(float dt)
    {
        float before = caughtTime;
        caughtTime += dt;
        if (before < CaughtSeconds - CaughtScreen.Dark && caughtTime >= CaughtSeconds - CaughtScreen.Dark)
        {
            caughtScreen.Start();
            notice.Stop();
        }
        float progress = Math.Min(1, caughtTime / LungeSeconds);
        float target = Mathf.Atan2(caughtFrom.X - x, z - caughtFrom.Z);
        yaw = Mathf.LerpAngle(caughtYaw, target, Math.Min(1, progress * 1.6f));
        pitch = Mathf.Lerp(pitch, 0, progress);
        (caughtBy ?? figure)!.Lunge(dt, caughtFrom, new Vector3(x, camera.Position.Y, z), progress);
        if (caughtTime < CaughtSeconds)
            return;

        caughtTime = -1;
        WarnAgain();
        game.Respawn();
        if (Guest)
            Rpc(MethodName.ResetGhosts);
        else
            foreach (var ghost in Ghosts)
                ghost.Reset();
        LoseBook();
        PutPlayerAtStart();
        fuel = Math.Max(fuel, BurnSeconds / 2); // not back at the start in the dark
        if (hintWay != null)
            ShowHint(true);
    }

    private float Distance(Node3D thing) => thing.Position.DistanceTo(new Vector3(x, ground, z));
}
