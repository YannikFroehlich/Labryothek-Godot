using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// More checks for "--only=": the story, two players, the level builder of free shapes.
/// </summary>
public partial class Main
{
    private async Task UntilDone(Func<bool> done, float most, string what)
    {
        ulong end = Time.GetTicksMsec() + (ulong)(most * 1000);
        while (!done() && Time.GetTicksMsec() < end)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Expect(done(), what);
    }

    private void StandBefore(Vector3 front, Vector3 at) => (x, z, yaw) = (front.X, front.Z, Mathf.Atan2(at.X - front.X, front.Z - at.Z));

    /// <summary>
    /// From one place to the next with the real hands: keys, doors, books and the last step.
    /// </summary>
    /// <param name="until">Stops here.</param>
    private async Task PlayThrough(Func<bool>? until = null)
    {
        foreach (var ghost in Ghosts)
            ghost.Reset();
        dreadDark = float.MaxValue; // they stand still meanwhile
        await Walked(until);
        dreadDark = 0;
    }

    private async Task Walked(Func<bool>? until)
    {
        for (int steps = 0; steps < 14 && wonTime < 0 && until?.Invoke() != true; steps++)
        {
            foreach (var door in plan!.Doors.Where(d => !d.Open && game.HasKey(d.Color!.Value)).ToList())
            {
                var side = new[] { 1, -1 }.Select(s => door.At + door.Way * (0.9 * s)).First(s => plan.Way(new(x, z), s, b => b.Color is { } c && game.HasKey(c)).Count > 0);
                StandBefore(new((float)side.X, 0, (float)side.Z), new((float)door.At.X, 0, (float)door.At.Z));
                Interact();
                Expect(locks.Busy, $"a door out of reach at {x:0.00} {z:0.00} yaw {yaw:0.00}, door {door.At} turn {door.Turn:0.00} wide {door.Wide:0.00}, ahead {DoorAhead() != null}, caught {caughtTime}, taking {taking}, relight {relight}");
                await UntilDone(() => door.Open, 8, "the door opens");
            }
            var way = plan.WayOn(new(x, z), game.HasKey);
            if (way.Count == 0)
            {
                Expect(false, "no way on");
                return;
            }
            (x, z) = ((float)way[^1].X, (float)way[^1].Z);
            if ((way[^1] - plan.Target).Length < 0.7)
            {
                bool carried = plan.Homewards;
                (x, z) = ((float)way[^1].X + 0.2f, (float)way[^1].Z);
                for (int i = 0; i < 60 && wonTime < 0 && plan.Homewards == carried; i++)
                    Move(1, 0, false, 0.02f);
                if (plan.Homewards != carried)
                    await Wait(0.3f);
                continue;
            }
            if (locks.Keys.FirstOrDefault(k => k.Front.DistanceTo(new(x, FloorAt(x, z), z)) < 0.6f) is { At: var at, Front: var front, Color: var color } && at != default)
            {
                StandBefore(front, at);
                Interact();
                await UntilDone(() => game.HasKey(color), 5, "the key is taken");
                continue;
            }
            var riddle = plan.Riddle!;
            int before = riddle.Pulled;
            var book = signBooks[riddle.Books[before].Sign];
            StandBefore(FrontOf(book), book.Position);
            Expect(BookNear() != null, "a book out of reach");
            Interact();
            Expect(riddle.Pulled == before + 1, "the book gives way");
            if (riddle.Solved)
                await UntilDone(() => plan.Secret == null, 8, "the secret way opens");
        }
    }

