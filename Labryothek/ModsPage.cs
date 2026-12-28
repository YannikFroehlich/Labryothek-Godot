using System.Security.Cryptography;
using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The page of the mods: what others have made, to install from the list on the server, and what this player has.
/// Nothing is asked before the page is opened, and nothing is sent.
/// </summary>
public partial class Menu
{
    /// <summary>
    /// Where the list is. The checks bring their own.
    /// </summary>
    private static readonly string ModServer = Main.Argument("mods") ?? (Main.Argument("check") == null ? "https://labryothek.yfserver.de/mods" : "http://127.0.0.1:1");
    private static readonly string[] ModTabs = { "Discover", "Installed" };
    private static readonly Dictionary<string, string> ModKinds = new() { ["mazes"] = "Mazes", ["sound"] = "Sound", ["look"] = "Look" };

    private int modTab;
    private Container? mods; // the list on the page
    private List<ModInfo> offered = new();
    private string offer = ""; // what to say instead of a list
    private readonly Dictionary<string, HttpRequest> arriving = new(); // by the name of the mod
    private readonly Dictionary<string, string> failed = new();
    private readonly Dictionary<string, Texture2D?> previews = new(); // by file; null = asked for

    /// <summary>
    /// Asks a server; without an answer it is null.
    /// </summary>
    private void Fetch(string address, int most, Action<byte[]?> then, string? send = null)
    {
        var request = new HttpRequest { Timeout = 8, BodySizeLimit = most };
        AddChild(request);
        void Done(byte[]? answer)
        {
            request.QueueFree();
            then(answer);
        }
        request.RequestCompleted += (result, status, _, body) => Done(result == (long)HttpRequest.Result.Success && status == 200 ? body : null);
        if (request.Request(address, new[] { "User-Agent: Labryothek", "Content-Type: application/json" }, send == null ? Godot.HttpClient.Method.Get : Godot.HttpClient.Method.Post, send ?? "") != Error.Ok)
            Done(null);
    }

    public void OpenMods()
    {
        (offered, offer) = (new(), "One moment …");
        failed.Clear();
        Open(Page.Mods);
        Fetch(ModServer + "/index.json", 2_000_000, answer =>
        {
            try
            {
                offered = ModInfo.ReadList(answer ?? Array.Empty<byte>());
                offer = "There are no mods yet";
            }
            catch (InvalidDataException)
            {
                offer = "The list cannot be reached";
            }
            FillMods();
        });
    }

