using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The settings page of the menu: tabs, each with its options and a way back to the defaults.
/// </summary>
public partial class Menu
{
    public static readonly string[] Presets = { "Low", "Medium", "High", "Ultra" };
    private static string[] Tabs => new[] { "Game", Controls.Touching || Finger > 0 ? "Touch" : "Controls", "Controller", "Video", "Graphics", "Audio" };

    /// <summary>
    /// Whom the game tells what is played; null on a phone.
    /// </summary>
    public Discord? Friends { get; set; }

    private Label? friendsSay; // how it stands with them, while the page is open

    private int tab;
    private (string action, bool pad)? waiting; // for the key that action shall get

    /// <summary>
    /// After an option was changed by a key instead of the page.
    /// </summary>
    public void Refresh()
    {
        if (Visible && Current is Page.Settings or Page.Welcome)
            Open(Current);
    }

    /// <summary>
    /// The gamma slider with a picture to set it by: three signs on black, as dark as things in the maze.
    /// </summary>
    private void GammaTest()
    {
        bool first = Current == Page.Welcome; // larger there
        var signs = new[] { 0.012f, 0.05f, 0.16f }.Select(dark => (dark, sign: new Label { Text = "N", CustomMinimumSize = new Vector2(first ? 240 : 110, 0), HorizontalAlignment = HorizontalAlignment.Center })).ToArray();
        void Show()
        {
            foreach (var (dark, sign) in signs)
                sign.AddThemeColorOverride("font_color", (Colors.White * Mathf.Pow(dark, 1 / options["gamma"])) with { A = 1 });
        }
        Slider("Gamma", "gamma", Percent, Show);
        var row = Row("");
        row.GetChild<Label>(0).Visible = !first;
        var picture = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        picture.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Colors.Black, BorderColor = Frame, BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2 });
        var line = new HBoxContainer();
        foreach (var (_, sign) in signs)
        {
            sign.AddThemeFontSizeOverride("font_size", first ? 130 : 44);
            line.AddChild(sign);
        }
        picture.AddChild(line);
        row.AddChild(picture);
        var hint = new Label { Text = "Left hidden, middle only just visible" };
        hint.AddThemeFontSizeOverride("font_size", 22);
        hint.AddThemeColorOverride("font_color", Frame);
        row = Row("");
        row.GetChild<Label>(0).Visible = !first;
        row.AddChild(hint);
        Show();
    }

    private void Settings()
    {
        Text("Settings", 64, Wheat);
        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 8);
        column.AddChild(tabs);
        for (int i = 0; i < Tabs.Length; i++)
        {
            int number = i;
            var button = new Button { Text = Tabs[i], ToggleMode = true, ButtonPressed = i == tab, CustomMinimumSize = new Vector2(0, 54), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            Sounding(button);
            button.Pressed += () => ShowTab(number);
            tabs.AddChild(button);
        }
        var scroll = new ScrollContainer { FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddChild(scroll);
        var margin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        margin.AddThemeConstantOverride("margin_right", 24); // room for the scroll bar
        scroll.AddChild(margin);
        var list = new VBoxContainer();
        list.AddThemeConstantOverride("separation", 12);
        margin.AddChild(list);
        into = list;
        Gap(4);
        switch (Tabs[tab])
        {
            case "Game":
                Language();
                Slider("Field of view", "view", value => $"{value:0}°");
                Choice("Head movement", "headbob", OffOn);
                Slider("Camera shake", "shake", Percent);
                Slider("Fear effects", "fear", Percent);
                Choice("Torch burns down", "torch", OffOn);
                Choice("Shelves move", "shift", OffOn);
                Choice("Minimap", "minimap", OffOn);
                Choice("Clock", "clock", OffOn);
                Choice("Key help", "help", OffOn);
                Choice("Frame rate", "fps", OffOn);
                Choice("Subtitles for sounds", "captions", OffOn);
                Choice("Text size", "textsize", new[] { "Normal", "Large", "Very large" });
                if (Friends != null)
                {
                    into = Row("Discord");
                    friendsSay = Text("", 22, Frame);
                    (friendsSay.AutowrapMode, friendsSay.SizeFlagsHorizontal) = (TextServer.AutowrapMode.WordSmart, SizeFlags.ExpandFill);
                    into = list;
                    Ask();
                }
                Defaults("view", "headbob", "shake", "fear", "torch", "shift", "minimap", "clock", "help", "fps", "captions", "textsize");
                break;
            case "Controls":
                Slider("Mouse speed", "mouse", Factor);
                Choice("Invert up/down", "invertmouse", OffOn);
                Choice("Sneak", "sneaktoggle", new[] { "Hold", "Toggle" }); // also for the controller
                Choice("Sprint", "sprinttoggle", new[] { "Hold", "Toggle" });
                Bindings(false);
                Text("Esc always opens the menu", 24, Frame);
                Defaults("mouse", "invertmouse", "sneaktoggle", "sprinttoggle");
                break;
            case "Touch":
                Slider("Look speed", "mouse", Factor);
                Choice("Invert up/down", "invertmouse", OffOn);
                Choice("Sneak", "sneaktoggle", new[] { "Hold", "Toggle" });
                Choice("Sprint", "sprinttoggle", new[] { "Hold", "Toggle" });
                var examples = new[] { "hide", "sprint", "sneak" }.Select(action => Touch.Icon(action, 120)).ToArray(); // as large as they will be
                void Resize()
                {
                    foreach (var example in examples)
                        (example.CustomMinimumSize, example.Modulate) = (Vector2.One * 120 * options["touchsize"], Colors.White with { A = options["touchalpha"] });
                }
                Slider("Button size", "touchsize", Percent, Resize);
                Slider("Opacity", "touchalpha", Percent, Resize);
                Slider("Vibration", "vibration", Percent, () => Main.Buzz(options["vibration"], 0.06f));
                var shown = Row("");
                foreach (var example in examples)
                    shown.AddChild(example);
                Resize();
                Defaults("mouse", "invertmouse", "sneaktoggle", "sprinttoggle", "touchsize", "touchalpha", "vibration");
                break;
            case "Controller":
                var pads = Input.GetConnectedJoypads();
                Text(pads.Count == 0 ? "No controller connected" : Languages.Say("Connected: {0}", Input.GetJoyName(pads[0])), 24, pads.Count == 0 ? Frame : Gold);
                Slider("Look speed", "padlook", Factor);
                Choice("Invert up/down", "invertpad", OffOn);
                Choice("Walk with", "swapsticks", new[] { "Left stick", "Right stick" });
                Slider("Dead zone", "deadzone", Percent);
                Slider("Vibration", "vibration", Percent);
                Bindings(true);
                Defaults("padlook", "invertpad", "swapsticks", "deadzone", "vibration");
                break;
            case "Video":
                if (Finger == 0) // a phone has no windows
                {
                    Choice("Window", "fullscreen", new[] { "Window", "Borderless", "Fullscreen" });
                    int current = DisplayServer.WindowGetCurrentScreen();
                    var room = DisplayServer.ScreenGetSize(current);
                    var sizes = Options.Sizes.Where((s, i) => i == 0 || (s.X <= room.X && s.Y <= room.Y)).Select(s => $"{s.X} x {s.Y}").ToArray();
                    Cycle("Window size", sizes, Math.Min((int)options["size"], sizes.Length - 1), i => options["size"] = i);
                    int screens = DisplayServer.GetScreenCount();
                    if (screens > 1)
                        Cycle("Screen", Enumerable.Range(0, screens + 1).Select(i => i == 0 ? "Main screen" : Languages.Say("Screen {0}", i)).ToArray(), Math.Min((int)options["screen"] + 1, screens), i => options["screen"] = i - 1);
                    Choice("VSync", "vsync", new[] { "Off", "On", "Adaptive" });
                }
                Cycle("Frame limit", Options.FpsLimits.Select(f => f == 0 ? "None" : $"{f} FPS").ToArray(), (int)options["fpslimit"], i => options["fpslimit"] = i);
                GammaTest();
                Slider("Brightness", "brightness", Percent);
                Slider("Contrast", "contrast", Percent);
                Slider("Saturation", "saturation", Percent);
                Slider("Film look", "film", Percent);
                Slider("Motion blur", "blur", Percent);
                Defaults("fullscreen", "size", "screen", "vsync", "fpslimit", "gamma", "brightness", "contrast", "saturation", "film", "blur");
                break;
            case "Graphics":
                Button[] presets = null!;
                Label own = null!;
                void Compare() // is it still one of the presets?
                {
                    for (int i = 0; i < presets.Length; i++)
                        presets[i].SetPressedNoSignal(options.Preset == i);
                    own.Text = options.Preset < 0 ? "Custom" : "";
                }
                var row = Choice("Preset", Presets, options.Preset, value =>
                {
                    options.Preset = value;
                    Open(Page.Settings); // all the parts below have changed
                    column.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == Presets[value]).GrabFocus();
                });
                presets = row.GetChildren().OfType<Button>().ToArray();
                row.AddChild(own = new Label());
                Compare();
                int fsr = (int)options["fsr"];
                string renderer = RenderingServer.GetCurrentRenderingMethod();
                bool all = renderer == "forward_plus"; // the one for phones and the one for very old PCs cannot do everything
                var ways = new[] { ("Off", 0), ("FSR 1", 1), ("FSR 2", 2), ("Simple", 3) }.Where(way => all || way.Item2 is 0 or 3).ToArray();
                Choice("Upscaling", ways.Select(way => way.Item1).ToArray(), Array.FindIndex(ways, way => way.Item2 == fsr), picked =>
                {
                    if (picked > 0 && options["scale"] == 1)
                        options["scale"] = 0.65f; // or nothing would happen
                    options["fsr"] = ways[picked].Item2;
                    Open(Page.Settings); // there are other parts now
                    column.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == ways[Math.Max(1, picked)].Item1).GrabFocus();
                });
                if (fsr > 0)
                {
                    Slider("Render scale", "scale", Percent, Compare);
                    Choice("Adaptive resolution", "adapt", OffOn, Compare);
                    if (fsr < 3)
                        Slider("Sharpness", "sharp", Percent);
                }
                if (renderer == "mobile")
                    Choice("Full resolution", "native", OffOn, Compare);
                var smooth = new[] { "Off", "FXAA", "MSAA 2x", "MSAA 4x", "MSAA 8x", "TAA" }[..(all ? 6 : 5)];
                if (fsr != 2) // that one smooths the edges itself
                    Cycle("Anti-aliasing", smooth, Math.Min((int)options["aa"], smooth.Length - 1), value =>
                {
                    options["aa"] = value;
                    Compare();
                });
                Choice("Textures", "textures", new[] { "Low", "Medium", "High" }, Compare);
                Cycle("Shadows", new[] { "Off", "Hard edges", "Soft, low", "Soft, medium", "Soft, high" }, (int)options["shadows"] + 1, value =>
                {
                    options["shadows"] = value - 1;
                    Compare();
                });
                Choice("Fog", "fog", all || renderer == "mobile" ? new[] { "Off", "Normal", "Fine" } : new[] { "Off", "Normal" }, Compare);
                Choice("Ambient occlusion", "ssao", new[] { "Off", "Normal", "Fine" }, Compare);
                if (all || renderer == "mobile")
                    Choice("Indirect light", "ssil", new[] { "Off", "Normal", "Fine" }, Compare);
                if (all)
                    Choice("Reflections", "reflect", OffOn, Compare);
                Choice("Deep stone", "relief", OffOn, Compare);
                Choice("Glow", "glow", OffOn, Compare);
                Choice("Fine details", "detail", OffOn, Compare);
                Defaults("graphics", "fsr", "scale", "sharp", "aa", "shadows", "fog", "ssao", "ssil", "reflect", "relief", "glow", "detail", "adapt", "native", "textures");
                break;
            case "Audio":
                Volumes();
                if (Finger == 0) // a phone is always silent there
                    Choice("In the background", "mute", new[] { "Play on", "Silent" });
                var devices = AudioServer.GetOutputDeviceList();
                if (devices.Length > 1)
                    Cycle("Output", devices, Math.Max(0, Array.IndexOf(devices, options.Text("audio", "device") ?? "Default")), i =>
                {
                    options.SetText("audio", "device", devices[i]);
                    options["volume"] = options["volume"]; // applies it
                });
                Defaults("volume", "music", "ambience", "effects", "voices", "interface", "mute");
                break;
        }
        into = column;
        Button("Back", Back);
        tabs.GetChild<Button>(tab).GrabFocus();
    }

    /// <summary>
    /// Whether friends can see what is played, or why not.
    /// </summary>
    private void Ask()
    {
        if (IsInstanceValid(friendsSay))
            friendsSay!.Text = Friends!.Now switch
            {
                Discord.Standing.Shown => "Connected. If friends see nothing, allow it in Discord under Activity Privacy",
                Discord.Standing.Refused => Languages.Say("Discord says: {0}", Friends.Refusal),
                Discord.Standing.Locked => "Discord runs as administrator. Start it normally, then it hears the game",
                _ => "Not found. It has to run as an app on this computer, not in the browser"
            };
    }

    /// <summary>
    /// Every volume, with something to hear when it is moved (ambience and music play anyway).
    /// </summary>
    private void Volumes()
    {
        foreach (var (text, option, bus, heard) in new[] { ("Everything", "volume", Sounds.Effects, "step_walk1"), ("Music", "music", "", ""), ("Ambience", "ambience", "", ""), ("Steps and doors", "effects", Sounds.Effects, "step_walk1"),
                     ("Ghost", "voices", Sounds.Ghost, "ghost_step1"), ("Menu", "interface", Sounds.Interface, "menu_click") })
            Slider(text, option, Percent, () =>
            {
                if (heard == "")
                    return;
                sample.Bus = bus;
                sample.Play(heard);
            });
    }

    /// <summary>
    /// Every language by its own name, so everybody finds back to theirs.
    /// </summary>
    private void Language()
    {
        var row = Row("Language");
        row.GetChild<Label>(0).VerticalAlignment = VerticalAlignment.Top;
        row.GetChild<Label>(0).Visible = Current == Page.Settings; // on the first page there is nothing else
        var all = new GridContainer { Columns = 4, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (string gap in new[] { "h_separation", "v_separation" })
            all.AddThemeConstantOverride(gap, 10);
        row.AddChild(all);
        for (int i = 0; i < Languages.All.Length; i++)
        {
            int number = i;
            var button = new Button { Text = Languages.All[i].name, ToggleMode = true, ButtonPressed = i == Languages.Current(options), CustomMinimumSize = new Vector2(0, 50), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            Sounding(button);
            button.Pressed += () =>
            {
                Languages.Choose(options, number);
                Open(Current); // some texts are put together there
                if (Current == Page.Settings) // on the first page the way on is next
                    column.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == Languages.All[number].name).GrabFocus();
            };
            all.AddChild(button);
        }
    }

    private static string Percent(double value) => $"{value * 100:0} %";
    private static string Factor(double value) => $"{value:0.00}x";

    public void ShowTab(int number)
    {
        tab = Mathf.PosMod(number, Tabs.Length);
        Open(Page.Settings);
    }

    private void Defaults(params string[] names)
    {
        Gap(10);
        Button("Back to defaults", () =>
        {
            options.Reset(names);
            if (Tabs[tab] is "Controls" or "Controller")
                Controls.Reset(options, Tabs[tab] == "Controller");
            if (Tabs[tab] == "Audio")
            {
                options.SetText("audio", "device", null);
                options.Reset("volume"); // applies it
            }
            Open(Page.Settings);
        });
    }

    private void Bindings(bool pad)
    {
        Gap(6);
        foreach (var (action, title, _, _) in Controls.Actions)
        {
            if (pad && Controls.Walking.Contains(action))
                continue;
            var row = Row(title);
            var button = new Button { Name = action, Text = Controls.Name(options, action, pad), CustomMinimumSize = new Vector2(300, 50) };
            Sounding(button);
            button.Pressed += () =>
            {
                StopWaiting();
                waiting = (action, pad);
                button.Text = pad ? "Press a button..." : "Press a key...";
            };
            row.AddChild(button);
        }
    }

    private void StopWaiting()
    {
        waiting = null;
        foreach (var (action, _, _, _) in Controls.Actions) // two may have swapped
            if (column.FindChild(action, true, false) is Button button)
                button.Text = Controls.Name(options, action, Tabs[tab] == "Controller");
    }

    /// <summary>
    /// The menu lies on top, so every event passes here first.
    /// </summary>
    public override void _Input(InputEvent input)
    {
        bool usedPad = Controls.UsingPad;
        Controls.Track(input);
        if (!IsVisibleInTree())
            return;
        if (waiting is var (action, pad))
        {
            if (input is InputEventMouseMotion)
                return;
            GetViewport().SetInputAsHandled(); // nothing else happens while waiting
            if (!Controls.Fresh)
                return;
            bool cancel = input is InputEventKey { PhysicalKeycode: Key.Escape } || (!pad && input is InputEventJoypadButton { ButtonIndex: JoyButton.B });
            if (cancel || Controls.Bind(options, action, pad, input))
                StopWaiting();
        }
        else if (Current is Page.Settings or Page.Mods && Controls.Fresh && input is InputEventJoypadButton { ButtonIndex: JoyButton.LeftShoulder or JoyButton.RightShoulder } shoulder)
        {
            GetViewport().SetInputAsHandled();
            int step = shoulder.ButtonIndex == JoyButton.LeftShoulder ? -1 : 1;
            if (Current == Page.Settings)
                ShowTab(tab + step);
            else
            {
                modTab = Mathf.PosMod(modTab + step, ModTabs.Length);
                Open(Page.Mods);
            }
            column.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.ToggleMode && b.ButtonPressed).GrabFocus();
            entering = 3;
        }
        else
            Steer(input, usedPad);
    }
}