    private async Task CheckStory()
    {
        Engine.TimeScale = 4;
        testMaze = null;
        options["torch"] = 1;
        for (int i = 0; i < Story.Chapters.Length; i++)
        {
            menu.Open(Menu.Page.Story);
            await Click($"{i + 1}   {Story.Chapters[i].Title}");
            Expect(menu.Current == Menu.Page.Chapter, $"chapter {i + 1} is open");
            await Shot($"chapter{i + 1}");
            await Click("Begin");
            Expect(plan != null && code == Story.Chapters[i].Code && Realm == Story.Chapters[i].Code.Realm && !InMenu, $"chapter {i + 1} begins");
            Expect(Ghosts.Count() == new[] { 0, 1, 1, 2 }[(int)Story.Chapters[i].Ghosts], $"its ghosts: {i + 1}");
            Expect(Realm != Realm.Cellar || water != null, "the cellar is wet");
            Expect(Realm != Realm.Attic || boards.Count > 5, "loose boards");
            if (plan!.Riddle is { } riddle)
            {
                StandBefore(FrontOf(note!), note!.Position);
                Interact();
                Expect(menu.Current == Menu.Page.Note, "the note can be read");
                await Shot($"note{i + 1}");
                await Click("Continue");
                Expect(!InMenu, "back from the note");
                var wrong = signBooks[riddle.Books[1].Sign];
                StandBefore(FrontOf(wrong), wrong.Position);
                Interact();
                Expect(riddle.Pulled == 0 && notice.Text == "The books slide back", "the wrong book");
                PutPlayerAtStart();
            }
            if (Story.Chapters[i].Escape)
            {
                await PlayThrough(() => plan!.Homewards);
                Expect(plan!.Homewards && wonTime < 0 && goal.Taken, "the book is carried");
                Catch(figure!);
                await UntilDone(() => caughtTime < 0, 8, "caught with the book");
                Expect(!plan!.Homewards && !goal.Taken, "the book is lost");
            }
            await PlayThrough();
            await UntilDone(() => menu.Visible, 10, $"chapter {i + 1} ends");
            await Shot($"done{i + 1}");
            GD.Print($"chapter {i + 1} after {Time.GetTicksMsec() / 1000} s: {string.Join(", ", failed)}");
        }
        Expect(new[] { "first", "tower", "riddle", "cellar", "attic", "nightmare", "story" }.All(d => Records.Has(options, d)), "achievements");
        await Click("Main menu");
        Expect(menu.Chapter < 0 && options.Told == null, "the story ends");
        await Click("Achievements");
        await Shot("deeds");
        var tally = Records.Of(options);
        Expect(tally.Wins == Story.Chapters.Length && tally.Seconds > 1 && tally.Caught >= 1, $"statistics: {tally}");
        Engine.TimeScale = 1;
    }

