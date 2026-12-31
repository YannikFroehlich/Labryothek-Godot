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
        ulong end = Time.GetTicksMsec() + (ulong)(most * (OS.HasFeature("mobile") ? 10000 : 1000)); // an emulator draws a few pictures a second
        // The game counts at most 0.1 s per picture: a processor that draws, as in the CI, gets as many pictures as that needs
        for (int pictures = 0; !done() && (Time.GetTicksMsec() < end || pictures < most * 10); pictures++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Expect(done(), what);
    }

    /// <summary>
    /// The menu under fingers: all of it is large enough and on the screen, a finger pushes a page that is higher, and nothing is there that only a PC can do.
    /// Needs "--finger=58 --wide=1600 --tall=1000" (a tablet) or "--finger=90 --wide=2000" (a phone).
    /// </summary>
    private async Task CheckPhone()
    {
        float finger = float.Parse(Argument("finger")!);
        async Task Look(string name)
        {
            await Wait(0.6f);
            await Shot($"phone_{name}");
            var buttons = menu.FindChildren("*", "Button", true, false).Cast<Button>().Where(b => b.IsVisibleInTree()).ToList();
            Expect(buttons.All(b => b.Size.Y >= finger - 1), $"{name}: too low: {string.Join(", ", buttons.Where(b => b.Size.Y < finger - 1).Select(b => $"{b.Text} {b.Size.Y:0}"))}");
            Expect(buttons.All(b => b.GetGlobalRect().End.X <= menu.Size.X), $"{name}: too wide");
            Expect(!buttons.Any(b => b.Text is "Level Builder" or "Open folder" or "Borderless"), $"{name}: only for a PC");
        }
        ShowMainMenu();
        for (int i = 0; i < Menu.WelcomePages; i++)
        {
            menu.ShowWelcome(i);
            await Look($"welcome{i}");
        }
        foreach (var page in new[] { Menu.Page.Main, Menu.Page.Story, Menu.Page.Deeds, Menu.Page.Together, Menu.Page.Pause })
        {
            menu.Open(page);
            await Look($"{page}".ToLowerInvariant());
        }
        await LookAtMods(Look);
        menu.OpenChapter(0);
        await Look("chapter");
        for (int own = 0; own < 5; own++)
        {
            options["own"] = own;
            menu.Open(Menu.Page.NewGame);
            await Look($"new{own}");
        }
        Directory.CreateDirectory(Editor.Folder);
        for (int i = 1; i < 10; i++)
            File.Copy(TestMap($"Medium/Medium{i}.json"), Path.Combine(Editor.Folder, $"Medium{i}.json"), true);
        options["own"] = 1;
        menu.Open(Menu.Page.NewGame);
        await Look("own");
        options.Reset("own");
        for (int i = 0; i < 6; i++)
        {
            menu.ShowTab(i);
            await Look($"settings{i}");
        }

        Input.EmulateTouchFromMouse = true; // or the engine takes this for a PC without a touch screen
        var window = GetViewport().GetFinalTransform();
        async Task Push(Control from, Vector2 by)
        {
            var at = from.GetGlobalRect().GetCenter();
            Input.ParseInputEvent(new InputEventScreenTouch { Position = window * at, Pressed = true });
            for (int i = 1; i <= 6; i++)
            {
                await Wait(0.04f);
                Input.ParseInputEvent(new InputEventScreenDrag { Position = window * (at + by * i / 6), Relative = window.BasisXform(by / 6) });
            }
            Input.ParseInputEvent(new InputEventScreenTouch { Position = window * (at + by), Pressed = false });
            await Wait(0.5f);
        }
        ScrollContainer List() => menu.FindChildren("*", "ScrollContainer", true, false).Cast<ScrollContainer>().Last();
        menu.ShowTab(0);
        await Wait(0.3f);
        await Push(Slider("view"), new Vector2(130, 8));
        float wider = options["view"];
        Expect(wider > 78, $"a finger moves a slider: {wider}");
        await Push(Slider("view"), new Vector2(5, -150));
        Expect(List().ScrollVertical > 60 && options["view"] == wider, $"and pushes the page from there: {List().ScrollVertical}, {options["view"]}");
        List().ScrollVertical = 0;
        await Wait(0.2f);
        var off = menu.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == "Off");
        await Push(off, new Vector2(5, -150));
        Expect(List().ScrollVertical > 60 && !off.ButtonPressed, $"and from a button: {List().ScrollVertical}");
        if (Argument("mods") != null)
        {
            menu.OpenMods();
            await UntilDone(() => ModButton("get_three-old-plans") != null, 12, $"the mods: {Shown()}");
            await Wait(0.3f);
            await Push((Control)menu.FindChild("picture_three-old-plans", true, false), new Vector2(5, -150));
            Expect(List().ScrollVertical > 40 || List().GetVScrollBar() is var bar && bar.MaxValue <= bar.Page, $"and the list of the mods from any of them: {List().ScrollVertical}");
        }

        menu.Waiting("");
        await Wait(0.3f);
        var field = (LineEdit)menu.FindChild("address", true, false);
        field.GrabFocus();
        menu.Cover(menu.Size.Y * 0.55f);
        await Wait(0.3f);
        await Shot("phone_keyboard");
        Expect(field.GetGlobalRect().End.Y <= menu.Size.Y * 0.45f, $"what is typed stays above the keyboard: {field.GetGlobalRect().End.Y:0} of {menu.Size.Y:0}");
        menu.Cover(0);
        menu.OpenVictory(null, 83.2, 90, 1);
        await Wait(1.5f);
        await Look("victory");
    }

    /// <summary>
    /// Plays with fingers: walks and looks round at once, presses the buttons, and nothing is held any more when a menu opens.
    /// </summary>
    private async Task CheckTouch()
    {
        var window = GetViewport().GetFinalTransform(); // there the fingers are, in its pixels
        async Task Finger(int index, Vector2 at, bool down)
        {
            Input.ParseInputEvent(new InputEventScreenTouch { Index = index, Position = window * at, Pressed = down });
            await Wait(0.1f);
        }
        async Task Slide(int index, Vector2 to, Vector2 by)
        {
            Input.ParseInputEvent(new InputEventScreenDrag { Index = index, Position = window * to, Relative = window.BasisXform(by) });
            await Wait(0.1f);
        }
        async Task Tap(Vector2 at)
        {
            await Finger(3, at, true);
            await Finger(3, at, false);
        }
        game.Ghost = null;
        (options["sprinttoggle"], options["sneaktoggle"]) = (0, 0);
        Vector2 free = GetViewport().GetVisibleRect().Size / 2, thumb = touch.Middle("walk");
        await Tap(free);
        Expect(Controls.Touching && touch.IsVisibleInTree() && prompt.Shown == "" == !prompt.Visible, "a finger brings the buttons");
        await Shot("touch");

        PutPlayerAtStart();
        game.MovePlayerTo((int)x, (int)z);
        var (from, turned) = (new Vector2(x, z), yaw);
        await Finger(0, thumb, true);
        await Slide(0, thumb + new Vector2(0, -110), new Vector2(0, -110));
        await Wait(0.2f);
        Expect(from.DistanceTo(new Vector2(x, z)) > 0.2f && yaw == turned, $"walks and does not turn ({from.DistanceTo(new Vector2(x, z)):0.00}, {yaw - turned:0.00})");
        await Finger(1, free, true);
        await Slide(1, free + new Vector2(100, 0), new Vector2(100, 0));
        Expect(Mathf.IsEqualApprox(yaw - turned, 100 * Touch.Turning, 0.01f) && walkWay.Y > 0.9f, $"looks round while it walks ({yaw - turned:0.00}, {walkWay.Y:0.00})");
        await Finger(1, free, false);
        yaw = turned;
        PutPlayerAtStart();
        await Finger(1, touch.Middle("sprint"), true);
        Expect(sprinting, "sprints while the button is held");
        await Shot("touch_sprint");
        await Finger(1, touch.Middle("sprint"), false);
        Expect(!sprinting, "and no longer");
        (options["sprinttoggle"], options["sneaktoggle"]) = (1, 1);
        PutPlayerAtStart();
        await Slide(0, thumb + new Vector2(0, -100), new Vector2(0, 10)); // new options let go of everything
        await Tap(touch.Middle("sprint"));
        Expect(sprinting, "sprint stays on");
        await Tap(touch.Middle("sneak"));
        Expect(sneaking && !sprinting, "sneak stays on");
        await Tap(touch.Middle("sneak"));
        Expect(!sneaking, "and goes off");
        options.Reset("sprinttoggle", "sneaktoggle");
        await Tap(touch.Middle("hint"));
        Expect(hintWay != null, "shows the way");

        await Tap(touch.Middle("pause"));
        Expect(menu.Visible && menu.Current == Menu.Page.Pause && !touch.IsVisibleInTree() && !Input.IsActionPressed("forward"), "pause lets go of the joystick");
        await Press(Key.Back);
        Expect(!menu.Visible, "back goes on");
        await Press(Key.Back);
        Expect(menu.Visible, "back pauses");
        Play();
        Notification((int)NotificationApplicationPaused);
        Expect(menu.Visible && menu.Current == Menu.Page.Pause, "in the background it pauses, too");
        Play();
        await Finger(0, thumb, false);
        await Finger(0, thumb, true);
        Expect(!Input.IsActionPressed("forward"), "a finger that only lies there does nothing");
        await Finger(0, thumb, false);
        await Finger(0, touch.Middle("lean_right"), true);
        Expect(Input.GetAxis("lean_left", "lean_right") > 0.9f, "leans");
        await Finger(0, touch.Middle("lean_right"), false);

        KeepFree(100); // as on a phone with its camera in the screen
        ApplyOptions();
        await Wait(0.1f);
        Expect(touch.GetChildren().OfType<Panel>().Concat(new Control[] { frameRate, keyIcons, minimap, clock }).Select(c => c.GetGlobalRect()).All(r => r.Position.X >= 100 && r.End.X <= 2 * free.X - 100), "nothing below the camera");
        PutPlayerAtStart();
        from = new Vector2(x, z);
        await Finger(0, touch.Middle("walk"), true);
        await Slide(0, touch.Middle("walk") + new Vector2(0, -110), new Vector2(0, -110));
        await Wait(0.2f);
        Expect(from.DistanceTo(new Vector2(x, z)) > 0.2f, "the joystick has moved with them");
        await Finger(0, touch.Middle("walk"), false);

        var wardrobe = maze.Wardrobes.Values.First();
        StandBefore(wardrobe.Front, wardrobe.Inside);
        game.MovePlayerTo((int)x, (int)z);
        await Wait(0.3f);
        Expect(prompt.Shown.StartsWith("Touch hide "), $"says which button: {prompt.Shown}");
        lessonCaps.Show((new[] { "Touch look" }, "Look around"), (new[] { "Touch walk" }, "Walk"), (new[] { "Touch lean_left", "Touch lean_right" }, "Look round corners"));
        await Shot("touch_prompt");
        lessonCaps.Show();
        await Tap(prompt.GetGlobalRect().GetCenter());
        Expect(hideTime >= 0, "a finger on the text does it, too");
        await UntilDone(() => hideTime < 0, 6, "in the wardrobe");
        await Tap(touch.Middle("hide"));
        Expect(hideTime >= 0, "and out again");

        Input.ParseInputEvent(new InputEventMouseMotion { Relative = new Vector2(3, 0) });
        await Wait(0.1f);
        Expect(!touch.Visible && !prompt.Shown.StartsWith("Touch"), "the mouse takes the buttons away");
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

    /// <summary>
    /// The observatory, and Balthasar who only moves while nobody looks. With "--only=stars".
    /// </summary>
    private async Task CheckStars()
    {
        testMaze = null;
        (options["torch"], options["ghost"], options["realm"]) = (1, 1, 0);
        menu.Open(Menu.Page.NewGame);
        await Click("Observatory");
        Expect(options.Ghosts == Haunting.Balthasar, "Balthasar comes with the place");
        foreach (string language in new[] { "en", "de", "fr", "ru" })
        {
            TranslationServer.SetLocale(language);
            menu.Open(Menu.Page.NewGame);
            await Shot($"stars_menu_{language}");
        }
        TranslationServer.SetLocale("en");
        await Click("Library");
        Expect(options.Ghosts == Haunting.Ansgar, "and stays there");
        options.SetText("story", "chapters", $"{Story.Chapters.Length}");
        menu.Open(Menu.Page.Story);
        await Shot("stars_story");
        menu.OpenChapter(Story.LightsOut + 1);
        await Shot("stars_chapter");
        await Click("Begin");
        Expect(sky != null && game.Ghost is { Clockwork: true } && figure is BrassFigure, "the observatory and Balthasar");
        await Shot("stars_start");
        notice.Stop();
        var (ghost, its) = (game.Ghost!, (BrassFigure)figure!);
        game.Ghost = null;
        its.Visible = false;

        void Look(Vector3 from, Vector3 at)
        {
            (x, z) = (from.X, from.Z);
            ground = FloorAt(x, z);
            (yaw, pitch) = (Mathf.Atan2(at.X - x, z - at.Z), Mathf.Atan2(at.Y - ground - EyeHeight, new Vector2(at.X - x, at.Z - z).Length()));
            game.MovePlayerTo((int)x, (int)z);
        }
        Vector3 At(Spot s, float high) => new((float)s.X, FloorAt((float)s.X, (float)s.Z) + high, (float)s.Z);
        // The rooms, from their doors, and the sky
        foreach (var (room, i) in plan!.Rooms.OrderByDescending(r => r.Tall).ThenByDescending(r => r.Reach).Take(4).Select((r, i) => (r, i)))
        {
            var door = plan.Arches.Select(a => a.At).MinBy(a => room.Distance(a));
            Look(At(door, 0), At(room.Middle, room.Tall ? 1.5f : 1));
            await Wait(0.3f);
            await Shot($"stars_room{i}");
            Look(At(door, 0), At(room.Middle, 3.4f));
            await Wait(0.2f);
            await Shot($"stars_roof{i}");
        }
        foreach (string kind in new[] { "palm", "ficus" })
            if (plan.Things.FirstOrDefault(t => Instruments(kind, t.Kind)) is { } thing && plan.Corridors.SelectMany(c => c.Line).Concat(plan.Rooms.Select(r => r.Middle)).Where(s => plan.Clear(s, thing.At)).MinBy(s => Math.Abs((s - thing.At).Length - 1.3)) is var stand)
            {
                Look(At(stand, 0), At(thing.At, 0.6f));
                await Wait(0.2f);
                await Shot($"stars_{kind}");
            }
        static bool Instruments(string like, string kind) => like == "palm" ? kind is "palm" or "bigleaf" or "dragontree" : kind is "ficus" or "shrub" or "ivystand";

        // Straight ways: he stands at one end, the player at the other
        var way = plan.Corridors.SelectMany(c => Enumerable.Range(0, c.Line.Count).SelectMany(a => Enumerable.Range(a + 1, c.Line.Count - a - 1).Select(b => (From: c.Line[a], To: c.Line[b])))).Where(w => (w.From - w.To).Length < 9 && plan.Clear(w.From, w.To, low: true)).MaxBy(w => (w.From - w.To).Length);
        Look(At(way.From, 0), At(way.To, 1));
        await Wait(0.2f);
        float before = sky!.LightEnergy;
        StarFell(1);
        await Wait(0.9f);
        Expect(sky.LightEnergy > before + 0.5f && StarFalls, "a star falls");
        await Shot("stars_falls");
        pitch = 1.1f;
        await Wait(0.3f);
        await Shot("stars_falls_above");
        await UntilDone(() => !StarFalls && sky.LightEnergy < 0.05f, 8, "and is gone");

        game.Ghost = ghost;
        var middle = way.From + (way.To - way.From) * 0.75;
        ghost.Mirror(middle.X, middle.Z, 0, GhostMood.Wandering);
        Look(At(way.From, 0), At(way.To, 0.8f));
        yaw += Mathf.Pi; // not looking
        calmFor = 99;
        await UntilDone(() => ghost.Mood == GhostMood.Hunting, 3, "finds the player");
        await Wait(0.4f);
        var was = new Vector2((float)ghost.X, (float)ghost.Z);
        yaw += Mathf.Pi;
        await Wait(0.15f);
        Expect(Watching && ghost.Mood == GhostMood.Watched, "looked at");
        var stood = new Vector2((float)ghost.X, (float)ghost.Z);
        notice.Stop();
        await Shot("stars_far");
        await Wait(0.5f);
        Expect(stood == new Vector2((float)ghost.X, (float)ghost.Z) && stood.DistanceTo(was) < 1, "stands still");
        yaw += Mathf.Pi;
        await UntilDone(() => Distance(its) < 1.5f, 5, "comes closer behind the back");
        yaw += Mathf.Pi;
        await Wait(0.2f);
        Expect(caught == 0 && ghost.Mood == GhostMood.Watched, "stopped again");
        await Shot("stars_near");
        pitch = 0.25f;
        await Wait(0.1f);
        await Shot("stars_face");
        await UntilDone(() => ghost.Mood == GhostMood.RunDown, 12, "his spring runs down");
        await Wait(1.2f);
        pitch = -0.2f;
        await Shot("stars_down");
        Expect(run.Outstared, "counted");
        yaw += Mathf.Pi;
        await UntilDone(() => caughtTime > 0.3f, 25, "gets up and catches who stays");
        await Shot("stars_caught");
        await UntilDone(() => caughtTime < 0, 5, "back at the start");
        Expect(ghost.Mood == GhostMood.Wandering, "begins anew");
        options["ghost"] = 1;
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
            Expect(Ghosts.Count() == new[] { 0, 1, 1, 2, 1 }[(int)Story.Chapters[i].Ghosts], $"its ghosts: {i + 1}");
            Expect(Realm != Realm.Cellar || water != null, "the cellar is wet");
            Expect(Realm != Realm.Attic || boards.Count > 5, "loose boards");
            Expect(Realm == Realm.Observatory == (sky != null), "a sky over it");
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
        Expect(new[] { "first", "tower", "riddle", "cellar", "attic", "nightmare", "story", "observatory", "laststar" }.All(d => Records.Has(options, d)), "achievements");
        await Click("Main menu");
        Expect(menu.Chapter < 0 && options.Told == null, "the story ends");
        await Click("Achievements");
        await Shot("deeds");
        var tally = Records.Of(options);
        Expect(tally.Wins == Story.Chapters.Length && tally.Seconds > 1 && tally.Caught >= 1, $"statistics: {tally}");
        Engine.TimeScale = 1;
    }

    /// <summary>
    /// Leaves mazes in the middle and goes on with them; and what makes a phone vibrate.
    /// </summary>
    private async Task CheckKept()
    {
        Engine.TimeScale = 3;
        testMaze = null;
        (options["ghost"], options["difficulty"], options["torch"]) = (3, 1, 1);
        // Leaves to the main menu, through the file, and goes on
        async Task Return(string what)
        {
            Pause();
            var file = new Options(Path.Combine(checkFolder!, "settings.cfg"));
            file.SetText("run", "kept", options.Text("run", "kept"));
            await Click("Main menu");
            Expect(menu.Kept != null && backdrop, $"{what}: is kept");
            options.SetText("run", "kept", new Options(Path.Combine(checkFolder!, "settings.cfg")).Text("run", "kept"));
            var again = KeptRun.Read(options.Text("run", "kept"));
            Expect(again != null, $"{what}: can be read again");
            menu.Kept = again;
            await Wait(0.3f);
            await Shot($"kept_{what}_menu");
            await Click("Continue");
            Expect(!InMenu && !backdrop && plan != null && kept, $"{what}: goes on");
        }
        List<Vector3> Lying() => lighters.Append(diaryPage).OfType<Node3D>().Select(FrontOf).ToList();
        double Counted() => Records.Of(options).Seconds;

        menu.Open(Menu.Page.Main);
        await Click("Play");
        await Click("Start game");
        Expect(plan is { Riddle: not null } && Nightmare && menu.Kept == null, "a riddle and both ghosts");
        played = 5;
        Pause();
        Expect(menu.Kept == null, "a few seconds are not worth it");
        Play();
        // As far as a door that is open, a book that is pulled and a shelf that has moved
        await PlayThrough(() => plan!.Doors.Any(d => d.Open) || plan.Riddle!.Pulled > 0 && game.HasKey(KeyColor.Gold));
        await PlayThrough(() => plan!.Doors.Any(d => d.Open));
        int from = plan!.Shelves.Keys.First(), to = Enumerable.Range(0, plan.Corridors.Count).First(c => plan.ShelfFits(c, from));
        MoveShelf(from, to);
        lighters[0].GetParent().RemoveChild(lighters[0]);
        level.AddChild(lighters[0]);
        LayInto(lighters[0], maze.Nooks.First(n => Lying().All(l => l.DistanceTo(n.Front) > 1)));
        await Wait(0.5f);
        PutPlayerAtStart();
        var line = plan.Corridors[0].Line;
        (x, z, yaw, pitch) = ((float)line[line.Count / 2].X, (float)line[line.Count / 2].Z, 2, 0.3f);
        game.MovePlayerTo((int)x, (int)z);
        (fuel, played, caught) = (47, 100, 2);
        run = run with { Hinted = true };
        dreadDark = float.MaxValue;
        var was = (code, new Vector2(x, z), plan.Doors.Select(d => d.Open).ToList(), plan.Shelves.Keys.Order().ToList(), plan.Riddle!.Pulled, plan.Secret == null, Enum.GetValues<KeyColor>().Where(game.HasKey).ToList(), Lying(), locks.Keys.Count());
        await Shot("kept_before");
        var old = plan;
        await Return("maze");
        Expect(plan != old && code == was.code && new Vector2(x, z).DistanceTo(was.Item2) < 0.05f && Mathf.Abs(yaw - 2) < 0.1f, $"the same maze and place: {code} {x:0.0} {z:0.0} {yaw:0.0}, before {was}");
        Expect(plan!.Doors.Select(d => d.Open).SequenceEqual(was.Item3) && was.Item3.Contains(true) && plan.Shelves.Keys.Order().SequenceEqual(was.Item4) && shelvesInPlan.Keys.Order().SequenceEqual(was.Item4), "doors and shelves");
        Expect(plan.Riddle!.Pulled == was.Pulled && plan.Secret == null == was.Item6 && secretShelf!.Visible == !was.Item6, "the riddle");
        Expect(Enum.GetValues<KeyColor>().Where(game.HasKey).SequenceEqual(was.Item7) && locks.Keys.Count() == was.Item9 && was.Item7.All(k => keyIcons.GetNode<Control>($"{k}").Modulate.A == 1), "the keys");
        Expect(Lying().Zip(was.Item8).All(p => p.First.DistanceTo(p.Second) < 0.05f) && Lying().Count == was.Item8.Count, $"what lies around: {string.Join(" ", Lying())}, before {string.Join(" ", was.Item8)}");
        Expect(fuel is > 44 and <= 47 && played is >= 100 and < 104 && caught == 2 && run.Hinted, $"torch, time and how often caught: {fuel:0.0} {played:0.0} {caught}");
        Expect(Ghosts.Count() == 2 && Ghosts.All(g => (new Spot(g.X, g.Z) - new Spot(x, z)).Length > 5 && g.Mood != GhostMood.Hunting), "the ghosts are elsewhere");
        Expect(Math.Abs(Counted() - 100) < 1 && Records.Of(options).Caught == 2, $"counted once: {Records.Of(options)}");
        dreadDark = float.MaxValue;
        await Wait(1.5f);
        await Shot("kept_after");
        var open = plan.Doors.First(d => d.Open);
        Expect(plan.Clear(open.At + open.Way * 0.6, open.At - open.Way * 0.6), "through the open door");

        // Out of a wardrobe
        var wardrobe = maze.Wardrobes.Values.First();
        StandBefore(wardrobe.Front, wardrobe.Inside);
        game.MovePlayerTo((int)x, (int)z);
        Interact();
        await UntilDone(() => game.PlayerHidden, 8, "in the wardrobe");
        await Return("wardrobe");
        Expect(!game.PlayerHidden && new Vector2(x - wardrobe.Front.X, z - wardrobe.Front.Z).Length() < 0.05f, "stands before the wardrobe");

        // To the end, from there
        double before = played;
        await PlayThrough();
        await UntilDone(() => menu.Visible, 10, "it can be finished");
        Expect(menu.Current == Menu.Page.Victory && menu.Kept == null && options.Best(RecordName) >= before, "its best time counts, and nothing is left of it");
        Expect(Math.Abs(Counted() - played) < 1 && Records.Of(options) is { Wins: 1, Caught: >= 2 }, $"all of it counted once: {Records.Of(options)}, {played:0.0}");
        await Click("Main menu");
        Expect(!menu.FindChildren("*", "Button", true, false).Cast<Button>().Any(b => b.Text == "Continue"), "nothing to go on with");

        // The last chapter, with the book in the hands; then caught
        menu.OpenChapter(Story.LightsOut);
        await Click("Begin");
        TakeBook();
        (played, dreadDark) = (30, float.MaxValue);
        await Return("chapter");
        Expect(plan!.Homewards && goal.Taken && wayHome != null && menu.Chapter == Story.LightsOut && options.Ghosts == Haunting.Nightmare && notice.Text == "You have the golden book", "still carries the book");
        dreadDark = float.MaxValue;
        await Wait(0.5f);
        Catch(figure!);
        await Return("caught");
        Expect(!plan!.Homewards && !goal.Taken && new Vector2(x, z).DistanceTo(new((float)plan.Start.X, (float)plan.Start.Z)) < 0.05f && caughtTime < 0 && caught == 1, "back at the start without it");
        // Another maze from the main menu takes its place only later, one from the pause menu at once
        Pause();
        await Click("Main menu");
        var chapter = menu.Kept;
        await Click("Play");
        await Click("Start game");
        await UntilDone(() => !Loading, 10, "the maze behind the menu begins");
        Pause();
        Expect(menu.Kept == chapter && menu.Chapter < 0, "the chapter is still there");
        Play();
        played = 20;
        Pause();
        Expect(menu.Kept != chapter && menu.Kept?.Chapter == -1, "now this maze is kept");
        await Click("New maze");
        Expect(menu.Kept == null && !InMenu, "given up");

        // The maze of a day that is over, and one from the level builder
        options["own"] = 3;
        menu.Open(Menu.Page.NewGame);
        await Click("Start game");
        played = 20;
        Pause();
        var day = menu.Kept! with { Record = "daily20200101-1", Code = $"{MapCode.Daily(new(2020, 1, 1), 1)}" };
        await Click("Main menu");
        menu.Kept = day;
        await Return("daily");
        Expect(RecordName == "daily20200101-1" && code == MapCode.Daily(new(2020, 1, 1), 1), "still the maze of that day");
        Pause();
        await Click("Main menu");
        Directory.CreateDirectory(Editor.Folder);
        string drawnFile = Path.Combine(Editor.Folder, "Kept.json");
        File.WriteAllText(drawnFile, Draft.From(GeneratePlan(0, new Random(4))).ToJson());
        options["own"] = 1;
        options.SetText("maps", "own", "Kept.json");
        menu.Open(Menu.Page.NewGame);
        await Click("Start game");
        Expect(mapFile == drawnFile && plan != null && code == null, "a drawn maze");
        var drawnLine = plan!.Corridors[0].Line;
        (played, x, z) = (20, (float)drawnLine[drawnLine.Count / 2].X, (float)drawnLine[drawnLine.Count / 2].Z);
        var stood = new Vector2(x, z);
        string record = RecordName;
        File.Delete(drawnFile);
        await Return("drawn");
        Expect(RecordName.Contains("Kept") && stood.DistanceTo(new(x, z)) < 0.05f && code == null, $"goes on without its file: {RecordName}, before {record}");

        Buzz(0.8f, 1);
        Buzz(0.4f, 5);
        Expect(buzzing.Strength == 0.8f, "a weak one does not end a strong one");
        await Wait(3.5f);
        Buzz(0.05f, 1);
        Expect(buzzing.Strength == 0.8f, "too weak to feel");
        Buzz(0.4f, 0.1f);
        Expect(buzzing.Strength == 0.4f, "later it does");
        options.Reset("own", "ghost", "difficulty");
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
        int tale = int.Parse(Argument("chapter") ?? "-1");
        if (host && tale >= 0)
            options.SetText("story", "chapters", $"{tale}");
        await Click("Together");
        if (host && tale >= 0)
        {
            await Click("Story");
            Expect(menu.SharedChapter == Math.Min(tale, Story.Chapters.Length - 1), $"the chapter that comes next, not {menu.SharedChapter}");
            await Shot("together_story");
        }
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
        if (tale >= 0)
        {
            await CheckSharedStory(host, tale);
            return;
        }
        await UntilDone(() => PartnerPlays, 40, "both are there");
        if (!PartnerPlays)
            return;
        await Wait(0.5f);
        if (host)
        {
            GiveSign();
            await Wait(2);
        }
        else
        {
            await UntilDone(() => signMark.Visible, 10, "a sign from the host");
            Expect(notice.Text == "Look here" && minimap.Sign != null && Free(signMark.Position.X, signMark.Position.Z, 0.02f, over: true), $"it says so, and it lies in the maze: {signMark.Position}");
            await Shot("sign");
        }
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
    /// A chapter for two, with "--chapter=0" to "7" for both games: those that end a story with the book on its way, any other one up to the next chapter.
    /// </summary>
    private async Task CheckSharedStory(bool host, int tale)
    {
        await UntilDone(() => Together && menu.Visible && menu.Current == Menu.Page.Chapter && !Loading, 60, "both read the chapter");
        await Wait(0.5f);
        await Shot("together_chapter");
        if (host)
            await Wait(3);
        await Click("Begin");
        if (!host)
            Expect(!PartnerPlays && !InMenu && played == 0, "waits for the host, who still reads");
        await UntilDone(() => PartnerPlays && ready, 20, "both play");
        Expect(menu.Chapter == tale && code == Story.Chapters[tale].Code && options.Ghosts == Story.Chapters[tale].Ghosts && RecordName.StartsWith("together:"), $"chapter {tale + 1}: {menu.Chapter} {code} {RecordName}");
        var own = plan!;
        bool last = tale == Story.Chapters.Length - 1;
        if (Story.Chapters[tale].Escape)
        {
            // The guest takes the book, loses it, and carries it out; the host stands at the door and cannot win for them
            dreadDark = float.MaxValue; // nobody else is caught
            await Wait(1);
            if (!host)
                await PlayThrough(() => own.Homewards);
            await UntilDone(() => own.Homewards && carries == !host && goal.Taken && wayHome is { Visible: true }, 90, "the guest has the book");
            Expect(notice.Text == (host ? "Your partner has the golden book" : "You have the golden book"), $"it says so: {notice.Text}");
            await Shot("together_book");
            await Wait(2);
            if (!host)
                Catch(figure!);
            await UntilDone(() => !own.Homewards && !goal.Taken && wayHome is { Visible: false }, 10, "caught, and the book is back for both");
            Expect(host == (caught == 0), "only the guest was caught");
            await Wait(3);
            dreadDark = float.MaxValue;
            if (!host)
                await PlayThrough(() => own.Homewards);
            await UntilDone(() => own.Homewards, 60, "the guest has it again");
            if (host)
                await UntilDone(() => wonTime >= 0 || menu.Visible, 60, "the guest gets out");
            else
            {
                await Wait(2);
                Expect(wonTime < 0, "the host does not win at the door");
                await PlayThrough();
            }
        }
        else if (host)
            await PlayThrough();
        await UntilDone(() => menu.Visible && menu.Current == Menu.Page.Victory, 60, "both have won");
        await Shot("together_told");
        string told = options.Text("story", "chapters") ?? "0";
        Expect(told == (host || tale == 0 ? $"{tale + 1}" : "0"), $"the story goes on only from where one is: {told}");
        Expect(options.Best($"story{tale}", Story.Chapters[tale].Ghosts) == null, "no best time of one player");
        if (last)
        {
            await Wait(2);
            return;
        }
        if (host)
        {
            await Wait(1);
            await Click("Next chapter");
        }
        await UntilDone(() => plan != own && menu.Visible && menu.Current == Menu.Page.Chapter && menu.Chapter == tale + 1 && !Loading, 60, "the next chapter for both");
        await Wait(3);
        if (!host)
        {
            Disconnect();
            return;
        }
        await UntilDone(() => !Together, 15, "the partner leaves");
        await Click("Begin");
        Expect(!InMenu && menu.Chapter == tale + 1, "goes on alone");
    }

    /// <summary>
    /// The subtitles, and the menus and the game with larger texts.
    /// </summary>
    private async Task CheckCaptions()
    {
        PutPlayerAtStart();
        yaw = 0;
        await Wait(0.3f);
        effects.Vary("creak", 3);
        Expect(captions.Shown == "", "off at first");
        options["captions"] = 1;
        var here = new Vector3(x, ground, z);
        captions.Hear("ghost_step", here + new Vector3(4, 0, 0), 14); // on the right
        captions.Hear("shelf_move", here + new Vector3(0, 0, 5), 16); // behind
        captions.Hear("drip", here + new Vector3(12, 0, 0), 14);
        effects.Vary("creak", 3);
        effects.Play("menu_click");
        Expect(captions.Shown == "Heavy steps, A bookcase moves, A board creaks", $"what is near and matters: {captions.Shown}");
        await Wait(0.2f);
        var arrows = captions.FindChildren("*", "Polygon2D", true, false).Cast<Polygon2D>().ToArray();
        Expect(Mathf.IsEqualApprox(arrows[0].Rotation, Mathf.Pi / 2, 0.01f) && Mathf.IsEqualApprox(Mathf.Abs(arrows[1].Rotation), Mathf.Pi, 0.01f) && !arrows[2].IsVisibleInTree(), $"arrows: {arrows[0].Rotation} {arrows[1].Rotation}");
        await Shot("captions");
        await UntilDone(() => !captions.Shown.Contains("bookcase"), 5, "they go again");

        foreach (int size in new[] { 0, 2 })
        {
            options["textsize"] = size;
            await Wait(0.3f);
            captions.Hear("ghost_scream", here, 0);
            notice.Show("Your partner sees a ghost", "Keep the ghosts away until it is back at the door");
            await Wait(0.6f);
            await Shot($"text_{size}");
            var screen = GetViewport().GetVisibleRect();
            OpenMenu(Menu.Page.Pause);
            foreach (var page in new[] { Menu.Page.Main, Menu.Page.NewGame, Menu.Page.Story, Menu.Page.Deeds, Menu.Page.Together, Menu.Page.Settings, Menu.Page.Pause })
            {
                menu.Open(page);
                await Wait(0.2f);
                foreach (var one in menu.FindChildren("*", "Button", true, false).Cast<Button>().Where(b => b.IsVisibleInTree()))
                    Expect(one.GetGlobalRect().End.X <= screen.End.X + 1, $"{size} {page}: {one.Text} ends at {one.GetGlobalRect().End.X:0} of {screen.End.X:0}");
                await Shot($"text_{size}_{page}");
            }
            Play();
        }
        options.Reset("captions", "textsize");
        await Wait(0.2f);
        Expect(GetWindow().ContentScaleFactor == 1, "as large as before");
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

    /// <summary>
    /// What the game makes of a slow graphics card, with made-up times: one that needs 2 ms per picture on low, 4 on medium and 7 on high, times "weak".
    /// </summary>
    private async Task CheckSpeed()
    {
        int First(double weak, bool own)
        {
            options.Preset = trying = own ? 2 : 0;
            menu.Welcomed = false;
            for (int i = 0; i < 1000 && trying >= 0; i++)
                TryPreset(weak * new[] { 1, 5, 10, 17 }[options.Preset]);
            Expect(trying < 0, "comes to an end");
            return options.Preset;
        }
        options.Preset = 3;
        int all = hero.Triangles;
        options.Preset = 0;
        await UntilDone(Figure.Settle, 5, "simple figures");
        Expect(hero.Triangles < all / 2 && GetViewport().Scaling3DMode == Viewport.Scaling3DModeEnum.Bilinear, $"low: a simple figure ({hero.Triangles} of {all} triangles), simple upscaling");
        var torch = GD.Load<Shader>("res://torch.gdshader");
        bool Light() => torch.Code.Contains("#define LIGHT") && environment.AdjustmentEnabled && environment.AdjustmentColorCorrection != null;
        (chill, smear) = (0, Vector2.Zero);
        ChooseLens(0);
        Expect(Light() && lens.Shader == Glass && lensScreen.Visible, "low: simple light, and a lens that does not need to see the picture");
        ChooseLens(0.5f);
        Expect(lens.Shader == LightLens, "with fear it has to");
        smear = new(0.01f, 0);
        ChooseLens(0);
        Expect(lens.Shader == LightLens, "and while the view turns");
        Simplify();
        Expect(!lantern.ShadowEnabled && GetViewport().TextureMipmapBias > 3 && !MazeMesh.Stone.NormalEnabled && MazeMesh.Stone.RoughnessTexture == null && Carpenter.Sharp, "low: no shadow from the torch, coarse textures, plain surfaces");
        options["film"] = 0;
        Expect(environment.AdjustmentColorCorrection == null, "no film: the colours stay as they are");
        options.Reset("film");
        if (Handy)
        {
            Expect(!airPlace.Visible && !bounce.Visible && GetWindow().ContentScaleMode == Window.ContentScaleModeEnum.Viewport, "low on a phone: clear air, few pixels");
            options.Preset = 3;
            Expect(airPlace.Visible && bounce.Visible && GetWindow().ContentScaleMode == Window.ContentScaleModeEnum.CanvasItems, "ultra on a phone: mist, dark corners, light from the walls, all pixels");
        }
        options.Preset = 1;
        Expect(hero.Triangles == all, "medium: all of it");
        Expect(lantern.ShadowEnabled && GetViewport().TextureMipmapBias == 1 && MazeMesh.Stone.NormalEnabled && MazeMesh.Stone.RoughnessTexture != null && MazeMesh.Stone.ShadingMode == BaseMaterial3D.ShadingModeEnum.PerPixel && !Carpenter.Sharp, "medium: the surfaces have their details back");
        Expect(!torch.Code.Contains("#define LIGHT") && environment.AdjustmentColorCorrection == null && !environment.AdjustmentEnabled && lens.Shader == LensShader, "medium: the whole light and lens");
        Expect(First(1, own: true) == 2 && First(2, own: true) == 1 && First(5, own: true) == 0, "a card of its own: high, medium or low");
        Expect(First(1, own: false) == 1 && First(4, own: false) == 0, "one in the processor: medium or low");
        (options.Preset, trying) = (2, 2);
        options.Preset = 3;
        TryPreset(99);
        Expect(trying < 0 && options.Preset == 3, "the player's choice counts");

        double Play(double weak, bool vsync = true) // half of the time goes by the pixels
        {
            for (int i = 0; i < 60 * 60; i++)
            {
                double card = weak * (0.5 + 0.5 * share * share);
                Adapt(1 / 60f, card, Math.Min(vsync ? 60 : 999, 1000 / card));
            }
            return share;
        }
        options.Preset = 0;
        Expect(Play(8) == 1, "fast enough: all pixels");
        Expect(Play(22) is > 0.79 and < 0.95 && GetViewport().Scaling3DScale < 0.48f, $"too slow: fewer pixels, {share:0.00}");
        float then = share;
        Expect(Play(22) == then, "and it stays so, without going to and fro");
        Expect(Play(60) < 0.81 && GetViewport().Scaling3DScale >= Least - 0.001f, "never too coarse");
        Expect(Play(6) == 1, "all of them again");
        Adapt(2, 2, 20);
        Expect(share == 1, "a slow processor does not cost pixels");
        Play(60);
        options.Preset = 2;
        Expect(share == 1 && GetViewport().Scaling3DScale == 1 && lens.Shader == LensShader, "high does without");
        await Wait(0);
    }

    /// <summary>
    /// How fast the game is with little: the presets, or "--sets=aa=1;shadows=0,fog=1" on top of low, or of "--base=3". "--tall=1440" for a larger picture. In five rooms and corridors, without the ghost; "--frames=40" for each.
    /// A weak PC on a strong one: --rendering-driver d3d12 --gpu-index 1 paints with the processor (WARP), and "start /affinity 3" leaves two threads.
    /// </summary>
    private async Task CheckWeak()
    {
        options["difficulty"] = 1;
        NewMaze();
        Play();
        game.Ghost = null;
        figure!.Visible = false;
        GD.Print($"{RenderingServer.GetVideoAdapterName()}, {RenderingServer.GetVideoAdapterType()}, {RenderingServer.GetCurrentRenderingDriverName()}, {RenderingServer.GetCurrentRenderingMethod()}");
        var view = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        int frames = int.Parse(Argument("frames") ?? "40");
        var places = plan!.Rooms.OrderByDescending(r => r.Reach).Take(3).Select(r => r.Middle).Concat(plan.Corridors.Select(c => c.Line[c.Line.Count / 2]).OrderByDescending(s => LongestView(s).Far).Take(2))
            .Select(s => plan.Distance(s.X, s.Z) < -0.35 ? s : plan.Way(s, plan.Start).Skip(6).DefaultIfEmpty(plan.Start).First()).Take(int.Parse(Argument("places") ?? "5")).ToList();
        async Task Measure(string name)
        {
            var lines = new List<double[]>();
            foreach (var (place, n) in places.Select((p, i) => (p, i)))
            {
                (x, z, pitch, yaw, fuel) = ((float)place.X, (float)place.Z, 0, LongestView(place).Yaw, BurnSeconds);
                notice.Stop();
                for (int i = 0; i < 6; i++)
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var all = new List<double[]>();
                for (int i = 0; i < frames; i++)
                {
                    ulong before = Time.GetTicksUsec();
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    all.Add(new[] { (Time.GetTicksUsec() - before) / 1000.0, RenderingServer.ViewportGetMeasuredRenderTimeGpu(view), RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu(),
                        Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000, Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame), Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame) / 1000 });
                }
                lines.Add(Enumerable.Range(0, 6).Select(k => all.Select(a => a[k]).Order().ElementAt(frames / 2)).ToArray());
                if (Argument("shots") != null)
                    await Shot($"{name.Replace(':', '-').Replace('=', '-').Replace(',', '_')}_{n}");
            }
            double Mean(int k) => lines.Average(l => l[k]);
            GD.Print($"WEAK {name,-26} frame {Mean(0):0.0} ms, GPU {Mean(1):0.00} ({string.Join(" ", lines.Select(l => $"{l[1]:0.0}"))}), CPU for drawing {Mean(2):0.00}, game {Mean(3):0.00}, {Mean(4):0} draws, {Mean(5):0} k triangles, {Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed) / 1048576:0} MB");
        }
        await Wait(0.5f);
        int under = int.Parse(Argument("base") ?? "0");
        if (Argument("sets") is not { } sets)
            foreach (int preset in new[] { 0, 1, 2, 3 })
            {
                options.Preset = preset;
                await Measure(Menu.Presets[preset]);
            }
        else
            foreach (string set in sets.Split(';'))
            {
                options.Preset = under;
                options.Reset("film", "blur");
                foreach (string part in set.Split(',').Where(p => p.Contains('=')))
                    options[part.Split('=')[0]] = part.Split('=')[1].ToFloat();
                await Measure(set == "" ? Menu.Presets[under] : set);
            }
    }

    /// <summary>
    /// The menu with a controller only (its events, no real one needed).
    /// </summary>
    private async Task CheckPad()
    {
        async Task Send(InputEvent input, float wait = 0.12f)
        {
            Input.ParseInputEvent(input);
            await Wait(wait);
        }
        async Task Tap(JoyButton button)
        {
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = true }, 0.06f);
            await Send(new InputEventJoypadButton { ButtonIndex = button });
        }
        Control? On() => GetViewport().GuiGetFocusOwner();
        string Text() => On() switch { Button b => b.Text, Slider s => s.Name, _ => "nothing" };
        async Task To(string text, JoyButton way)
        {
            for (int i = 0; i < 40 && Text() != text && Text() != "Quit"; i++)
                await Tap(way);
            Expect(Text() == text, $"reaches {text}, not {Text()}");
        }
        ShowMainMenu();
        await Wait(0.5f);
        await Send(new InputEventMouseMotion { Relative = Vector2.One, Position = new Vector2(1500, 60), GlobalPosition = new Vector2(1500, 60) });
        await Tap(JoyButton.A);
        Expect(menu.Current == Menu.Page.Main, "the first press only shows where one is");
        await Shot("pad_main");
        await To("Tutorial", JoyButton.DpadDown);
        await Tap(JoyButton.DpadRight);
        await Tap(JoyButton.A);
        await Wait(0.3f);
        Expect(menu.Current == Menu.Page.Settings && Text() == "Game", $"the settings, on {Text()}");
        for (int i = 0; i < 4; i++)
            await Tap(JoyButton.RightShoulder);
        await Wait(0.2f);
        Expect(Text() == Menu.Presets[options.Preset], $"in the graphics, on the preset, not {Text()}");
        await Shot("pad_graphics");
        float before = options["graphics"];
        await Tap(JoyButton.DpadRight);
        Expect(options["graphics"] == before && Text() != Menu.Presets[options.Preset], "moving changes nothing");
        await Tap(JoyButton.DpadDown);
        await Tap(JoyButton.DpadUp);
        Expect(Text() == Menu.Presets[options.Preset], $"back on what is chosen, not {Text()}");
        await To("<", JoyButton.DpadDown);
        await Shot("pad_cycle");
        float edges = options["aa"];
        await Tap(JoyButton.DpadRight);
        Expect(options["aa"] == edges + 1, "to the right, one more");
        await Tap(JoyButton.DpadLeft);
        Expect(options["aa"] == edges && Text() == "<", "and back");
        await Tap(JoyButton.RightShoulder);
        await Wait(0.2f);
        await To("volume", JoyButton.DpadDown);
        await Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = -1 }, 1);
        await Shot("pad_slider");
        await Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = 0 });
        Expect(options["volume"] < 0.85f, $"a held stick goes on ({options["volume"]:0.00})");
        float quiet = options["volume"];
        await Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = 0.9f }, 0.2f);
        await Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = 0.5f }, 0.05f);
        await Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = 0 });
        Expect(Text() == "music" && options["volume"] == quiet, $"one push, one line, not {Text()}");
        await Tap(JoyButton.B);
        Expect(menu.Current == Menu.Page.Main && Text() == "Settings", $"back where one was, not on {Text()}");
        await Wait(0.3f);
        await To("Play", JoyButton.DpadUp);
        await Tap(JoyButton.A);
        await Wait(0.3f);
        await Shot("pad_newgame");
        Expect(Text() == "Start game", $"ready to start, on {Text()}");
        await Tap(JoyButton.DpadUp);
        Expect(On() is Button { ButtonPressed: true }, $"up to the chosen ghost, not {Text()}");
        await Send(new InputEventMouseMotion { Relative = Vector2.One, Position = new Vector2(1500, 60), GlobalPosition = new Vector2(1500, 60) });
        await Shot("pad_away");
        options.Reset("volume");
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
    /// Both sides of their page: with a server given by "--mods" there is something on it.
    /// </summary>
    private async Task LookAtMods(Func<string, Task> look)
    {
        menu.OpenMods();
        await UntilDone(() => !Shown().Contains("One moment"), 12, "the mods");
        await Wait(Argument("mods") == null ? 0 : 1); // the pictures
        await look("mods");
        if (menu.FindChildren("get_*", "Button", true, false).Cast<Button>().FirstOrDefault() is { Disabled: false } get)
        {
            get.EmitSignal(BaseButton.SignalName.Pressed);
            await UntilDone(() => Mods.All().Count > 0, 60, "a mod");
        }
        await Click("Installed");
        await look("mods_installed");
        await Click("Discover");
    }

    private Button? ModButton(string name) => menu.FindChild(name, true, false) as Button;

    private string Shown() => string.Join("|", menu.FindChildren("*", "Label", true, false).Cast<Label>().Where(l => l.IsVisibleInTree()).Select(l => l.Text));

    /// <summary>
    /// Mods from a list, in three starts with the same folder (tools/check_mods.sh does all of it): installs the three examples from "--mods=http://127.0.0.1:8100".
    /// </summary>
    private async Task CheckMods()
    {
        string[] ids = { "moonlit-library", "rainy-night", "three-old-plans" };
        testMaze = null;
        ShowMainMenu();
        await Click("Mods");
        await UntilDone(() => ids.All(id => ModButton($"get_{id}") != null), 10, $"the list: {Shown()}");
        await Wait(1.5f); // the pictures
        await Shot("mods_discover");
        Expect(ids.All(id => menu.FindChild($"picture_{id}", true, false) is TextureRect { Texture: not null }), "every mod has a picture");
        Expect(!Directory.Exists($"{checkFolder}/mods"), "nothing is there before somebody wants it");
        foreach (string id in ids) // all at once
            ModButton($"get_{id}")!.EmitSignal(BaseButton.SignalName.Pressed);
        await UntilDone(() => ids.All(id => ModButton($"get_{id}") is { Text: "Installed", Disabled: true }), 60, $"all are installed: {Shown()}");
        Expect(Mods.All() is { Count: 3 } all && all.All(m => m.On && m.Problem == "") && Mods.Read("Sounds/drip1.wav") == null, "there and on, but sounds wait for the next start");
        Expect(Shown().Contains("Sounds and looks change"), $"the page says so: {Shown()}");
        Expect(menu.FindChild("restart", true, false) != null == (Argument("finger") == null), "a PC can start it again");
        await Click("Installed");
        await Wait(0.3f);
        await Shot("mods_installed");

        options["own"] = 1;
        menu.Open(Menu.Page.NewGame);
        await Wait(0.3f);
        await Shot("mods_mazes");
        await Click("Rota");
        await Click("Start game");
        await UntilDone(() => !InMenu, 30, "a maze of a mod begins");
        Expect(plan?.Style == "own" && mapFile?.EndsWith("Rota.json") == true && plan.Keys.Count == 3, $"it is the wheel: {mapFile}");
        await Wait(0.5f);
        await Shot("mods_rota");
        string? chosen = menu.OwnFile;
        Expect(chosen == mapFile, "it is remembered");

        Pause();
        await Click("Main menu");
        menu.OpenMods();
        await Click("Discover");
        await UntilDone(() => ModButton("get_rainy-night") != null, 10, "the list again"); // it makes the buttons anew
        await Click("Installed");
        await Click("on_three-old-plans");
        Expect(menu.OwnFile == null && Mods.Mazes().Length == 0 && ModButton("on_three-old-plans") is { Text: "Off", ButtonPressed: false }, "off: its mazes are gone");
        await Click("on_three-old-plans");
        Expect(menu.OwnFile == chosen, "and on again");
        await Click("remove_moonlit-library");
        Expect(Mods.All().Count == 2 && ModButton("on_moonlit-library") == null, "taken away");

        // What somebody makes themself; a phone has no such folder
        if (Mods.Workshop != null)
        {
            foreach (var (name, about) in new[] { ("broken", "{ \"format\": 1 }"), ("mine", """{ "format": 1, "id": "rainy-night", "name": "My rain", "version": 3, "author": "Me", "text": { "en": "Better" } }""") })
            {
                Directory.CreateDirectory(Path.Combine(Mods.Workshop, name, "Mazes"));
                File.WriteAllText(Path.Combine(Mods.Workshop, name, "mod.json"), about);
            }
            File.Copy(chosen!, Path.Combine(Mods.Workshop, "mine", "Mazes", "Größe 1.json"));
            File.WriteAllText(Path.Combine(Mods.Workshop, "mine", "Idea.txt"), "");
            menu.Notification((int)NotificationApplicationFocusIn);
            Expect(Mods.All().Single(m => m.Id == "rainy-night") is { Mine: true, Its: null } && Shown().Contains("there is no preview.png"), $"it says what is missing: {Shown()}");
            File.WriteAllBytes(Path.Combine(Mods.Workshop, "mine", "preview.png"), Sounds.Asset("Pictures/maze0.png"));
            menu.Notification((int)NotificationApplicationFocusIn);
            await Wait(0.3f);
            await Shot("mods_workshop");
            Expect(Shown().Contains("My rain") && Shown().Contains(": Idea.txt") && ModButton("remove_rainy-night") == null && Shown().Contains(": \"id\" has to be"), $"one's own: {Shown()}");
            foreach (string face in new[] { "face-one", "face-two" })
            {
                string place = Path.Combine(Mods.Workshop, face);
                Directory.CreateDirectory(Path.Combine(place, "Interface"));
                File.WriteAllText(Path.Combine(place, "mod.json"), $$"""{ "format": 2, "id": "{{face}}", "name": "Face", "version": 1, "author": "Me", "text": { "en": "Colours" } }""");
                File.WriteAllText(Path.Combine(place, "Interface", "interface.json"), """{ "text": "#ffffff" }""");
                File.Copy(Path.Combine(Mods.Workshop, "mine", "preview.png"), Path.Combine(place, "preview.png"));
                Mods.Switch(face, true);
            }
            Expect(string.Join(",", Mods.All().Where(m => m.Id.StartsWith("face-") && m.On).Select(m => m.Id)) == "face-two" && Mods.All().Single(m => m.Id == "rainy-night").On, "one interface at a time, beside everything else");
            Directory.Delete(Mods.Workshop, true);
        }
        await Click("Discover");
        await Click("get_moonlit-library");
        await UntilDone(() => ModButton("get_moonlit-library")?.Text == "Installed", 60, "for the next start");
    }

    /// <summary>
    /// Every part of the interface once, to look at. With "--face=blueprint" that mod has to be on: it lies in the folder, under maps/Mods.
    /// </summary>
    private async Task CheckFace()
    {
        if (Argument("face") is { } face)
            Expect(Mods.Face?.Info.Id == face && Mods.All().Single() is { Problem: "", Unused.Count: 0 }, $"it is on: {string.Join("|", Mods.All().Select(m => $"{m.Id} {m.Problem} {string.Join(",", m.Unused)}"))}");
        ShowMainMenu();
        await Wait(2);
        async Task Look(string name)
        {
            await Wait(0.4f);
            await Shot($"face_{name}");
            Expect(menu.FindChildren("*", "Button", true, false).Cast<Button>().Where(b => b.IsVisibleInTree()).All(b => b.GetGlobalRect().End.X <= menu.Size.X), $"{name} is too wide");
        }
        await Look("main");
        menu.ShowWelcome(0);
        await Look("welcome");
        menu.Open(Menu.Page.Story);
        await Look("story");
        options["own"] = 0;
        menu.Open(Menu.Page.NewGame);
        await Look("new");
        foreach (int tab in new[] { 0, 1, 4 })
        {
            menu.ShowTab(tab);
            await Look($"settings{tab}");
        }
        menu.OpenMods();
        await UntilDone(() => !Shown().Contains("One moment"), 12, "the mods");
        await Click("Installed");
        await Look("mods");
        menu.Open(Menu.Page.Deeds);
        await Look("deeds");
        menu.OpenChapter(0);
        await Look("chapter");
        menu.Waiting("");
        await Look("together");
        menu.OpenVictory(null, 83.2, 90, 1, Deeds.All.Take(2).ToList());
        await Wait(2);
        await Look("victory");
        menu.Visible = false;
        planEditor.Visible = true;
        await Look("editor");
        planEditor.Visible = false;

        testMaze = null;
        NewMaze();
        Play();
        game.Ghost = null;
        menu.Visible = false;
        await Wait(0.9f);
        await Look("play");
        notice.Show("Gold key", "Opens every gold door", Picture("key_gold"), KeyLight(KeyColor.Gold));
        await Wait(0.8f);
        await Look("notice");
        notice.Stop();
        prompt.Show((new[] { "F" }, "Hide in the wardrobe"), (new[] { "Mouse left", "Mouse wheel", "Mouse look" }, "Look around"), (new[] { "Touch hide", "Touch sprint" }, "Sprint"));
        await Shot("face_keys");
        caughtScreen.Start();
        foreach (int time in new[] { 1, 2 })
        {
            await Wait(0.2f + 0.4f * (time - 1));
            await Shot($"face_caught{time}");
        }
        caughtScreen.Stop();
        Pause();
        await Look("pause");
        menu.Visible = hud.Visible = false;
        loading.Open();
        loading.Animate(5, 0.7f);
        await Shot("face_loading");
        loading.Visible = false;
    }

    /// <summary>
    /// The next start after <see cref="CheckMods"/>: the game sounds and looks different. Meanwhile the list has a newer Rainy Night.
    /// </summary>
    private async Task CheckModded()
    {
        Expect(!Mods.Fell && File.Exists($"{checkFolder}/mods/running"), "it is watched");
        Expect(Mods.Read("Sounds/drip1.wav") is { } drip && Sounds.Get("drip1").Data.Length is var size && size < drip.Length && size > drip.Length - 200, "the drops of the mod");
        Expect(Sounds.Get("bump").Data.Length > 0 && Mods.Read("Sounds/bump.wav") == null, "the others stay");
        using var stone = Photos.All["stone_tiles_02_color.webp"].Result.GetImage();
        var look = stone.GetPixel(300, 300);
        Expect(stone.GetWidth() == 1024 && look.B > look.R * 1.1f, $"the stone of the mod: {stone.GetWidth()}, {look}");
        Expect(!Mods.Waiting(Mods.All()), "nothing waits for another start");
        testMaze = null;
        ShowMainMenu();
        menu.Visible = false;
        await Wait(1.5f);
        await Shot("modded");
        menu.Visible = true;
        await Click("Mods");
        await UntilDone(() => ModButton("get_rainy-night") is { Text: "Update", Disabled: false }, 10, $"there is a newer one: {Shown()}");
        Expect(ModButton("get_moonlit-library") is { Text: "Installed", Disabled: true }, "the others are up to date");
        await Click("Installed");
        await Wait(0.3f);
        await Shot("mods_update");
        await Click("get_rainy-night");
        await UntilDone(() => Mods.All().Single(m => m.Id == "rainy-night") is { On: true, Its.Info.Version: 2 }, 60, "it is there");
        await UntilDone(() => ModButton("get_rainy-night") == null, 5, "nothing is newer any more");
        Expect(Shown().Contains("Sounds and looks change"), $"from the next start: {Shown()}");
    }

    /// <summary>
    /// And the start after one that never came to its end: without mods, and it says so.
    /// </summary>
    private async Task CheckFallen()
    {
        ShowMainMenu();
        Expect(Mods.Fell && Mods.All() is { Count: 3 } all && all.All(m => !m.On) && Mods.Read("Sounds/drip1.wav") == null && Mods.Mazes().Length == 0, "all mods are off");
        Expect(!File.Exists($"{checkFolder}/mods/running") && Shown().Contains("did not end properly"), $"it says so: {Shown()}");
        await Shot("mods_fallen");
        await Click("Mods");
        await UntilDone(() => Shown().Contains("cannot be reached"), 12, $"no server: {Shown()}");
        await Click("Installed");
        await Click("remove_moonlit-library");
        Expect(Mods.Fell && Shown().Contains("did not end properly"), "the others are still off");
        await Click("on_rainy-night");
        Expect(!Mods.Fell && Shown().Contains("Sounds and looks change"), "on again, from the next start");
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
            menu.Kept = new KeptRun { Code = $"{new MapCode(true, 1, 6)}", Run = new Run { Seconds = 754 } };
            menu.Open(Menu.Page.Main);
            await Look("kept");
            menu.Kept = null;
            await LookAtMods(Look);
            menu.Waiting("Waiting for your partner …", "192.168.178.100   10.0.0.100");
            await Look("waiting");
            menu.Waiting("Too many games are open. Try again later", "ABC-DEF", online: true);
            await Look("room");
            options.SetText("story", "chapters", $"{Story.Chapters.Length}");
            menu.SharedChapter = 2;
            menu.Open(Menu.Page.Together);
            await Look("shared");
            menu.SharedChapter = -1;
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