    private void ShowMods()
    {
        if (!Phone)
            Text("Mods", 64, Wheat);
        var group = new ButtonGroup();
        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 8);
        column.AddChild(tabs);
        for (int i = 0; i < ModTabs.Length; i++)
        {
            int number = i;
            var button = new Button { Text = ModTabs[i], ToggleMode = true, ButtonGroup = group, ButtonPressed = i == modTab, CustomMinimumSize = new Vector2(0, 54), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            Sounding(button);
            button.Pressed += () =>
            {
                modTab = number;
                FillMods();
            };
            tabs.AddChild(button);
        }
        var scroll = new ScrollContainer { FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddChild(scroll);
        var margin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        margin.AddThemeConstantOverride("margin_right", 24); // room for the scroll bar
        scroll.AddChild(margin);
        mods = new VBoxContainer();
        mods.AddThemeConstantOverride("separation", 12);
        margin.AddChild(mods);
        var end = new VBoxContainer { Name = "end" };
        end.AddThemeConstantOverride("separation", 14);
        column.AddChild(end);
        FillMods();
    }

    /// <summary>
    /// The list and what is below it, as they are now.
    /// </summary>
    private void FillMods()
    {
        if (Current != Page.Mods || !IsInstanceValid(mods) || column.GetNodeOrNull<Container>("end") is not { } end)
            return; // another page by now
        var held = GetViewport().GuiGetFocusOwner();
        string focus = held != null && (mods!.IsAncestorOf(held) || end.IsAncestorOf(held)) ? held.Name : "";
        foreach (var old in mods!.GetChildren().Concat(end.GetChildren()))
        {
            old.GetParent().RemoveChild(old);
            old.QueueFree();
        }
        var all = Mods.All();
        into = mods;
        if (modTab == 0)
        {
            if (offered.Count == 0)
                Text(offer, 26, Frame);
            foreach (var mod in offered)
            {
                var there = all.FirstOrDefault(m => m.Id == mod.Id);
                bool newer = there is { Mine: false } && !(there.Its?.Info.Version >= mod.Version);
                var buttons = ModCard(mod, Languages.Say("{0} MB", Math.Max(0.1, mod.Size / 1e6).ToString("0.0")), failed.GetValueOrDefault(mod.Id) ?? "", Pictured(mod.Preview!));
                var get = ModButton(buttons, "get", mod.Id, newer ? "Update" : there != null ? "Installed" : "Install", () => Install(mod));
                get.Disabled = there != null && !newer || arriving.ContainsKey(mod.Id);
            }
            Button("Make your own", () => OS.ShellOpen($"https://github.com/YannikFroehlich/Labryothek-Godot/blob/main/Mods/{(TranslationServer.GetLocale().StartsWith("de") ? "LIESMICH" : "README")}.md")).Name = "guide";
        }
        else
        {
            if (Mods.Fell)
                Text("The game did not end properly last time, so all mods are off", 24, new Color("ff8a70"));
            if (all.Count == 0)
                Text("No mods yet. You find some under Discover.", 26, Frame);
            foreach (var mod in all)
            {
                string problem = mod.Its == null ? Languages.Say("It cannot be used: {0}", mod.Problem) : mod.Unused.Count > 0 ? Languages.Say("Not used: {0}", string.Join(", ", mod.Unused.Take(6))) : "";
                var buttons = ModCard(mod.Its?.Info ?? new ModInfo { Id = mod.Id, Name = mod.Id }, mod.Its != null ? Languages.Say("Version {0}", mod.Its.Info.Version) : "", problem, mod.Its == null ? null : Pictured(mod));
                if (mod.Its != null)
                {
                    var on = ModButton(buttons, "on", mod.Id, mod.On ? "On" : "Off", () => Change(() => Mods.Switch(mod.Id, !mod.On)));
                    (on.ToggleMode, on.ButtonPressed) = (true, mod.On);
                }
                if (!mod.Mine && offered.FirstOrDefault(m => m.Id == mod.Id) is { } newer && !(mod.Its?.Info.Version >= newer.Version))
                    ModButton(buttons, "get", mod.Id, "Update", () => Install(newer)).Disabled = arriving.ContainsKey(mod.Id);
                if (!mod.Mine)
                    ModButton(buttons, "remove", mod.Id, "Remove", () => Change(() => Mods.Remove(mod.Id)));
            }
        }
        into = end;
        bool waiting = Mods.Waiting(all);
        if (waiting)
            Text("Sounds and looks change with the next start of the game", 24, Gold);
        else if (all.Any(m => m.On && m.Its?.Mazes.Count > 0))
            Text("You find the mazes under Play > Custom", 24, Frame);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        end.AddChild(row);
        into = row;
        Button("Back", Back).Name = "back";
        if (Finger > 0)
            Button("Load", LoadMod).Name = "load";
        else
            Button("Open folder", () =>
            {
                Directory.CreateDirectory(Mods.Workshop!);
                OS.ShellOpen(Mods.Workshop);
            }).Name = "folder";
        if (waiting && Finger == 0) // a phone starts nothing again by itself
            Button("Restart now", () =>
            {
                OS.SetRestartOnExit(true, System.Environment.GetCommandLineArgs()[1..]); // Godot itself names only those it does not know
                Quit?.Invoke();
            }).Name = "restart";
        foreach (var button in row.GetChildren().OfType<Button>())
            button.CustomMinimumSize = new Vector2(300, 62);
        into = column;
        if (focus != "" && column.FindChild(focus, true, false) is Button { Disabled: false } again)
            again.GrabFocus();
        else if (focus != "" || held == null)
            row.GetChild<Button>(0).GrabFocus();
    }

    private void Change(Action what)
    {
        try
        {
            what();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"The mods could not be changed: {e.Message}");
        }
        FillMods();
    }