    /// <summary>
    /// Two of these at the same time: one with "--only=host", one with "--only=join".
    /// </summary>
    private async Task CheckTogether(bool host)
    {
        options["ghost"] = 3;
        options["difficulty"] = 1;
        menu.Open(Menu.Page.Main);
        await Click("Together");
        // "--room=file --relay=ws://127.0.0.1:8197": over the relay; the host leaves the code in the file for the guest
        string? room = Argument("room");
        OnlinePeer.Server = Argument("relay") ?? OnlinePeer.Server;
        if (room != null && host)
        {
            await Click("Open over the internet");
            string? Code() => menu.FindChildren("*", "Label", true, false).Cast<Label>().Select(l => OnlinePeer.CodeIn(l.Text)).FirstOrDefault(c => c != null);
            await UntilDone(() => Code() != null, 20, "a room with a code");
            await Shot("room");
            File.WriteAllText(room, Code());
        }
        else if (room != null)
        {
            async Task Enter(string code)
            {
                ((LineEdit)menu.FindChild("address", true, false)).Text = code;
                await Click("Join");
            }
            await Enter("222-222");
            await UntilDone(() => menu.FindChildren("*", "Label", true, false).Cast<Label>().Any(l => l.Text == "There is no open game with this code"), 15, "a wrong code is refused");
            await UntilDone(() => File.Exists(room), 40, "the code of the host");
            await Enter(File.ReadAllText(room).ToLowerInvariant());
        }
        else if (host)
            await Click("Open in this network");
        else
        {
            ((LineEdit)menu.FindChild("address", true, false)).Text = "127.0.0.1";
            for (int i = 0; i < 20 && !Together; i++)
            {
                await Click("Join");
                await Wait(2);
            }
        }
        await UntilDone(() => PartnerPlays, 40, "both are there");
        if (!PartnerPlays)
            return;
        var own = plan!;
        Expect(Ghosts.Count() == 2 && own.Riddle != null, "both ghosts and a riddle");
        foreach (var ghost in Ghosts)
            Expect(ghost.Mood != GhostMood.Hunting, "calm at first");
        // The host fetches everything, the guest watches it happen
        if (host)
            await PlayThrough(() => own.Riddle!.Solved && own.Doors.Any(d => d.Open));
        else
            await UntilDone(() => own.Riddle!.Solved && own.Doors.Any(d => d.Open) && own.Secret == null, 60, "keys, doors and books of the host");
        Expect(own.Doors.Where(d => d.Open).All(d => game.HasKey(d.Color!.Value)), "both have the key");
        await UntilDone(() => partner.Figure is { Visible: true } && partner.At != default, 5, "the partner is seen");
        // The guest runs into the ghost, which only the host leads
        if (host)
        {
            Engine.TimeScale = 1;
            (x, z) = ((float)own.Start.X, (float)own.Start.Z);
            await Wait(10);
        }
        else
        {
            await Wait(1);
            await UntilDone(() =>
            {
                if (caughtTime < 0 && caught == 0)
                    (x, z) = ((float)game.Ghost!.X, (float)game.Ghost.Z);
                return caught > 0;
            }, 15, "the guest is caught");
            await UntilDone(() => caughtTime < 0, 5, $"and goes on {caughtTime} {caught} {InMenu} {menu.Current} {partnerReady} {wonTime}");
            await Wait(2);
        }
        Expect(host ? caught == 0 : caught == 1, $"only the guest was caught, not {caught} times, at {x:0.0} {z:0.0}, start {own.Start.X:0.0} {own.Start.Z:0.0}, ghosts {string.Join(" ", Ghosts.Select(g => $"{g.X:0.0}/{g.Z:0.0} {g.Mood}"))}");
        if (!host)
            await PlayThrough();
        await UntilDone(() => menu.Visible && menu.Current == Menu.Page.Victory, 40, "both have won");
        await Shot("together");
        if (host)
        {
            await Wait(1);
            await Click("Next maze");
        }
        await UntilDone(() => plan != own && PartnerPlays, 30, "the next maze");
        if (!host)
        {
            await Wait(3); // the host has to see it begin, too
            Disconnect();
        }
        await UntilDone(() => !Together, 15, "the partner leaves");
        Expect(host == !InMenu || !host, "the other one goes on");
    }

    /// <summary>
    /// The host when the line fails: "--relay=ws://127.0.0.1:9" for a server that is not there; with "--room=file" a guest ("--only=join") comes in and is killed from outside.
    /// </summary>
    private async Task CheckLeft()
    {
        OnlinePeer.Server = Argument("relay") ?? OnlinePeer.Server;
        bool Says(string text) => menu.FindChildren("*", "Label", true, false).Cast<Label>().Any(l => l.Text == text);
        menu.Open(Menu.Page.Together);
        await Click("Open over the internet");
        if (Argument("room") is not { } room)
        {
            await UntilDone(() => Says("The server cannot be reached"), 15, "no server");
            return;
        }
        string? Code() => menu.FindChildren("*", "Label", true, false).Cast<Label>().Select(l => OnlinePeer.CodeIn(l.Text)).FirstOrDefault(c => c != null);
        await UntilDone(() => Code() != null, 20, "a room with a code");
        File.WriteAllText(room, Code());
        await UntilDone(() => PartnerPlays, 40, "both are there");
        await UntilDone(() => !Together, 60, "the partner is gone");
        Expect(!InMenu && partner.Figure is not { Visible: true }, "the host goes on alone");
    }