    /// <returns>Where its buttons go.</returns>
    private Container ModCard(ModInfo mod, string fact, string problem, Texture2D? picture)
    {
        var card = new PanelContainer { MouseFilter = MouseFilterEnum.Pass }; // a finger on it pushes the list
        var look = (StyleBoxFlat)Theme.GetStylebox("normal", "Button").Duplicate();
        look.SetContentMarginAll(14);
        card.AddThemeStyleboxOverride("panel", look);
        mods!.AddChild(card);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 20);
        card.AddChild(row);
        row.AddChild(new TextureRect
        {
            Name = $"picture_{mod.Id}", Texture = picture, CustomMinimumSize = new Vector2(240, 135), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            SizeFlagsVertical = SizeFlags.ShrinkBegin, ClipContents = true, MouseFilter = MouseFilterEnum.Ignore
        });
        var lines = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        lines.AddThemeConstantOverride("separation", 4);
        row.AddChild(lines);
        var outside = into;
        into = lines;
        var kinds = (mod.Kinds ?? Array.Empty<string>()).Where(ModKinds.ContainsKey).Select(k => Tr(ModKinds[k]));
        foreach (var (text, size, color) in new[]
                 {
                     (mod.Name, 32, Wheat), (string.Join("  ·  ", kinds.Append(fact).Append(mod.Author).Where(f => f != "")), 22, Gold),
                     (mod.Text.Count > 0 ? mod.Says(TranslationServer.GetLocale()) : "", 22, Wheat), (problem, 22, new Color("ff8a70"))
                 })
        {
            if (text == "")
                continue;
            var label = Text(text, size, color);
            (label.AutowrapMode, label.AutoTranslateMode, label.CustomMinimumSize) = (TextServer.AutowrapMode.WordSmart, AutoTranslateModeEnum.Disabled, new Vector2(200, 0)); // what others wrote stays
        }
        into = outside;
        var buttons = new VBoxContainer();
        buttons.AddThemeConstantOverride("separation", 8);
        row.AddChild(buttons);
        return buttons;
    }

    private Button ModButton(Container where, string kind, string id, string text, Action pressed)
    {
        var outside = into;
        into = where;
        var button = Button(text, pressed);
        into = outside;
        (button.Name, button.CustomMinimumSize) = ($"{kind}_{id}", new Vector2(190, 54));
        return button;
    }

    /// <summary>
    /// The picture of an offered mod; it comes later if it is not here yet.
    /// </summary>
    // ponytail: asks for all pictures of the list at once; only for those on the screen once there are more than about fifty mods
    private Texture2D? Pictured(string file)
    {
        if (previews.TryGetValue(file, out var known))
            return known;
        previews[file] = null;
        Fetch($"{ModServer}/{file}", 1_000_000, answer =>
        {
            previews[file] = answer == null ? null : Preview(answer);
            if (offered.FirstOrDefault(m => m.Preview == file) is { } mod && modTab == 0 && Current == Page.Mods && column.FindChild($"picture_{mod.Id}", true, false) is TextureRect shown)
                shown.Texture = previews[file];
        });
        return null;
    }

    private Texture2D? Pictured(Mods.Found mod)
    {
        string name = $"{mod.Place} {mod.Its!.Info.Version}";
        if (!previews.TryGetValue(name, out var known) || mod.Mine) // the player may be changing it
            previews[name] = known = Mods.Read(mod.Its, "preview") is { } file ? Preview(file) : null;
        return known;
    }

    private static Texture2D? Preview(byte[] file)
    {
        try
        {
            Mod.SizeOf(file);
            using var picture = Sounds.Unpacked(file);
            return picture == null ? null : ImageTexture.CreateFromImage(picture);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private void Install(ModInfo mod)
    {
        if (arriving.ContainsKey(mod.Id))
            return;
        failed.Remove(mod.Id);
        string to = Mods.Arriving(mod.Id);
        var request = arriving[mod.Id] = new HttpRequest { DownloadFile = to, UseThreads = true, BodySizeLimit = (int)Math.Min(mod.Size, Mod.MostPacked), Timeout = 1800 };
        AddChild(request);
        async void Done(bool there)
        {
            string problem = there ? await Main.Elsewhere(() => Same(to, mod) ? Mods.Take(to) : "it was damaged on the way") : "no connection";
            if (!IsInstanceValid(this))
                return;
            arriving.Remove(mod.Id);
            request.QueueFree();
            if (problem != "")
            {
                GD.PushWarning($"{mod.File}: {problem}");
                File.Delete(to);
                failed[mod.Id] = Tr("The download did not work");
            }
            FillMods();
        }
        request.RequestCompleted += (result, status, _, _) => Done(result == (long)HttpRequest.Result.Success && status == 200);
        if (request.Request($"{ModServer}/{mod.File}", new[] { "User-Agent: Labryothek" }) != Error.Ok)
            Done(false);
        FillMods();
    }

    private static bool Same(string file, ModInfo mod)
    {
        using var content = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(content)).Equals(mod.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// How far the downloads are.
    /// </summary>
    private void Count()
    {
        foreach (var (id, request) in arriving)
            if (Current == Page.Mods && column.FindChild($"get_{id}", true, false) is Button button)
                button.Text = request.GetBodySize() > 0 ? $"{100L * request.GetDownloadedBytes() / request.GetBodySize()} %" : "…";
    }

    /// <summary>
    /// A mod from anywhere on the phone, where nobody can look into the folder.
    /// </summary>
    private void LoadMod() => Editor.PickFile(this, FileDialog.FileModeEnum.OpenFile, async picked =>
    {
        string to = Mods.Arriving("picked"), problem = await Main.Elsewhere(() => Editor.Copy(picked, to, Mod.MostPacked) ? Mods.Take(to) : "it cannot be read");
        modTab = 1;
        FillMods();
        if (problem != "")
            OS.Alert($"{Tr("This file is not a mod the game can use.")}\n{problem}", "Labryothek");
    });
}