    private async Task CheckBuilder()
    {
        menu.Visible = false;
        planEditor.Visible = true;
        await Wait(0.3f);
        var board = planEditor.GetNode<Control>(planEditor.BoardPath);
        async Task Drag(Vector2 from, Vector2 to)
        {
            Vector2 On(Vector2 at) => board.GetGlobalRect().Position + planEditor.OnBoardAt(at);
            foreach (var (place, down) in new[] { (from, true), (to, false) })
            {
                GetViewport().PushInput(new InputEventMouseMotion { Position = On(place), GlobalPosition = On(place) }, true);
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = On(place), GlobalPosition = On(place) }, true);
            }
            await Wait(0.05f);
        }
        await Drag(new(6, 8), new(8.5f, 10.5f));
        await Drag(new(23, 8), new(25.5f, 10));
        await Drag(new(6, 22), new(9, 24));
        await Click("Corridor");
        await Drag(new(6, 8), new(23, 8));
        await Drag(new(6, 8), new(6, 22));
        await Drag(new(15, 8), new(15, 24));
        await Click("Start");
        await Drag(new(6, 8), new(6, 8));
        await Click("Golden book");
        await Drag(new(23, 8), new(23, 8));
        await Click("Key");
        await Drag(new(6, 22), new(6, 22));
        await Click("Door");
        await Drag(new(19, 8), new(19, 8));
        await Shot("builder");
        var drawn = planEditor.Drawn;
        Expect((drawn.Nodes.Count, drawn.Ways.Count, drawn.Nodes.Count(n => n.Shape != null)) == (5, 4, 3), $"drawn: {drawn.Nodes.Count} nodes, {drawn.Ways.Count} corridors");
        Expect(drawn.Problem() == "" && drawn.Ways.Count(w => w.Door != null) == 1, $"it can be played: {drawn.Problem()}");
        await Click("Undo");
        Expect(planEditor.Drawn.Ways.All(w => w.Door == null), "undo");
        await Click("Redo");
        planEditor.FindChildren("*", "LineEdit", true, false).Cast<LineEdit>().First().Text = "Free/shapes";
        await Click("Save");
        string file = Path.Combine(Editor.Folder, "Freeshapes.json");
        Expect(File.Exists(file), "saved");
        await Click("Play");
        await UntilDone(() => !InMenu && plan?.Style == "own", 20, "it is played");
        if (plan?.Style != "own")
            return;
        Engine.TimeScale = 4;
        await PlayThrough();
        await UntilDone(() => menu.Visible, 10, "it can be won");
        await Click("Back to editor");
        Expect(planEditor.Visible, "back in the level builder");
        await Click("Generate");
        await UntilDone(() => planEditor.Drawn.Nodes.Count > 20, 20, "generated");
        await Shot("builder_generated");
        await Click("Back");
        options["own"] = 1;
        menu.Open(Menu.Page.NewGame);
        await Shot("own_mazes");
        await Click("Freeshapes");
        await Click("Start game");
        await UntilDone(() => !InMenu && plan?.Style == "own" && mapFile == file, 20, "the saved maze is played");
        Engine.TimeScale = 1;
    }

    /// <summary>
    /// Needs the server of the folder Leaderboard: "--scores=http://127.0.0.1:8196".
    /// </summary>
    private async Task CheckScores()
    {
        Engine.TimeScale = 4;
        testMaze = null;
        (options["own"], options["difficulty"], options["ghost"]) = (3, 0, 1);
        menu.Open(Menu.Page.NewGame);
        Expect(!menu.FindChildren("*", "Button", true, false).Cast<Button>().Any(b => b.Text == "Today's best" && b.IsVisibleInTree()), "no list without a server");
        Menu.ScoreServer = Argument("scores") ?? "http://127.0.0.1:1";
        string Shown() => string.Join("|", menu.FindChildren("*", "Label", true, false).Cast<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text));
        async Task PlayToday()
        {
            menu.Open(Menu.Page.NewGame);
            await Click("Start game");
            await UntilDone(() => !InMenu, 20, "the daily maze begins");
            played = 40; // the check is faster than anybody
            await PlayThrough();
            await UntilDone(() => menu.Visible && menu.Current == Menu.Page.Victory, 10, "it is won");
        }
        await PlayToday();
        await Wait(4);
        Expect(!Shown().Contains("Place ") && options.Text("scores", "player") == null, "without a name nothing is sent");
        menu.Open(Menu.Page.Main);
        menu.Open(Menu.Page.NewGame);
        await Click("Today's best");
        await UntilDone(() => Shown().Contains("Nobody has found"), 10, $"an empty list: {Shown()}");
        var field = (LineEdit)menu.FindChild("scorename", true, false);
        field.Text = "Ada";
        field.EmitSignal(LineEdit.SignalName.TextChanged, "Ada");
        await PlayToday();
        await UntilDone(() => Shown().Contains("Place 1"), 10, $"the place: {Shown()}");
        menu.Open(Menu.Page.NewGame);
        await Click("Today's best");
        await UntilDone(() => Shown().Contains("Ada"), 10, $"the name is on the list: {Shown()}");
        Menu.ScoreServer = "http://127.0.0.1:1";
        menu.Open(Menu.Page.Scores);
        await UntilDone(() => Shown().Contains("cannot be reached"), 12, $"no server: {Shown()}");
        Engine.TimeScale = 1;
    }

    /// <summary>
    /// Every new page fits on the screen, in every language.
    /// </summary>
    private async Task CheckPages()
    {
        GetWindow().Size = new Vector2I(1600, 900);
        await Wait(0.3f);
        Menu.ScoreServer = "http://127.0.0.1:1"; // the list and its button are measured too
        var screen = GetViewport().GetVisibleRect();
        Expect(screen.Size.Y <= 900, $"measured at {screen.Size}");
        foreach (string language in new[] { "en", "de", "es", "fr", "pt_BR", "ru", "zh_CN" })
        {
            TranslationServer.SetLocale(language);
            async Task Look(string name)
            {
                await Wait(0.1f);
                foreach (var one in menu.FindChildren("*", "Control", true, false).Cast<Control>().Where(c => c is Button or Label or LineEdit && c.IsVisibleInTree()))
                    if (one.GetGlobalRect() is var place && !screen.Grow(1).Encloses(place) && one.FindParent("*Scroll*") == null)
                    {
                        Expect(false, $"{language} {name}: {(one is Button b ? b.Text : one is Label l ? l.Text : one.Name)} at {place}");
                        break;
                    }
                await Shot($"page_{language}_{name}");
            }
            foreach (var page in new[] { Menu.Page.Main, Menu.Page.Story, Menu.Page.Deeds, Menu.Page.Together, Menu.Page.Scores })
            {
                menu.Open(page);
                await Look(page.ToString());
            }
            menu.Waiting("Waiting for your partner …", "192.168.178.100   10.0.0.100");
            await Look("waiting");
            menu.Waiting("Too many games are open. Try again later", "ABC-DEF", online: true);
            await Look("room");
            for (int i = 0; i < Story.Chapters.Length; i++)
            {
                menu.OpenChapter(i);
                await Look($"chapter{i}");
            }
            menu.OpenNote(new[] { Sign.Sun, Sign.Moon, Sign.Star });
            await Look("note");
            foreach (int own in new[] { 0, 2, 3, 4 })
            {
                options["own"] = own;
                menu.Open(Menu.Page.NewGame);
                await Look($"new{own}");
            }
            menu.OpenVictory(null, 100, 90, 1, Deeds.All.Take(4).ToList());
            await Wait(0.7f);
            await Look("victory");
            menu.Visible = false;
            planEditor.Visible = true;
            await Wait(0.1f);
            foreach (var one in planEditor.FindChildren("*", "Control", true, false).Cast<Control>().Where(c => c is Button or Label or LineEdit && c.IsVisibleInTree()))
                Expect(screen.Grow(1).Encloses(one.GetGlobalRect()), $"{language} builder: {(one is Button b ? b.Text : one.Name)} at {one.GetGlobalRect()}");
            await Shot($"page_{language}_builder");
            planEditor.Visible = false;
            menu.Visible = true;
        }
    }
}
