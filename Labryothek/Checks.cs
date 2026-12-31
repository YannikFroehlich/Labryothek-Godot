using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The checks behind "--check=folder": the game plays itself, saves screenshots and says what went wrong.
/// </summary>
public partial class Main
{
    // ---- The way through a maze ----

    private const float PoseSeconds = 9; // the first part of the check only takes pictures

    private void MoveByItself(float dt, double delta)
    {
        if (plan != null)
        {
            WalkPlan(dt, delta);
            return;
        }
        shotAgo++;
        bool Passed(float moment) => time > moment && time - dt <= moment;

        // First a look at a wardrobe, from outside and from inside
        if (time < 3 && maze.Wardrobes.Count > 0)
        {
            var (spot, wardrobe) = maze.Wardrobes.First();
            if (Passed(0))
            {
                game.MovePlayerTo(spot.Item1, spot.Item2);
                var back = wardrobe.Front + (wardrobe.Front - wardrobe.Inside).Normalized() * 0.7f;
                (x, z, yaw, black.Visible) = (back.X, back.Z, wardrobe.Yaw + Mathf.Pi, false);
                notice.Stop();
            }
            if (Passed(0.5f))
                _ = Shot("wardrobe");
            if (Passed(0.6f))
                ToggleHide();
            if (Passed(2.9f))
                _ = Shot("inside");
            return;
        }
        if (Passed(3))
        {
            // Against a locked door
            var (door, before) = (from d in game.Map.Where(c => c.Type == CellType.Door)
                                  from c in game.Map.Where(c => c.Type == CellType.Path && Math.Abs(c.X - d.X) + Math.Abs(c.Y - d.Y) == 1) select (d, c)).FirstOrDefault();
            if (door == null) // between its key and the goal: nowhere to stand without either
            {
                lockHolds = true;
                GD.Print("no free cell beside a door, lock not tried");
                return;
            }
            (x, z, yaw) = (before.X + 0.5f, before.Y + 0.5f, Mathf.Atan2(door.X - before.X, before.Y - door.Y) + 0.2f);
            for (int i = 0; i < 20; i++)
                Move(1, 0, false, 0.02f);
            lockHolds = wasLocked && notice.Text == "Locked" && !game.Map.Any(c => c.Type == CellType.Door && c.X == (int)x && c.Y == (int)z);
            game.Respawn();
            PutPlayerAtStart();
        }
        // Then the ghost in front of the player: coming closer, listening, searching, hunting, catching
        if (time < PoseSeconds && figure != null)
        {
            var ahead = new Vector3(Mathf.Sin(yaw), 0, -Mathf.Cos(yaw));
            var place = new Vector3(x, ground, z) + ahead * (1.15f + Math.Max(0, 4.5f - time)); // comes closer first
            var (turn, mood) = time < 4.5f ? (yaw + Mathf.Pi, GhostMood.Wandering)
                             : time < 5.2f ? (yaw + Mathf.Pi, GhostMood.Listening) : time < 6 ? (yaw + Mathf.Pi * 0.8f, GhostMood.Searching) : (yaw + Mathf.Pi, GhostMood.Hunting);
            if (Passed(6))
                figure.Scream(SpottedSeconds);
            if (time < 7.5f)
                figure.Animate(dt, place, turn, mood);
            else
            {
                caughtFrom = place;
                figure.Lunge(dt, place, new Vector3(x, ground + EyeHeight, z), Math.Min(1, (time - 7.5f) / LungeSeconds));
            }
            foreach (var (moment, name) in new[] { (4.2f, "ghost_drift"), (5.15f, "ghost_listen"), (5.9f, "ghost_search"), (6.3f, "ghost_scream"), (7.4f, "ghost_hunt"), (8.3f, "ghost_caught") })
                if (Passed(moment))
                    _ = Shot(name);
            return;
        }
        if (Passed(PoseSeconds) && Argument("poses") != null)
            FinishCheck(true);
        if (Passed(PoseSeconds))
        {
            Engine.TimeScale = Argument("difficulty") == "2" ? 5 : 3; // the way with all its detours is long
            locks.DoorOpens += _ =>
            {
                doorAt = time;
                doorsOpened++;
            };
        }
        if (Passed(doorAt))
            _ = Shot("door");
        if (Passed(doorAt + 0.55f))
            _ = Shot("door_open");
        if (Passed(PoseSeconds + 2))
            _ = Shot("walk");
        if (time > 250)
        {
            FinishCheck(false);
            return;
        }

        // The walker never gets out of the way: after a few times it goes on alone, to see that the goal can be reached
        if (caught >= 3 && caughtTime < 0 && game.Ghost != null)
        {
            game.Ghost = null;
            figure!.Visible = false;
        }
        if (game.Ghost is { } ghost && !ghostShot && ghost.Sees(x, z, false)
            && new Vector2((float)ghost.X - x, (float)ghost.Z - z).Length() is > 1 and < 3)
        {
            ghostShot = true;
            yaw = Mathf.Atan2((float)ghost.X - x, z - (float)ghost.Z);
            _ = Shot("ghost");
            return;
        }

        if (shotAgo > 3)
            checkTimes.Add(delta * 1000 / Engine.TimeScale);
        // Turn towards the middle of the next cell on the way, then walk
        if (game.GetPathToGoal() is not { Count: > 0 } way)
            return;
        if (hintWay == null) // at the start and after each key
        {
            ShowHint(true);
            hintsShown++;
        }
        hintFollows &= hintWay!.SequenceEqual(way);
        foreach (int cellsAway in new[] { 3, 1 })
            if (way.Count == cellsAway && way[^1].Type == CellType.End && goalShot != cellsAway)
            {
                goalShot = cellsAway;
                _ = Shot($"goal{cellsAway}");
            }
        if (!keyShot && way.Count == 1 && way[0].Type == CellType.Key)
        {
            keyShot = true;
            _ = Shot("key");
        }
        yaw = Mathf.Atan2(way[0].X + 0.5f - x, z - way[0].Y - 0.5f);
        if (way.Take(2).Any(c => c.Type == CellType.Door && c == DoorAhead()))
        {
            Interact();
            return;
        }
        Move(1, 0, game.Ghost?.Mood == GhostMood.Hunting, dt); // walking, it would be caught
    }

    private async Task Shot(string name)
    {
        if (DisplayServer.GetName() == "headless") // nothing is drawn
            return;
        shotAgo = 0; // saving the picture takes a while: does not count
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(checkFolder!, name + ".png"));
    }

    // ---- Menus, maps and level builder ----

    private readonly List<string> failed = new();

    private void Expect(bool good, string what)
    {
        if (!good)
            failed.Add(what);
    }

    private async Task Wait(float seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async Task Click(string text)
    {
        var button = menu.GetParent().FindChildren("*", "Button", true, false).Cast<Button>().FirstOrDefault(b => (b.Text == text || b.Name == text) && b.IsVisibleInTree());
        Expect(button != null, $"button {text}");
        if (button == null)
            return;
        button.ReleaseFocus(); // one that has it already would stay where it is
        button.GrabFocus(); // scrolls it into view
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ClickAt(button.GetGlobalRect().GetCenter());
    }

    private HSlider Slider(string option) => menu.FindChildren("*", "HSlider", true, false).Cast<HSlider>().First(s => s.Name == option);

    private async Task ClickAt(Vector2 place)
    {
        foreach (bool down in new[] { true, false })
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = place, GlobalPosition = place }, true);
        await Wait(0.15f);
    }

    private async Task Win() // hops along the way and walks the last step
    {
        List<Cell> way;
        while ((way = game.GetPathToGoal()!).Count > 1 || way[0].Type != CellType.End)
        {
            game.MovePlayerTo(way[0].X, way[0].Y);
            if (way[0].Type == CellType.Key)
                game.TakeKey(way[0].KeyColor);
        }
        foreach (var door in game.Map.Where(c => c.Type == CellType.Door))
            game.Unlock(door);
        (x, z, caughtTime) = (game.Player.X + 0.5f, game.Player.Y + 0.5f, -1);
        yaw = Mathf.Atan2(way[0].X + 0.5f - x, z - way[0].Y - 0.5f);
        for (int i = 0; i < 100 && wonTime < 0; i++)
            Move(1, 0, false, 0.02f);
        await Wait(1);
        await Shot("win");
        for (int i = 0; i < 40 && !menu.Visible; i++) // slow frames make it come later
            await Wait(0.25f);
        await Wait(0.6f);
        Expect(menu.Visible && menu.Current == Menu.Page.Victory, "victory screen");
    }

    private async Task Press(Key key, bool ctrl = false)
    {
        foreach (bool down in new[] { true, false })
            GetViewport().PushInput(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = down, CtrlPressed = ctrl });
        await Wait(0.15f);
    }

    /// <summary>
    /// What the game says: the task, a locked door, a key that flies to its place.
    /// </summary>
    private async Task CheckNotice()
    {
        NewMaze(test: MazeGenerator.Generate(11, new Random(8), locks: 1, halls: 1));
        options["fps"] = 1;
        game.Ghost = null;
        await Wait(0.8f);
        Expect(notice.Text == "Find the golden book", $"says what to do: {notice.Text}");
        await Shot("notice_start");
        SayLocked(game.Map.First(c => c.Type == CellType.Door));
        await Wait(0.6f);
        Expect(notice.Text == "Locked", "says that it is locked");
        await Shot("notice_locked");
        var key = game.Map.First(c => c.Type == CellType.Key);
        var place = keyIcons.GetNode<Control>(key.KeyColor.ToString());
        game.MovePlayerTo(key.X, key.Y);
        var lies = locks.Keys.First();
        (x, z) = (lies.Front.X, lies.Front.Z);
        yaw = Mathf.Atan2(lies.At.X - x, z - lies.At.Z);
        await Wait(0.3f);
        await Shot("key_shelf");
        Expect(KeyNear() != null, "the key is at hand");
        await Press(Key.F);
        await Wait(0.2f);
        await Shot("key_take");
        await Wait(0.9f);
        Expect(notice.Text == $"{key.KeyColor} key" && place.Modulate.A < 0.5f, $"shows the key: {notice.Text}");
        await Shot("notice_key");
        await Wait(1.55f);
        await Shot("notice_flies");
        await Wait(1.4f);
        Expect(notice.Text == "" && place.Modulate.A == 1, "the key is in its place");
        await Shot("notice_after");
        notice.Show("Your torch went out", "The dark hides you a little. Find a lighter");
        await Wait(0.6f);
        await Shot("notice_torch");
        NewMaze(test: testMaze);
        await Wait(0.2f);
    }

    private async Task CheckLock() // the maze that the check of the level builder draws
    {
        var way = new Dictionary<(int, int), CellType>
        {
            [(1, 1)] = CellType.Start, [(2, 1)] = CellType.Path, [(3, 1)] = CellType.Path, [(4, 1)] = CellType.Door, [(5, 1)] = CellType.End,
            [(1, 2)] = CellType.Path, [(1, 3)] = CellType.Path, [(1, 4)] = CellType.Key
        };
        NewMaze(test: (from cy in Enumerable.Range(0, 7) from cx in Enumerable.Range(0, 7)
                       select new Cell { X = cx, Y = cy, Type = way.GetValueOrDefault((cx, cy), CellType.Wall), KeyColor = KeyColor.Blue }).ToList());
        // From both sides the bits go down into the upright keyhole
        foreach (int side in new[] { -1, 1 })
        {
            locks.Unlock(game.Map.Single(c => c.Type == CellType.Door), new Vector3(4.5f + side, 0, 1.5f));
            Expect(locks.Bits.Y < -0.8f, $"the bits of the key point to {locks.Bits} from side {side}");
            locks.Stop();
        }
        await CheckDoor();
        NewMaze(test: testMaze);
        await Wait(0.2f);
    }

    /// <summary>
    /// In the main menu of a tower nobody stands in the stairs. Needs "--plan=any --tower=1".
    /// </summary>
    private async Task CheckBackdrop()
    {
        for (int i = 0; i < 6; i++)
        {
            options["difficulty"] = i % 3;
            NewMaze();
            Expect(plan!.Flights.Count > 0, "a tower");
            ShowBackdrop();
            await Wait(0.5f);
            foreach (var (who, at) in new[] { ("player", hero.Position), ("ghost", figure!.Position) })
                Expect(Mathf.Abs(FloorAt(at.X, at.Z) - at.Y) < 0.1f, $"tower {i}: the {who} stands on the floor, not {FloorAt(at.X, at.Z) - at.Y:0.00} in it");
            await Shot($"backdrop{i}");
            menu.Visible = false;
            var flight = plan.Flights[0];
            (x, z, yaw, pitch) = ((float)(flight.At.X - flight.Way.X * 2.6), (float)(flight.At.Z - flight.Way.Z * 2.6), Mathf.Atan2((float)flight.Way.X, -(float)flight.Way.Z), 0.1f);
            backdrop = false;
            await Wait(0.8f);
            await Shot($"stairs_from_below{i}");
        }
    }

    /// <summary>
    /// Pictures of some paintings that hang close to each other, high ones too. Needs "--plan=any" and a window.
    /// </summary>
    private async Task CheckPaintings()
    {
        options["difficulty"] = 1;
        NewMaze();
        Play();
        game.Ghost = null;
        figure!.Visible = false;
        var all = maze.Paintings;
        Expect(all.Count > 3, "paintings hang on the walls");
        int n = 0;
        foreach (var hung in all.OrderBy(a => all.Where(b => b != a).Min(b => b.Origin.DistanceTo(a.Origin))).Take(5))
        {
            var stand = new[] { 1.1f, 0.8f, 0.6f }.SelectMany(far => new[] { 0, 0.6f, -0.6f }.Select(a => hung.Origin + hung.Basis.Z.Rotated(Vector3.Up, a) * far)).Where(p => Free(p.X, p.Z)).DefaultIfEmpty(hung.Origin).First();
            (x, z) = (stand.X, stand.Z);
            await Wait(0.2f); // the eyes follow the stairs
            var way = hung.Origin - camera.GlobalPosition;
            (yaw, pitch) = (Mathf.Atan2(way.X, -way.Z), Mathf.Atan2(way.Y, new Vector2(way.X, way.Z).Length()));
            notice.Stop();
            await Wait(0.8f);
            await Shot($"painting{++n}");
        }
    }

    /// <summary>
    /// The fire in a fireplace and on the torch from picture to picture: it moves, but it does not leap. Needs "--plan=any" and a window.
    /// </summary>
    private async Task CheckFire()
    {
        (options["difficulty"], options["film"]) = (1, 0); // no grain
        NewMaze();
        Play();
        game.Ghost = null;
        figure!.Visible = false;
        var thing = plan!.Things.First(t => t.Kind == "fireplace");
        var (at, way) = (new Vector2((float)thing.At.X, (float)thing.At.Z), Vector2.Right.Rotated((float)thing.Turn));
        (x, z) = (at.X + way.X * 0.9f, at.Y + way.Y * 0.9f);
        (yaw, pitch) = (Mathf.Atan2(-way.X, way.Y), -0.55f);
        notice.Stop();
        await Wait(2);
        var frames = new List<Image>();
        for (int i = 0; i < 24; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var seen = GetViewport().GetTexture().GetImage();
            if (i % 3 == 0)
                seen.SavePng(Path.Combine(checkFolder!, $"fire{i:00}.png"));
            seen.Resize(160, 90, Image.Interpolation.Bilinear);
            frames.Add(seen);
            await Wait(0.05f);
        }
        var changes = frames.Zip(frames.Skip(1), (a, b) => Enumerable.Range(0, 160 * 90).Average(i => Math.Abs(a.GetPixel(i % 160, i / 160).Luminance - b.GetPixel(i % 160, i / 160).Luminance))).ToList();
        GD.Print($"fire: {changes.Average():0.0000} from picture to picture, {changes.Max():0.0000} at most");
        Expect(changes.Average() > 0.0005 && changes.Max() < 2.7 * changes.Average(), "the fire moves without leaps");
    }

    /// <summary>
    /// Without the torch no clock shines in the dark: neither its brass nor its enamel. A candle in the room lights it like the wall behind it. Needs "--plan=any" and a window;
    /// "--quality=0" to "2" for the other presets.
    /// </summary>
    private async Task CheckMetal()
    {
        options["difficulty"] = 1;
        NewMaze();
        Play();
        game.Ghost = null;
        figure!.Visible = false;
        if (Argument("quality") == null)
            options.Preset = 3;
        int n = 0;
        foreach (var thing in plan!.Things.Where(t => t.Kind == "clock").Take(3))
        {
            var at = new Vector2((float)thing.At.X, (float)thing.At.Z);
            var stand = new[] { 0.4f, -0.4f, 0, 0.9f, -0.9f }.Select(turn => at + Vector2.Right.Rotated((float)thing.Turn + turn)).Where(p => Free(p.X, p.Y)).DefaultIfEmpty(at).First();
            (x, z, yaw, pitch) = (stand.X, stand.Y, Mathf.Atan2(at.X - stand.X, stand.Y - at.Y), -0.05f);
            n++;
            float most = maze.Decor.LightNear(new Vector3(at.X, 0, at.Y), 3.5f) ? 0.45f : 0.2f;
            foreach (bool dark in new[] { false, true })
            {
                fuel = dark ? 0 : BurnSeconds;
                notice.Stop();
                await Wait(3.5f);
                await Shot($"metal{n}_{(dark ? "dark" : "torch")}");
                var seen = GetViewport().GetTexture().GetImage();
                var (wide, high) = (seen.GetWidth(), seen.GetHeight());
                var bright = Enumerable.Range(0, 100 * 100).Select(i => seen.GetPixel(wide * (40 + i % 100 / 5) / 100, high * (7 + i / 100 * 45 / 100) / 100).Luminance).Order().ElementAt(9900);
                GD.Print($"clock {n} {(dark ? "in the dark" : "by the torch")}: {bright:0.00}");
                Expect(!dark || bright < most, $"clock {n} shines in the dark: {bright:0.00}, at most {most:0.00}");
            }
        }
    }

    /// <summary>
    /// What is heard again and again has all its recordings and changes; every sound of the game can be read.
    /// </summary>
    private async Task CheckVariedSounds()
    {
        foreach (var (name, takes) in new[] { ("bump", 0), ("creak", 3), ("step_walk", 5), ("step_run", 5), ("step_sneak", 5), ("splash", 3), ("drip", 3), ("ghost_crack", 4), ("ghost_step", 3), ("book_fall", 3) })
        {
            var sound = Sounds.Varied(name, takes);
            var takesOf = Enumerable.Range(0, sound.StreamsCount).Select(sound.GetStream).ToHashSet();
            Expect(takesOf.Count == Math.Max(1, takes) && !takesOf.Contains(null!) && sound.RandomPitch > 1 && sound.RandomVolumeOffsetDb > 0, $"{name} changes with {takes} recordings");
        }
        foreach (string name in new[] { "room", "heartbeat", "goal_hum", "ghost_whisper", "ghost_breath" })
            Expect(Sounds.Loop(name) is var sound && sound.LoopEnd < sound.Data.Length / (sound.Stereo ? 4 : 2), $"{name} repeats within its recording");
        await Wait(0);
    }

    /// <summary>
    /// Records what really comes out while a door is unlocked and opens, on the way through all volumes and effects.
    /// </summary>
    private async Task CheckDoorSound()
    {
        NewMaze(learn: true);
        var door = game.Map.Single(c => c.Type == CellType.Door);
        game.MovePlayerTo(4, 5); // the key
        game.TakeKey(game.Map.First(c => c.Type == CellType.Key).KeyColor);
        await Wait(4); // it has been heard
        game.MovePlayerTo(door.X - 1, door.Y);
        (x, z, yaw) = (door.X - 0.5f, door.Y + 0.5f, Mathf.Pi / 2);
        var tape = new AudioEffectRecord();
        AudioServer.AddBusEffect(0, tape);
        await Wait(1);
        tape.SetRecordingActive(true);
        await Wait(1); // the room alone
        await Press(Key.F);
        Expect(locks.Busy, "unlocks");
        await Wait(4);
        tape.SetRecordingActive(false);
        var heard = tape.GetRecording();
        heard.SaveToWav(Path.Combine(checkFolder!, "door.wav"));
        float Loudness(float from, float to) // in dB
        {
            int rate = heard.MixRate * (heard.Stereo ? 2 : 1);
            var part = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(heard.Data)[(int)(from * rate)..(int)(to * rate)];
            double sum = 0;
            foreach (short s in part)
                sum += (double)s * s;
            return (float)(10 * Math.Log10(sum / part.Length / 32768 / 32768));
        }
        float room = Loudness(0, 0.9f), key = Loudness(1.75f, 2.5f), opening = Loudness(2.8f, 3.6f);
        GD.Print($"room {room:0} dB, key {key:0} dB, opening {opening:0} dB");
        Expect(key > -20 && opening > -22, "the key and the door can be heard clearly");
        AudioServer.RemoveBusEffect(0, AudioServer.GetBusEffectCount(0) - 1);
    }

    /// <summary>
    /// The blind ghost: does not mind who stands before it, comes when they walk. With "--only=blind --plan=any".
    /// </summary>
    private async Task CheckBlind()
    {
        options["ghost"] = 2;
        NewMaze();
        Play();
        await Shot("blind_start");
        var ghost = game.Ghost!;
        Expect(ghost.Blind && figure is GhostFigure { Blind: true }, "the blind ghost");
        // Where it goes from here, a little ahead of it, but not in its way
        Vector2 Ahead(float far) => new((float)(ghost.X + Math.Sin(ghost.Facing) * far), (float)(ghost.Z - Math.Cos(ghost.Facing) * far));
        for (int i = 0; i < 2000 && (i < 100 || !new[] { 0.6f, 1.2f, 1.7f }.All(f => Free(Ahead(f).X, Ahead(f).Y))); i++)
            ghost.Update(0.02, -9, -9, false);
        var ahead = Ahead(1.7f);
        Expect(Free(ahead.X, ahead.Y), "room ahead of it");
        (x, z, pitch) = (ahead.X, ahead.Y, 0);
        ground = FloorAt(x, z);
        yaw = Mathf.Atan2((float)ghost.X - x, z - (float)ghost.Z);
        game.MovePlayerTo((int)x, (int)z);
        notice.Stop();
        spotted = 0.6f; // it stands still meanwhile
        await Wait(0.4f);
        await Shot("blind_near");
        Expect(ghost.Mood == GhostMood.Wandering && !ghost.Sees(x, z, false), "does not see who stands before it");
        ghost.Hear(x, z, Ghost.WalkNoise);
        Expect(ghost.Mood == GhostMood.Hunting, "hunts a step nearby");
        await Wait(0.5f);
        await Shot("blind_hunts");
        await Wait(2.5f);
        Expect(caught == 1, "and catches whoever stays there");
        await Wait(CaughtSeconds);
        Expect(spotted <= 0 && calmFor <= 0, "whoever starts anew hears it scream before it comes");
        await Press(Key.Escape);
        await Click("Main menu");
        await Click("Play");
        await Wait(0.2f);
        await Shot("blind_menu");
        options["ghost"] = 1;
    }

    /// <summary>
    /// A page of the diary: lies in the maze, is taken and read, and stays in the main menu. With "--only=diary --plan=any".
    /// </summary>
    private async Task CheckDiary()
    {
        if (Argument("plan") == null)
            throw new ArgumentException("The diary needs --plan=any");
        for (int i = 0; i < 2; i++)
        {
            NewMaze();
            Play();
            game.Ghost = null;
            figure!.Visible = false;
            Expect(diaryPage != null, "a page lies in the maze");
            var (at, front) = (diaryPage!.Position, FrontOf(diaryPage));
            (x, z, ground, pitch) = (front.X, front.Z, front.Y, Mathf.Atan2(at.Y + 0.1f - front.Y - EyeHeight, 0.7f));
            yaw = Mathf.Atan2(at.X - x, z - at.Z);
            game.MovePlayerTo((int)x, (int)z);
            notice.Stop();
            await Wait(0.5f);
            await Shot($"diary_lies{i}");
            Expect(plan!.Way(plan.Start, new(front.X, front.Z), b => b.Color != null).Count > 0, "one can get there, maybe with a key");
            await Press(Key.F);
            await Wait(0.3f);
            await Shot($"diary_read{i}");
            Expect(menu.Visible && menu.Current == Menu.Page.Diary && Diary.Found(options) == i + 1 && diaryPage == null, "the page is taken and read");
            double before = played;
            await Wait(0.3f);
            Expect(played == before, "time stands still meanwhile");
            await Press(Key.Escape);
            Expect(!menu.Visible, "back in the maze");
        }
        await Press(Key.Escape);
        await Click("Main menu");
        await Shot("diary_menu");
        await Click("Diary");
        await Click("Previous page");
        for (int i = 0; i < Languages.All.Length; i++)
        {
            Languages.Choose(options, i);
            menu.OpenDiary(9);
            await Wait(0.2f);
            await Shot($"diary_{Languages.All[i].code}");
        }
        Languages.Choose(options, 0);
        while (Diary.Found(options) < Diary.Pages.Length)
            Diary.Find(options);
        NewMaze();
        Expect(diaryPage == null, "no page once all are found");
        options.SetText("story", "pages", null);
    }

    /// <summary>
    /// The daily maze and mazes by code, from the menu to the best time. With "--only=codes --plan=any".
    /// </summary>
    private async Task CheckCodes()
    {
        string Look() => $"{plan!.Wide} {plan.Rooms.Count} {plan.Corridors.Count} {plan.Things.Sum(t => t.At.X + 3 * t.At.Z):0.000} {plan.Start} {plan.Goal}";
        async Task WinPlan()
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            played = 61;
            wonTime = 0;
            await Wait(WinSeconds + 2.2f);
            Expect(menu.Current == Menu.Page.Victory, "victory");
        }
        (options["own"], options["difficulty"]) = (0, 0);
        NewMaze();
        ShowBackdrop();
        await Click("Play");
        await Click("Daily");
        await Click("Medium");
        await Wait(0.3f);
        await Shot("daily");
        await Click("Start game");
        Expect(code == MapCode.Daily(DateOnly.FromDateTime(DateTime.Now), 1) && !tower, "the maze of today");
        string daily = Look(), shared = code.ToString()!;
        await WinPlan();
        await Shot("daily_victory");
        Expect(options.Best($"daily{DateTime.Now:yyyyMMdd}-1") is > 0 && options.Best("plan1") == null, "a best time of its own");
        await Click("Same maze again");
        Expect(Look() == daily, "the same maze again");
        await Press(Key.Escape);
        await Wait(0.2f);
        await Shot("daily_pause");
        await Click("Main menu");

        await Click("Play");
        await Click("By code");
        var field = menu.FindChildren("code", "LineEdit", true, false).Cast<LineEdit>().First();
        void Type(string text)
        {
            field.Text = text;
            field.EmitSignal(LineEdit.SignalName.TextChanged, text);
        }
        Type("no code");
        await Wait(0.2f);
        await Shot("code_wrong");
        options["difficulty"] = 0;
        Type(shared.ToLowerInvariant());
        await Wait(0.2f);
        await Shot("code_right");
        await Click("Start game");
        Expect(Look() == daily && options["difficulty"] == 1, "somebody else's maze by its code");
        await WinPlan();
        Expect(options.Best($"code:{shared}") is > 0, "a best time for the code");
        await Click("Main menu");
        var high = new MapCode(true, 0, 77);
        await Click("Play");
        field = menu.FindChildren("code", "LineEdit", true, false).Cast<LineEdit>().First();
        Type(high.ToString());
        await Click("Start game");
        Expect(tower && plan!.Storeys.Count == Towers[0].floors, "a tower by its code");
        options["own"] = 0;
    }

    /// <summary>
    /// What each part of the graphics costs: the time the graphics card needs for a picture of the same four places, with one part changed
    /// at a time. With "--only=cost --plan=any". A graphics card with little to do slows down, so small
    /// differences say nothing; "ultra" is measured several times to show how much it varies. Not in 3840 x 2160: there ultra (with
    /// 8x MSAA) made the driver of an RX 5700 XT give up.
    /// </summary>
    private async Task CheckCost()
    {
        NewMaze();
        Play();
        game.Ghost = null;
        figure!.Visible = false;
        options["size"] = 3;
        var view = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        // The largest rooms and the longest corridors
        var places = plan!.Rooms.OrderByDescending(r => r.Reach).Take(2).Select(r => r.Middle).Concat(plan.Corridors.Select(c => c.Line[c.Line.Count / 2]).OrderByDescending(s => LongestView(s).Far).Take(2))
            .Select(s => plan.Distance(s.X, s.Z) < -0.35 ? s : plan.Way(s, plan.Start).Skip(6).First()).ToList();
        async Task<double[]> Measure()
        {
            var all = new List<double>();
            foreach (var place in places)
            {
                (x, z, pitch) = ((float)place.X, (float)place.Z, 0);
                yaw = LongestView(place).Yaw;
                fuel = BurnSeconds;
                notice.Stop();
                await Wait(0.4f);
                var times = new List<double>();
                for (int i = 0; i < 40; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    times.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(view));
                }
                all.Add(times.Order().ElementAt(20));
            }
            return all.ToArray();
        }
        foreach (string set in new[] { "", "aa=4", "aa=2", "shadows=3", "shadows=0", "fog=1", "fog=0", "ssao=1", "ssao=0", "ssil=1", "ssil=0", "reflect=0", "relief=0", "glow=0", "film=0,blur=0", "", "high", "" })
        {
            options.Preset = set == "high" ? 2 : 3;
            options.Reset("fsr", "scale");
            options.Reset("film", "blur");
            foreach (string part in set.Split(',').Where(p => p.Contains('=')))
                options[part.Split('=')[0]] = part.Split('=')[1].ToFloat();

            var times = await Measure();
            GD.Print($"{(set == "" ? "ultra" : set),-18} {times.Average():0.00} ms  ({string.Join("  ", times.Select(t => $"{t:0.0}"))}) at {DisplayServer.WindowGetSize()}, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / 1048576} MB");
        }
        foreach (var place in places.Select((p, i) => (p, i)))
        {
            options.Preset = 3;
            (x, z, yaw) = ((float)place.p.X, (float)place.p.Z, LongestView(place.p).Yaw);
            foreach (string set in new[] { "aa=3", "aa=4", "shadows=3", "ssao=1", "fog=1" })
            {
                options.Preset = 3;
                options[set.Split('=')[0]] = set.Split('=')[1].ToFloat();
                await Wait(0.6f);
                await Shot($"cost{place.i}_{set.Replace("=", "")}");
            }
        }
    }

    /// <summary>
    /// The same view with each kind of graphics, still and while it turns, and how fast it is. On its own: "--only=graphics".
    /// </summary>
    private async Task CheckGraphics()
    {
        game.Ghost = null;
        float to = yaw;
        foreach (var (name, preset, set) in new[]
        {
            ("low", 0, ""), ("medium", 1, ""), ("high", 2, ""), ("ultra", 3, ""), ("taa", 2, "aa=5"), ("fog", 2, "fog=2"), ("ssao", 2, "ssao=2"), ("ssil", 2, "ssil=1"),
            ("fsr1", 2, "fsr=1,scale=0.65"), ("fsr2", 2, "fsr=2,scale=0.65")
        })
        {
            options.Preset = preset;
            options.Reset("fsr", "scale");
            foreach (string part in set.Split(',', StringSplitOptions.RemoveEmptyEntries))
                options[part.Split('=')[0]] = part.Split('=')[1].ToFloat();
            yaw = to;
            await Wait(1);
            await Shot($"{name}_still");
            ulong from = Time.GetTicksUsec();
            int frames = 0;
            for (; Time.GetTicksUsec() < from + 2_000_000; frames++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GD.Print($"{name}: {frames / 2f:0} FPS at {DisplayServer.WindowGetSize()}");
            for (int i = 0; i < 40; i++)
            {
                yaw += 0.012f;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await Shot($"{name}_turning");
        }
        options.Preset = 2;
        options.Reset("fsr", "scale");
        yaw = to;
    }

    /// <summary>
    /// A tower: stairs, galleries and lofts from all sides, nobody falls over a railing, and the map shows the level.
    /// </summary>
    private async Task CheckTower()
    {
        options["own"] = 2;
        options["difficulty"] = 1;
        NewMaze();
        game.Ghost = null;
        figure!.Visible = false;
        Expect(tower && game.Map.Max(c => c.Level) == 4, "a tower with four floors and lofts");
        async Task Look(string name, float atX, float atZ, float toX, float toZ, float up)
        {
            game.MovePlayerTo((int)atX, (int)atZ);
            (x, z, yaw, pitch) = (atX, atZ, Mathf.Atan2(toX - atX, atZ - toZ), up);
            ShowHint(false);
            notice.Stop();
            await Wait(0.5f);
            await Shot($"tower_{name}");
        }
        float middle = Tower.SizeOf(Towers[1].deep) / 2f;
        await Look("hall", middle - 2, middle - 2, middle + 2, middle + 2, 0.45f);
        await Look("hall_up", middle + 1, middle + 1, middle, middle, 1.1f);
        // The largest room besides the reading hall, from one corner to the other
        var rooms = game.Map.Where(c => c.Top == 0 && game.HallCells.ContainsKey((c.X, c.Y))).GroupBy(c => (c.Floor, c.Level)).MaxBy(g => g.Count())!;
        var (corner, across) = (rooms.MinBy(c => c.X + c.Y)!, rooms.MaxBy(c => c.X + c.Y)!);
        await Look("room", corner.X + 0.3f, corner.Y + 0.3f, across.X + 0.5f, across.Y + 0.5f, -0.15f);
        await Look("room_back", across.X + 0.7f, across.Y + 0.7f, corner.X + 0.5f, corner.Y + 0.5f, -0.15f);
        foreach (int floor in new[] { 1, 2, 3 })
        {
            var gallery = game.Map.Where(c => c.Floor == floor && c.Level == floor && c.Stairs == null && c.Type != CellType.Wall)
                .MinBy(c => new Vector2(c.X + 0.5f - middle, c.Y + 0.5f - middle).Length())!;
            await Look($"gallery{floor}", gallery.X + 0.5f, gallery.Y + 0.5f, middle, middle, -0.5f);
            Expect(clock.Text.StartsWith(Tr($"Floor {floor + 1}") + "\n"), $"the floor in the chosen language, not {clock.Text}");
            for (int i = 0; i < 100; i++)
                Move(1, 0, true, 0.02f);
            Expect(cells[((int)x, (int)z)] is { } still && still.Level == floor, $"stays behind the railing of floor {floor + 1}");
        }
        var foot = game.Map.First(c => c.Stairs?.Part == 0 && c.Level == 0 && c.Floor == 0 && game.Map.Any(o => o.Stairs?.Part == 2 && o.Floor == 0 && o.Stairs?.Way == c.Stairs?.Way && Math.Abs(o.X - c.X) + Math.Abs(o.Y - c.Y) == 2));
        var way = new[] { Vector2.Up, Vector2.Right, Vector2.Down, Vector2.Left }[foot.Stairs!.Value.Way];
        Vector2 low = new Vector2(foot.X + 0.5f, foot.Y + 0.5f) - way, high = low + way * 4;
        await Look("stairs_up", low.X, low.Y, high.X, high.Y, 0.25f);
        await Look("stairs_down", high.X, high.Y, low.X, low.Y, -0.5f);
        await Look("stairs_feet", low.X + way.X * 2, low.Y + way.Y * 2, high.X, high.Y, -1.1f);
        (x, z, yaw, pitch) = (low.X, low.Y, Mathf.Atan2(way.X, -way.Y), 0);
        game.MovePlayerTo((int)x, (int)z);
        for (int i = 0; i < 120 && new Vector2(x, z).DistanceTo(low) < 4; i++)
            Move(1, 0, false, 0.02f);
        await Wait(0.2f);
        Expect(Mathf.Abs(ground - Cell.LevelHeight) < 0.01f && shownLevel == 1, $"walks up the stairs, now at {ground}");
        var book = game.Map.Single(c => c.Type == CellType.End);
        var below = game.Map.Where(c => game.HallCells.ContainsKey((c.X, c.Y)) && c.Level == 3 && !game.Furniture.ContainsKey((c.X, c.Y))).MaxBy(c => new Vector2(c.X - book.X, c.Y - book.Y).Length())
            ?? game.Map.First(c => c.Floor == 3 && c.Stairs?.Part == 0 && game.Map.Any(o => o.Level == 4 && Math.Abs(o.X - c.X) + Math.Abs(o.Y - c.Y) == 3)); // a raised room has nothing below it
        await Look("loft_from_below", below.X + 0.5f, below.Y + 0.5f, book.X, book.Y, 0.4f);
        var loft = game.Map.First(c => c.Level == 4 && c.Type == CellType.Path);
        await Look("loft", loft.X + 0.5f, loft.Y + 0.5f, below.X, below.Y, -0.4f);
        for (int seed = 0; maze.Couches.Count == 0 && seed < 20; seed++) // not every tower has one
            NewMaze(test: Tower.Generate(4, 4, 2, new Random(seed)));
        game.Ghost = null;
        figure.Visible = false;
        var ((couchX, couchY), couch) = maze.Couches.First();
        var back = ((Furniture?)game.Furniture[(couchX, couchY)]).CouchSide()!.Value;
        Vector2 seat = couch.GetCenter(), front = new(-back.dx, -back.dy);
        (x, z, ground) = (couchX + 0.5f + front.X * 0.35f, couchY + 0.5f + front.Y * 0.35f, FloorAt(couchX + 0.5f, couchY + 0.5f)); // for Free
        var (aside, far) = new[] { -1, 1 }.Select(s => new Vector2(-front.Y, front.X) * s).SelectMany(s => new[] { (s, 1f), (s * 0.4f, 1.5f), (s * 0, 1.2f) }).MaxBy(p => Free(seat.X + p.Item1.X + front.X * p.Item2, seat.Y + p.Item1.Y + front.Y * p.Item2) ? p.Item1.Length() + p.Item2 : 0);
        await Look("couch", seat.X + aside.X + front.X * far, seat.Y + aside.Y + front.Y * far, seat.X, seat.Y, -0.45f);
        await Look("couch_near", couchX + 0.5f + front.X * 0.35f, couchY + 0.5f + front.Y * 0.35f, seat.X, seat.Y, -0.8f);
        yaw = Mathf.Atan2(-front.X, front.Y);
        for (int i = 0; i < 60; i++)
            Move(1, 0, true, 0.02f);
        Expect(!couch.HasPoint(new Vector2(x, z)) && new Vector2(x, z).DistanceTo(seat) < 0.75f, $"stops in front of the couch, {new Vector2(x, z).DistanceTo(seat):0.00} from its middle");
        options["own"] = 2;
        NewMaze();
        game.Ghost = null;
        figure.Visible = false;
        var top = game.Map.Where(c => c.Floor == 3 && c.Level == 3 && c.Type != CellType.Wall).MinBy(c => new Vector2(c.X + 0.5f - middle, c.Y + 0.5f - middle).Length())!;
        foreach (int preset in new[] { 0, 2, 3 })
        {
            options.Preset = preset;
            await Look($"quality{preset}", top.X + 0.5f, top.Y + 0.5f, middle, middle, -0.5f);
            ulong from = Time.GetTicksUsec();
            int frames = 0;
            for (; Time.GetTicksUsec() < from + 2_000_000; frames++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GD.Print($"from the highest gallery, {Menu.Presets[preset]}: {frames / 2} FPS");
        }
        options.Preset = 2;
        await Win();
        await Wait(1.8f);
        await Shot("tower_victory");
        Expect(options.Best("tower1") != null && options.Best("1") == null, "a best time of its own");
        await Click("Main menu");
        await Click("Play");
        await Wait(0.3f);
        await Shot("tower_menu");
        await Click("Hard");
        await Click("Start game");
        Expect(tower && game.Map.Count(c => c.Type == CellType.Door) == 3, "the menu starts a tower");
        (options["own"], options["difficulty"]) = (0, 1);
        NewMaze(test: testMaze);
        await Wait(0.2f);
    }

    /// <summary>
    /// Draws a maze with three floors with the mouse, walks through it, saves and loads it, and puts a tower into the level builder.
    /// </summary>
    private async Task CheckFloors()
    {
        async Task Draw((int x, int y) from, (int x, int y) to, MouseButton with = MouseButton.Left)
        {
            var a = editor.Middle(from.x, from.y);
            var view = GetViewport();
            view.PushInput(new InputEventMouseButton { ButtonIndex = with, Pressed = true, Position = a, GlobalPosition = a }, true);
            for (var at = from; at != to;) // from cell to cell: they are not equally high
            {
                at = (at.x + Math.Sign(to.x - at.x), at.y + Math.Sign(to.y - at.y));
                var b = editor.Middle(at.x, at.y);
                view.PushInput(new InputEventMouseMotion { Position = b, GlobalPosition = b, Relative = b - a, ButtonMask = with == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right }, true);
                a = b;
            }
            view.PushInput(new InputEventMouseButton { ButtonIndex = with, Pressed = false, Position = a, GlobalPosition = a }, true);
            await Wait(0.1f);
        }
        Button Named(string text) => editor.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == text);
        Cell At(int cx, int cy) => editor.Maze.First(c => (c.X, c.Y) == (cx, cy));
        bool Ready() => !Named("Save").Disabled;

        ShowMainMenu();
        await Wait(0.3f);
        await Click("Level Builder");
        ((HSlider)editor.FindChildren("*", "HSlider", true, false)[0]).Value = 9;
        await Click("Empty");
        await Press(Key.Key3);
        await Draw((1, 9), (1, 9));
        await Press(Key.T);
        await Draw((1, 7), (1, 7)); // R was not pressed: up on the map
        Expect(Enumerable.Range(0, 3).All(i => At(1, 7 - i).Stairs == (0, i)) && At(1, 8).Type == CellType.Path && At(1, 4) is { Type: CellType.Path, Level: 1 }, "stairs with both their ends");
        await Press(Key.Pageup);
        await Press(Key.Key2);
        await Draw((1, 4), (1, 1));
        await Draw((1, 1), (3, 1));
        Expect(At(1, 1).Level == 1 && At(3, 1).Level == 1, "the way goes on upstairs");
        await Press(Key.T);
        await Press(Key.R);
        editor.View.Point((4, 1), CellType.Path, KeyColor.Gold, facing: 1, stairs: true);
        await Wait(0.2f);
        await Shot("floors_ramp");
        await Draw((4, 1), (4, 1));
        Expect(At(4, 1).Stairs == (1, 0) && At(4, 1).Level == 1 && At(7, 1).Level == 2, "stairs from the second to the third floor");
        await Draw((8, 1), (8, 1));
        Expect(At(8, 1).Type == CellType.Wall, "no stairs over the edge");
        await Press(Key.Pageup);
        await Press(Key.Key2);
        await Draw((8, 1), (9, 1));
        await Draw((9, 1), (9, 4));
        await Draw((8, 4), (3, 4)); // a gallery around a hall
        await Press(Key.Pagedown);
        await Press(Key.Pagedown);
        for (int row = 5; row < 10; row++)
            await Draw((3, row), (8, row));
        await Draw((2, 9), (2, 9));
        await Press(Key.Key7);
        await Draw((5, 7), (5, 7));
        Expect(At(5, 7) is { Level: 0, Furniture: Furniture.Table, Top: 3 }, "a hall that goes up to the gallery");
        Expect(!Ready(), "no target yet");
        await Press(Key.Key4);
        await Draw((3, 4), (3, 4));
        Expect(Ready() && At(3, 4) is { Level: 2, Type: CellType.End }, "the target upstairs: playable");
        await Wait(0.3f);
        await Shot("floors_model");
        editor.View.Turn(0.6f, 0.4f); // steep, or a high wall hides the next one
        var wrong = editor.Maze.Where(c => c.Type == CellType.Wall && editor.View.Pick(editor.Middle(c.X, c.Y), editor.View.Heights) != (c.X, c.Y)).Select(c => (c.X, c.Y)).ToList();
        Expect(wrong.Count == 0, $"the mouse finds every wall, however high, not {string.Join(" ", wrong)}");
        editor.View.Turn(0, -0.75f);
        await Wait(0.2f);
        await Shot("floors_turned");
        editor.View.Centre();
        await Draw((1, 1), (1, 1));
        await Press(Key.Z, ctrl: true);
        await Draw((1, 6), (1, 6), MouseButton.Right);
        Expect(Enumerable.Range(0, 3).All(i => At(1, 7 - i).Stairs == null) && !Ready(), "the right button takes the whole stairs");
        await Press(Key.Z, ctrl: true);
        Expect(Ready(), "undo brings them back");

        string file = Path.Combine(Editor.Folder, "Etagen.json");
        Directory.CreateDirectory(Editor.Folder);
        editor.SaveTo(file);
        editor.LoadFrom(file);
        Expect(Ready() && At(5, 7).Top == 3 && At(4, 1).Stairs == (1, 0), "saved and loaded with its floors");
        await Click("Play this maze");
        game.Ghost = null;
        figure!.Visible = false;
        Expect(floors && !InMenu, "it runs");
        ShowHint(true);
        var levels = new HashSet<int>();
        for (int i = 0; i < 3000 && wonTime < 0; i++)
        {
            var next = hintWay![0];
            yaw = Mathf.Atan2(next.X + 0.5f - x, z - next.Y - 0.5f);
            Move(1, 0, true, 0.02f);
            if (levels.Add(cells[(game.Player.X, game.Player.Y)].Level))
            {
                await Wait(0.3f);
                await Shot($"floors_level{levels.Count}");
            }
        }
        Expect(wonTime >= 0 && levels.SetEquals(new[] { 0, 1, 2 }), $"walks over all floors to the book, came to {string.Join(" ", levels)}");
        wonTime = -1;
        goal.Visible = false;
        (x, z, yaw, pitch) = (5.5f, 4.5f, Mathf.Pi, -0.5f);
        game.MovePlayerTo(5, 4);
        await Wait(0.4f);
        await Shot("floors_gallery");
        (x, z, yaw, pitch) = (8.4f, 9.4f, -0.75f, 0.3f);
        game.MovePlayerTo(8, 9);
        await Wait(0.4f);
        await Shot("floors_hall");

        ShowMainMenu();
        await Wait(0.2f);
        await Click("Level Builder");
        ((HSlider)editor.FindChildren("*", "HSlider", true, false)[0]).Value = 21;
        await Click("Tower");
        Expect(Ready() && editor.Maze.Max(c => c.Level) == 4 && editor.Maze.Max(c => c.X) == 22, "a tower to build on");
        await Wait(0.5f);
        await Shot("floors_tower");
        GD.Print($"model of a tower built in {editor.View.LastBuild} ms");
        NewMaze(test: testMaze);
        await Wait(0.2f);
    }

    /// <summary>
    /// Goes through the maze at exactly 60 frames per second, brushing the walls: neither the torch in the picture nor the view may jerk.
    /// </summary>
    private async Task CheckStride()
    {
        const float frame = 1 / 60f;
        NewMaze(test: MazeGenerator.Generate(21, new Random(8), locks: 0, halls: 3));
        Play();
        game.Ghost = null;
        figure!.Visible = false;
        await Wait(0.2f);
        foreach (var (name, held) in new[] { ("walk", ""), ("run", "sprint"), ("sneak", "sneak") })
        {
            game.Respawn();
            PutPlayerAtStart();
            wonTime = -1;
            ShowHint(true);
            Input.ActionPress("forward");
            if (held != "")
                Input.ActionPress(held);
            var hand = new List<Vector3>();
            var head = new List<float>();
            var notes = new List<string>();
            for (int i = 0; i < 1500 && wonTime < 0 && hintWay is { Count: > 0 }; i++)
            {
                var next = hintWay![Math.Min(1, hintWay.Count - 1)];
                if (new Vector2(next.X + 0.5f - x, next.Y + 0.5f - z).Length() > 1.2f)
                    next = hintWay[0];
                float want = Mathf.Atan2(next.X + 0.5f - x, z - next.Y - 0.5f) + 0.35f * Mathf.Sin(i * 0.02f);
                yaw += Mathf.Clamp(Mathf.AngleDifference(yaw, want) * 0.12f, -0.07f, 0.07f);
                pitch = -0.25f;
                _Process(frame);
                hand.Add(camera.GlobalTransform.AffineInverse() * hero.TorchAt);
                head.Add(camera.Position.Y - ground);
                notes.Add($"in {torchIn:0.00} inside {!Free(lantern.Position.X, lantern.Position.Z, 0.01f, over: true)} phase {Mathf.PosMod(stepPhase, Mathf.Pi):0.00} bob {bob:0.00}");
            }
            Input.ActionRelease("forward");
            if (held != "")
                Input.ActionRelease(held);
            // How much the speed changes from one frame to the next, in mm
            float Jerk(int i) => 1000 * (hand[i + 1] - 2 * hand[i] + hand[i - 1]).Length();
            float Nod(int i) => 1000 * Math.Abs(head[i + 1] - 2 * head[i] + head[i - 1]);
            var all = Enumerable.Range(40, hand.Count - 42).ToList();
            float worst = all.Max(Jerk), nod = all.Max(Nod);
            GD.Print($"{name}: torch jerks {worst:0.0} mm at most, {all.Count(i => Jerk(i) > 3)} times over 3 in {all.Count} frames, usually {all.Select(Jerk).Order().ElementAt(all.Count / 2):0.00}; head {nod:0.0} mm; in a wall {notes.Count(n => n.Contains("True"))}");
            foreach (int i in all.OrderByDescending(Jerk).Take(2))
                GD.Print($"  {i}: {Jerk(i):0.0} mm, {notes[i - 1]} -> {notes[i]} -> {notes[i + 1]}");
            Expect(all.Count > 200 && bob > 0.9f && worst < 12 && !notes.Any(n => n.Contains("True")) && nod < 8, $"no jerks when it goes at a {name}: torch {worst:0.0} mm, head {nod:0.0} mm, {all.Count} frames");
        }
        NewMaze(test: testMaze);
        await Wait(0.2f);
    }

    /// <summary>
    /// The mood: mist and dust in a corridor, and what the picture does while the ghost comes closer.
    /// </summary>
    private async Task CheckMood()
    {
        NewMaze(test: MazeGenerator.Generate(21, new Random(8), locks: 0, halls: 3));
        var ghost = game.Ghost;
        game.Ghost = null; // stands still
        var (deltaX, deltaY) = (0, 0);
        var start = cells.Values.First(c => c.Type == CellType.Path && new[] { (1, 0), (0, 1), (-1, 0), (0, -1) }.Any(d => Enumerable.Range(1, 5).All(n => Walkable(c.X + 0.5f + d.Item1 * n, c.Y + 0.5f + d.Item2 * n)) && ((deltaX, deltaY) = d) == d));
        game.MovePlayerTo(start.X, start.Y);
        (x, z, yaw, pitch) = (start.X + 0.5f, start.Y + 0.5f, Mathf.Atan2(deltaX, -deltaY), -0.12f);
        figure!.Visible = false;
        figure.Position = Vector3.One * 99;
        notice.Stop();
        await Wait(3);
        await Shot("mood_alone");
        Expect(chill < 0.3f, $"alone it is not cold: {chill:0.00}");
        pitch = -0.55f;
        await Wait(1);
        await Shot("mood_floor");
        pitch = 0;
        float cold = chill;
        foreach (float far in new[] { 4.5f, 2.6f, 1.5f })
        {
            for (float until = time + 1.6f; time < until;)
            {
                figure.Visible = true;
                figure.Animate(1 / 60f, new Vector3(x + deltaX * far, ground, z + deltaY * far), yaw + Mathf.Pi, far > 4 ? GhostMood.Searching : GhostMood.Hunting);
                spotted = far > 4 ? 0 : 0.5f;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await Shot($"mood_ghost{far:0}");
        }
        Expect(chill > cold + 0.2f, $"beside the ghost it is cold: {chill:0.00}");
        spotted = 0;
        game.Ghost = ghost;
        NewMaze(test: testMaze);
        await Wait(0.2f);
    }

    private Dictionary<string, Func<Task>> Parts => new()
        { ["wardrobe"] = CheckWardrobe, ["stars"] = CheckStars, ["halls"] = CheckHalls, ["lens"] = CheckLens, ["hero"] = CheckHero, ["decor"] = CheckDecor, ["walls"] = CheckWalls, ["torch"] = CheckTorch, ["notice"] = CheckNotice, ["door"] = CheckLock, ["graphics"] = CheckGraphics, ["cost"] = CheckCost, ["codes"] = CheckCodes, ["diary"] = CheckDiary, ["blind"] = CheckBlind, ["tower"] = CheckTower, ["floors"] = CheckFloors, ["stride"] = CheckStride, ["mood"] = CheckMood, ["figures"] = CheckFigures, ["languages"] = CheckLanguages, ["doorsound"] = CheckDoorSound, ["sounds"] = CheckVariedSounds, ["metal"] = CheckMetal, ["fire"] = CheckFire, ["paintings"] = CheckPaintings, ["backdrop"] = CheckBackdrop, ["welcome"] = CheckWelcome, ["tutorial"] = CheckTutorial, ["shift"] = CheckShift, ["flame"] = CheckFlame, ["afar"] = CheckAfar, ["loading"] = CheckLoading, ["intro"] = CheckIntro, ["film"] = FilmIdle, ["scores"] = CheckScores, ["face"] = CheckFace, ["mods"] = CheckMods, ["modded"] = CheckModded, ["fallen"] = CheckFallen, ["pages"] = CheckPages, ["story"] = CheckStory, ["kept"] = CheckKept, ["captions"] = CheckCaptions, ["builder"] = CheckBuilder, ["left"] = CheckLeft, ["weak"] = CheckWeak, ["speed"] = CheckSpeed, ["touch"] = CheckTouch, ["phone"] = CheckPhone, ["pad"] = CheckPad, ["host"] = () => CheckTogether(host: true), ["join"] = () => CheckTogether(host: false) };

    /// <summary>
    /// A minute in the main menu: never still, never a jerk. Writes down how the figure moves, for Sculpting/film.py: so one can see it without a window.
    /// </summary>
    private Task FilmIdle()
    {
        PlayerFigure player = new();
        AddChild(player);
        var bones = (Skeleton3D)player.FindChildren("*", "Skeleton3D", true, false)[0];
        using var file = new BinaryWriter(File.Create($"{checkFolder}/idle.bin"));
        file.Write(string.Join(",", Enumerable.Range(0, bones.GetBoneCount()).Select(b => bones.GetBoneName(b))));
        void Put(Transform3D t)
        {
            foreach (var v in new[] { t.Basis.X, t.Basis.Y, t.Basis.Z, t.Origin })
                for (int i = 0; i < 3; i++)
                    file.Write(v[i]);
        }
        player.Position = Vector3.Right * 9; // from there it is put here, with its feet under it
        player.Idle(0.001f, Vector3.Zero, null);
        player.Position = Vector3.Zero;
        var seen = new List<(Vector3 Head, Vector3 Torch)>();
        float slip = 0;
        for (int i = 0; i < 3600; i++)
        {
            player.Rotation = new Vector3(0, Mathf.Pi - player.TurnedAway, 0);
            player.Idle(1 / 60f, new Vector3(0.4f, 0.9f, 2), new Vector3(-0.3f, 0.9f, -1.5f));
            var model = player.GlobalTransform * player.GetChild<Node3D>(0).Transform;
            seen.Add((model * bones.GetBoneGlobalPose(bones.FindBone("head")) * new Vector3(0, 0.1f, 0.12f), player.GlobalTransform * player.Torch.Fire));
            slip = Math.Max(slip, player.TorchSlip);
            if (i % 4 != 0)
                continue;
            for (int b = 0; b < bones.GetBoneCount(); b++)
                Put(model * bones.GetBoneGlobalPose(b));
            Put(player.TorchPlace);
        }
        player.Free();
        float Jerk(Func<int, Vector3> at) => Enumerable.Range(61, 3538).Max(i => (at(i + 1) - 2 * at(i) + at(i - 1)).Length());
        float Stiff(Func<int, Vector3> at) => Enumerable.Range(0, 58).Min(s => Enumerable.Range(s * 60, 60).Sum(i => at(i + 1).DistanceTo(at(i))));
        float jerk = Math.Max(Jerk(i => seen[i].Head), Jerk(i => seen[i].Torch)), stiff = Math.Min(Stiff(i => seen[i].Head), Stiff(i => seen[i].Torch));
        GD.Print($"idle: jerks {jerk * 1000:0.0} mm at most (head {Jerk(i => seen[i].Head) * 1000:0.0}), in the calmest second it moves {stiff * 1000:0.0} mm, torch out of the hand {slip * 1000:0.0} mm");
        Expect(jerk < 0.004f && stiff > 0.002f && slip < 0.012f, $"alive in the menu: jerks {jerk:0.0000}, calmest second {stiff:0.0000}, torch slips {slip:0.000}");
        return System.Threading.Tasks.Task.CompletedTask;
    }

    /// <summary>
    /// The largest maze is made while something moves on the screen; with "--plan=warren".
    /// </summary>
    private async Task CheckLoading()
    {
        foreach (string round in new[] { "first", "again" })
        {
            options["difficulty"] = 2;
            var frames = new List<double>();
            bool done = false;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Load(() => done = true);
            int shots = 0;
            double all = 0;
            while (!done && all < 20)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                frames.Add(watch.Elapsed.TotalMilliseconds);
                all += watch.Elapsed.TotalSeconds;
                watch.Restart();
                if (all > 0.5 + 0.6 * shots && shots < 4)
                {
                    await Shot($"loading_{round}{shots++}");
                    watch.Restart();
                }
            }
            Play();
            await Shot($"loading_{round}_done");
            var slow = frames.Select((ms, i) => (ms, i)).Where(f => f.ms > 50).ToList();
            GD.Print($"loading {round}: {all:0.0} s in {frames.Count} pictures, slow: {string.Join(", ", slow.Select(f => $"{f.i}: {f.ms:0} ms"))}; pieces {string.Join(", ", slowPieces)}");
            Expect(done && all < 8, "loads");
            Expect(round == "first" || frames.Max() < 150, $"no still picture while it loads again: {frames.Max():0} ms");
            slowPieces.Clear();
        }
    }

    /// <summary>
    /// The logos go on by themselves, and the last one waits for the maze.
    /// </summary>
    private async Task CheckIntro()
    {
        var line = new Vector2[] { new(0, 0), new(10, 0), new(10, 30) };
        Expect(Intro.Part(line, 0).Length == 0 && Intro.Part(line, 0.5f)[^1].IsEqualApprox(new(10, 10)) && Intro.Part(line, 1)[^1].IsEqualApprox(line[2]), "a stroke is drawn as far as asked");
        async Task Until(Func<bool> done, float most, string what)
        {
            for (float waited = 0; !done() && waited < most; waited += 0.05f)
                await Wait(0.05f);
            Expect(done(), what);
        }
        making = Enumerable.Repeat(0, int.MaxValue).GetEnumerator(); // as if it took very long
        await Wait(4);
        Expect(intro!.Page == 0 && !music.Playing, "the first logo waits for the maze");
        await Shot("intro_godot");
        making = null;
        await Until(() => intro.Page == 1, 5, "the second logo");
        System.Threading.Thread.Sleep(3000); // everything stands still, and somebody gets impatient
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Space, PhysicalKeycode = Key.Space, Pressed = true });
        await Wait(2.5f);
        Expect(intro.Page == 1 && intro.Written, "the second one is written to its end");
        await Shot("intro_yf");
        await Until(() => intro.Page == 2, 5, "the title");
        await Wait(1.5f);
        await Shot("intro_title");
        await Wait(3.5f);
        Expect(!IsInstanceValid(intro), "then it goes");
        ShowBackdrop();
        await Wait(2);
        Expect(music.Playing && Math.Abs(music.VolumeDb - MusicDb) < 0.1f, "music in the main menu");
        backdrop = false;
        menu.Visible = false;
        await Wait(3);
        Expect(!music.Playing, "silence in the maze");
    }

    /// <summary>
    /// Pictures of windows, the signs on doors and ladders, from near and from afar. Needs a plan.
    /// </summary>
    private async Task CheckAfar()
    {
        options["difficulty"] = 2;
        NewMaze();
        Play();
        game.Ghost = null;
        figure!.Visible = notice.Visible = false;
        async Task See(string name, IEnumerable<Vector3> targets, params float[] distances)
        {
            var places = targets.ToList();
            foreach (float far in distances)
            {
                // The place from which one of them is seen from just so far
                var best = (Off: 1f, At: new Spot(0, 0), Target: Vector3.Zero);
                foreach (var target in places)
                    for (float turn = 0; turn < Mathf.Tau; turn += Mathf.Tau / 90)
                    {
                        var at = new Spot(target.X + far * Mathf.Cos(turn), target.Z + far * Mathf.Sin(turn));
                        if (best.Off > 0 && plan!.Distance(at.X, at.Z) < -0.35 && plan.Clear(at, new(target.X, target.Z)))
                            best = (0, at, target);
                    }
                if (best.Off > 0)
                {
                    GD.Print($"{name}: none is seen from {far}");
                    continue;
                }
                (x, z) = ((float)best.At.X, (float)best.At.Z);
                (yaw, pitch) = (Mathf.Atan2(best.Target.X - x, z - best.Target.Z), Mathf.Atan2(best.Target.Y - EyeHeight, far));
                await Wait(0.7f);
                await Shot($"afar_{name}_{far:00.0}");
                yaw += 0.0015f; // about one pixel: nothing may jump
                await Wait(0.1f);
                await Shot($"afar_{name}_{far:00.0}b");
            }
        }
        await See("window", maze.Decor.Beams.Where(b => b.Y < 1.5f), 3, 8, 11, 15, 20);
        await See("door", plan!.Doors.OrderByDescending(d => d.Color).SelectMany(d => new[] { -1, 1 }.Select(s => new Vector3((float)(d.At.X + d.Way.X * s * 0.35), 0.86f, (float)(d.At.Z + d.Way.Z * s * 0.35)))), 1.2f, 3, 5, 8);
        await See("shelf", plan.Shelves.Values.SelectMany(d => new[] { -1, 1 }.Select(s => new Vector3((float)(d.At.X + d.Way.X * s * 0.7), 0.8f, (float)(d.At.Z + d.Way.Z * s * 0.7)))), 0.6f, 1.3f);
        await See("ladder", plan.Things.Where(t => t.Kind == "ladder").Select(t => new Vector3((float)(t.At.X + Math.Cos(t.Turn) * 0.3), 0.9f, (float)(t.At.Z + Math.Sin(t.Turn) * 0.3))), 0.8f, 1.6f);
    }

    /// <summary>
    /// Pictures of the torch: how it burns down, and how its fire stays behind when the view turns and the player runs.
    /// </summary>
    private async Task CheckFlame()
    {
        var ghost = game.Ghost;
        game.Ghost = null;
        (figure!.Visible, notice.Visible, pitch) = (false, false, -0.35f);
        foreach (int left in new[] { 100, 60, 30, 4 })
        {
            fuel = BurnSeconds * left / 100;
            await Wait(0.4f);
            await Shot($"flame_{left:000}");
        }
        fuel = BurnSeconds;
        foreach (int side in new[] { -1, 1 })
        {
            for (float turned = 0; turned < 0.5f; turned += (float)GetProcessDeltaTime())
            {
                yaw += side * 5 * (float)GetProcessDeltaTime();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await Shot($"flame_turn{(side < 0 ? "left" : "right")}");
            Expect(draught > 0.2f, "turning quickly it burns low");
        }
        await Wait(2.5f);
        Expect(draught < 0.02f, "and recovers");
        (notice.Visible, pitch) = (true, 0);
        game.Ghost = ghost;
    }

    /// <summary>
    /// The bookcases move, again and again: never in view, and the way to the goal stays.
    /// </summary>
    private async Task CheckShift()
    {
        NewMaze();
        Play();
        black.Visible = false;
        Expect(shifting is { Standing.Count: >= 2 }, "some stand in the maze");
        var ghost = game.Ghost;
        game.Ghost = null;
        async Task Look(Cell cell, string name, float away)
        {
            var before = (x, z, yaw, game.Player.X, game.Player.Y);
            var (dx, dy) = shifting!.Passage(cell)!.Value;
            (x, z, yaw, pitch) = (cell.X + 0.5f - dx * away, cell.Y + 0.5f - dy * away, Mathf.Atan2(dx, -dy), 0);
            game.MovePlayerTo((int)x, (int)z);
            await Wait(0.3f);
            await Shot(name);
            Expect(!Free(cell.X + 0.5f - dx * 0.6f, cell.Y + 0.5f - dy * 0.6f) || cell.Type != CellType.Wall, "nobody walks through it");
            game.MovePlayerTo(before.Item4, before.Item5);
            (x, z, yaw) = (before.x, before.z, before.yaw);
        }
        nextShift = 1000;
        await Look(shifting!.Standing[0], "shift_stands", 1.3f);
        int moved = 0;
        for (int i = 0; i < 60 && moved < 8; i++)
        {
            var was = shifting.Standing.ToList();
            ulong start = Time.GetTicksUsec();
            bool one = ShiftOne();
            float took = (Time.GetTicksUsec() - start) / 1000f;
            if (one)
            {
                moved++;
                var (from, to) = (was.Except(shifting.Standing).Single(), shifting.Standing.Except(was).Single());
                GD.Print($"shift: {from.X},{from.Y} -> {to.X},{to.Y} in {took:0.0} ms");
                Expect(game.GetPathToGoal() != null, "the way to the goal stays");
                Expect(bookcases[to].Position.DistanceTo(new Vector3(x, ground, z)) > ShiftNear, "not beside the player");
                if (moved == 1)
                    await Shot("shift_notice");
                if (moved < 3)
                {
                    await Look(from, $"shift_{moved}open", 1.3f);
                    await Look(to, $"shift_{moved}closed", 1.3f);
                }
            }
            // somewhere else
            var next = game.GetPathToGoal()![Math.Min(3, game.GetPathToGoal()!.Count - 1)];
            if (next.Type == CellType.Path && game.IsPassable(next))
            {
                game.MovePlayerTo(next.X, next.Y);
                (x, z) = (next.X + 0.5f, next.Y + 0.5f);
            }
            yaw += 1.3f;
            await Wait(0.05f);
        }
        Expect(moved >= 4, $"they move: {moved}");
        options["shift"] = 0;
        nextShift = 0;
        await Wait(0.3f);
        Expect(nextShift == 0, "switched off");
        options.Reset("shift");
        game.Ghost = ghost;
    }

    /// <summary>
    /// Every page in every language: each text is translated, has all its letters and fits.
    /// </summary>
    private async Task CheckLanguages()
    {
        var known = Languages.Texts.Where(t => t.Key[0] != '#').ToDictionary(t => t.Key, t => t.Value);
        string[] names = Languages.All.Select(l => l.name).ToArray();
        var plain = new System.Text.RegularExpressions.Regex(@"^([\W\d_]*|\w|\d+ FPS|FPS|[\d :.,x×°%+-]+|FSR \d|FXAA|TAA|MSAA \dx|Esc|LT|RT|LB|RB|F\d+|PgUp|PgDn|Labryothek|Mouse \w+)$");
        var font = menu.Theme.DefaultFont;
        static string Pattern(string text) => "^" + System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Escape(text), @"\\\{\d}", ".+") + "$";
        for (int i = 0; i < Languages.All.Length; i++)
        {
            string code = Languages.All[i].code;
            Languages.Choose(options, i);
            var filled = known.Where(t => t.Key.Contains("{0}")).Select(t => Pattern(i == 0 ? t.Key : t.Value[i - 1])).ToArray();
            foreach (var (text, others) in known)
                foreach (char letter in (i == 0 ? text : others[i - 1]).Where(c => !char.IsWhiteSpace(c)))
                    Expect(font.HasChar(letter) || font.GetFallbacks().Any(f => f.HasChar(letter)), $"{code}: no letter {letter}");
            async Task Look(string page, Control root, float right)
            {
                await Wait(0.12f);
                foreach (var part in root.FindChildren("*", "Control", true, false).Cast<Control>().Where(c => c.IsVisibleInTree() && c is Label or Button))
                {
                    var (text, clips) = part is Label label ? (label.Text, label.ClipText) : (((Button)part).Text, ((Button)part).ClipText);
                    bool own = part.AutoTranslateMode == AutoTranslateModeEnum.Disabled || names.Contains(text) || part.GetParent()?.GetParent() is OptionButton;
                    Expect(own || known.ContainsKey(text) || plain.IsMatch(text) || filled.Any(f => System.Text.RegularExpressions.Regex.IsMatch(text, f)), $"{code} {page}: not translated: {text}");
                    var at = part.GetGlobalRect();
                    float most = root == editor && at.Position.X < 540 ? 518 : right; // its panel
                    Expect(at.End.X <= most + 1, $"{code} {page}: too wide by {at.End.X - most:0}: {text}");
                    if (part is Label { ClipText: true } cut)
                        Expect(font.GetStringSize(Tr(text), fontSize: cut.GetThemeFontSize("font_size")).X <= at.Size.X + 1, $"{code} {page}: cut off: {text}");
                    if (GetScroll(part) is not { } list || list.GetParent() == menu) // that one moves whole pages, on a PC it should not have to
                        Expect(at.End.Y <= 901 && at.Position.Y >= -1, $"{code} {page}: too high: {text}");
                }
                await Shot($"lang_{code}_{page}");
            }
            static ScrollContainer? GetScroll(Node? part) => part == null ? null : part as ScrollContainer ?? GetScroll(part.GetParent());
            menu.Open(Menu.Page.Main);
            await Look("main", menu, 720);
            for (int own = 0; own < 5; own++)
                foreach (int who in new[] { 0, 1, 2, 4 })
                {
                    (options["own"], options["ghost"], options["realm"]) = (own, who, who == 4 ? 3 : 0);
                    options.SetText("maps", "code", own == 4 && who > 0 ? new MapCode(who == 2, 2, 5, who == 4).ToString() : null);
                    menu.Open(Menu.Page.NewGame);
                    await Look($"new{own}{who}", menu, 1080);
                }
            (options["own"], options["ghost"], options["realm"]) = (0, 1, 0);
            options.SetText("maps", "code", null);
            for (int page = 0; page < Diary.Pages.Length; page++)
            {
                menu.OpenDiary(page);
                await Look($"diary{page}", menu, 1600);
            }
            options["fsr"] = 1;
            menu.Open(Menu.Page.Settings);
            for (int tab = 0; tab < 6; tab++)
            {
                menu.ShowTab(tab);
                await Look($"tab{tab}", menu, 1080);
            }
            options["fsr"] = 0;
            Controls.Track(new InputEventScreenTouch()); // another page of controls
            menu.ShowTab(1);
            await Look("touch", menu, 1080);
            Controls.Track(new InputEventKey());
            menu.ShowTab(0);
            menu.Open(Menu.Page.Pause);
            await Look("pause", menu, 720);
            menu.OpenVictory(null, 83.2, 90, 3);
            await Look("victory", menu, 1600);
            menu.Learning = true;
            menu.OpenVictory(null, 83.2, 90, 3);
            await Look("learnt", menu, 1600);
            menu.Learning = false;
            for (int page = 0; page < Menu.WelcomePages; page++)
            {
                menu.ShowWelcome(page);
                await Wait(0.4f);
                await Look($"welcome{page}", menu, 860);
            }
            menu.Visible = !(editor.Visible = true);
            for (int tool = 10; tool >= 0; tool--)
            {
                editor.Choose(tool);
                await Look($"editor{tool}", editor, 1590);
            }
            editor.Visible = false;
            menu.Visible = true;
        }
        // Texts of the game that no page shows
        var said = Languages.Texts.Keys;
        foreach (var color in Enum.GetValues<KeyColor>())
            foreach (string text in new[] { $"{color} key", $"Opens every {ColorName(color)} door", $"You need the {ColorName(color)} key", $"Locked. You need the {ColorName(color)} key" })
                Expect(said.Contains(text), $"no translation: {text}");
        foreach (var (_, title, _, _) in Controls.Actions)
            Expect(said.Contains(title), $"no translation: {title}");
        Languages.Choose(options, 0);
        ShowMainMenu();
    }

    /// <summary>
    /// The first start: page after page, back again, and on into the tutorial.
    /// </summary>
    private async Task CheckWelcome()
    {
        ShowMainMenu();
        menu.ShowWelcome(0);
        for (int page = 0; page < Menu.WelcomePages; page++)
        {
            await Wait(1.2f);
            await Shot($"welcome{page}");
            if (page == 0)
            {
                await Click("Deutsch");
                Expect(TranslationServer.GetLocale() == "de" && menu.Current == Menu.Page.Welcome, "language chosen");
                await Shot("welcome0_de");
                await Click("English");
            }
            if (page == 1)
            {
                var gamma = Slider("gamma").GetGlobalRect();
                await ClickAt(gamma.Position + gamma.Size * new Vector2(0.8f, 0.5f));
                Expect(options["gamma"] > 1.4f, "brightness counts");
                await Shot("welcome1_bright");
                options["gamma"] = 1;
            }
            if (page == 2)
            {
                await Click("Low");
                Expect(options.Preset == 0, "graphics count");
                await Click("High");
            }
            if (page == 3)
            {
                var ghost = Slider("voices").GetGlobalRect();
                await ClickAt(ghost.GetCenter());
                Expect(options["voices"] is > 0.4f and < 0.6f && options["volume"] == 1, "each volume alone");
                options["voices"] = 1;
                await Press(Key.Escape);
                Expect(menu.FindChildren("*", "Label", true, false).Cast<Label>().Any(l => l.Text == "Graphics"), "escape goes back a page");
                await Click("Continue");
            }
            Expect(!menu.Welcomed, "comes again until it was finished");
            if (page < Menu.WelcomePages - 1)
                await Click("Continue");
        }
        await Press(Key.Enter);
        Expect(learning && !InMenu && menu.Welcomed, "leads into the tutorial");
        await Press(Key.Escape);
        await Click("Main menu");
        Expect(!learning && menu.Current == Menu.Page.Main, "the tutorial can be left");
        await Shot("main");
    }

    /// <summary>
    /// Plays the tutorial with real keys, is caught once, and gets through.
    /// </summary>
    private async Task CheckTutorial()
    {
        void Hold(Key key, bool down) => Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = down });
        async Task Until(Func<bool> done, float seconds, string what)
        {
            for (float end = time + seconds; time < end && failed.Count == 0 && !done();) // after the first mistake the rest means nothing
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Expect(done(), $"{what} (lesson {lesson}, at {x:0.0} {z:0.0})");
        }
        async Task Go(float toX, float toZ, Key? with = null)
        {
            Vector2 Way() => new(toX - x, toZ - z);
            if (with is { } more)
                Hold(more, true);
            Hold(Key.W, true);
            await Until(() =>
            {
                yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(Way().X, -Way().Y), 0.2f);
                return Way().Length() < 0.2f || caughtTime >= 0;
            }, 12, $"walks to {toX} {toZ}");
            Hold(Key.W, false);
            if (with is { } held)
                Hold(held, false);
        }
        async Task Next(Lesson now, string? picture = null)
        {
            await Until(() => lesson >= now, 4, $"comes to {now}");
            await Wait(0.45f);
            if (picture != null)
                await Shot(picture);
        }

        options["ghost"] = 0; // the tutorial has its own all the same
        menu.Open(Menu.Page.Main);
        await Click("Tutorial");
        await Wait(1.2f);
        Expect(learning && lesson == Lesson.Look && lessonCaps.Visible, "begins with looking");
        await Shot("learn_look");
        for (float turned = 0; turned < 1.3f; turned += 0.05f)
        {
            yaw += 0.05f;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        await Wait(0.15f);
        await Shot("learn_done");
        await Next(Lesson.Walk, "learn_walk");
        await Go(4.5f, 1.5f);
        await Next(Lesson.Sprint, "learn_sprint");
        await Go(7.6f, 1.5f, Key.Shift);
        await Next(Lesson.Light);
        await Wait(1);
        await Shot("learn_light");
        await Go(8.4f, 1.5f);
        yaw = Mathf.Atan2(lighters[0].Position.X - x, z - lighters[0].Position.Z);
        await Wait(0.3f);
        Expect(prompt.Visible && !lessonCaps.Visible, "one thing at a time at the lighter");
        await Shot("learn_lighter");
        await Press(Key.F);
        await Next(Lesson.Way, "learn_way");
        await Press(Key.H);
        await Next(Lesson.Key);
        await Go(9.5f, 1.5f);
        await Go(9.5f, 3.5f);
        await Go(7.5f, 3.5f);
        await Shot("learn_key");
        await Go(7.5f, 5.5f);
        await Go(4.5f, 5.5f);
        yaw = Mathf.Atan2(locks.Keys.First().At.X - x, z - locks.Keys.First().At.Z);
        await Wait(0.3f);
        await Shot("learn_take");
        await Press(Key.F);
        await Next(Lesson.Door, "learn_door");
        await Go(7.5f, 5.5f);
        await Go(7.5f, 3.5f);
        await Go(9.4f, 3.5f);
        await Wait(0.3f);
        await Shot("learn_unlock");
        await Press(Key.F);
        await Until(() => !locks.Busy, 5, "unlocks");
        effects.Play("bump");
        await Wait(0.3f);
        Expect(doorSound.Playing && doorSound.Stream == Sounds.Varied("door_open"), "the door can be heard, whatever comes after it");
        await Wait(1);
        await Go(13.5f, 3.5f);
        await Next(Lesson.Hide);
        yaw = Mathf.Pi;
        await Wait(1.5f);
        Expect(figure != null && game.Ghost!.Mood == GhostMood.Wandering && caught == 0, "the ghost waits");
        await Shot("learn_ghost");

        // Straight into its arms first
        await Go(13.4f, 4); // clear of the wardrobe, however long the frames are
        await Go(13.4f, 9);
        await Until(() => caught == 1, 8, "caught");
        await Until(() => caughtTime < 0, 4, "goes on");
        Expect(lesson == Lesson.Hide && x < 2, "hiding once more, from the start");
        await Wait(1.5f);
        await Go(9.5f, 1.5f, Key.Shift);
        await Go(9.5f, 3.5f, Key.Shift);
        await Go(13.5f, 3.5f, Key.Shift);
        Expect(caught == 1 && GhostWaits(game.Ghost!), "it waits again");
        await Go(13.4f, 5.4f);
        await Press(Key.F);
        await Next(Lesson.Wait);
        await Until(() => game.Ghost == null || new Vector2((float)game.Ghost.X - x, (float)game.Ghost.Z - z).Length() < 0.9f, 9, "it comes by");
        await Shot("learn_hidden");
        await Until(() => lesson > Lesson.Wait || game.Ghost == null, 25, "and goes");
        Expect(caught == 1, "not caught in the wardrobe");
        await Next(Lesson.Leave, "learn_leave");
        await Press(Key.F);
        await Next(Lesson.Sneak, "learn_sneak");
        Expect(lessonCaps.Visible, "nothing covers the next lesson");
        await Go(13.5f, 9.5f, Key.Ctrl);
        await Go(13.5f, 11.5f);
        await Next(Lesson.Lean, "learn_lean");
        Hold(Key.E, true);
        await Wait(0.5f);
        Hold(Key.E, false);
        await Next(Lesson.Book, "learn_book");
        await Go(8.5f, 11.5f);
        Hold(Key.W, true);
        await Until(() => menu.Visible, 12, "the golden book");
        Hold(Key.W, false);
        await Wait(1);
        await Shot("learn_ready");
        Expect(options.Best(RecordName) == null, "no best time");
        await Click("Play");
        Expect(menu.Current == Menu.Page.NewGame && !learning, "on to the real maze");
        options["ghost"] = 1;
    }

    /// <summary>
    /// "--only=hero,torch": just these parts of the check of the menus, for working on them.
    /// </summary>
    private async void CheckOnly(string parts)
    {
        testMaze = MazeGenerator.Generate(11, new Random(8), locks: 1, halls: 1);
        NewMaze(test: testMaze);
        Play();
        await Wait(0.5f);
        try
        {
            foreach (string part in parts.Split(','))
                await Parts[part]();
        }
        catch (Exception e) // or it would never end
        {
            failed.Add(e.ToString());
        }
        GD.Print($"ONLY {parts} {(failed.Count == 0 ? "ok" : "FAILED: " + string.Join(", ", failed))}");
        GetTree().Quit(failed.Count == 0 ? 0 : 1);
    }

    /// <summary>
    /// Clicks through all menus with real mouse and key events, then plays far enough to see that the choices count.
    /// </summary>
    private async void CheckMenu()
    {
        await Wait(1);
        await Shot("menu_main");
        await Click("Settings");
        await Shot("menu_settings");
        await Click("Video");
        var slider = Slider("brightness").GetGlobalRect();
        await ClickAt(slider.Position + slider.Size * new Vector2(0.9f, 0.5f));
        Expect(options["brightness"] > 1.4f && environment.AdjustmentBrightness > 1.4f, "brightness slider");
        options["brightness"] = 1;
        await Click("Graphics");
        await Click("Low");
        Expect(options.Preset == 0 && !environment.VolumetricFogEnabled, "graphics low");
        await Click("High");
        await Press(Key.Escape);
        Expect(menu.Current == Menu.Page.Main, "escape goes back");

        await Click("Play");
        await Click("Hard");
        await Shot("menu_new");
        await Click("Asleep");
        await Click("Start game");
        Expect(!menu.Visible && !backdrop, "game runs");
        Expect(game.Map.Max(c => c.X) == 30 && game.Map.Where(c => c.Type == CellType.Key).Select(c => c.KeyColor).Distinct().Count() == 3, "hard: size 31, three keys");
        Expect(game.Ghost == null, "no ghost");

        await Press(Key.Escape);
        Expect(menu.Visible && menu.Current == Menu.Page.Pause, "escape pauses");
        float before = time;
        await Shot("menu_pause");
        Expect(time == before, "the world stands still");
        await Press(Key.Escape);
        Expect(!menu.Visible, "escape continues");

        await Press(Key.Escape);
        await Click("Main menu");
        Expect(menu.Current == Menu.Page.Main && backdrop, "back to the main menu");
        await Click("Play");
        await Click("Easy");
        await Click("Awake");
        await Click("Start game");
        Expect(game.Map.Max(c => c.X) == 10 && game.Ghost != null, "easy: size 11, with ghost");

        // The hint (H) still fits after the ghost caught the player
        await Press(Key.H);
        Expect(hintWay != null, "H shows the hint");
        var start = (game.Player.X, game.Player.Y); // the player object itself moves
        var to = hintWay![Math.Min(1, hintWay.Count - 1)];
        game.MovePlayerTo(to.X, to.Y);
        ShowHint(true);
        (x, z) = (to.X + 0.5f, to.Y + 0.5f);
        (caughtTime, caughtYaw, caughtFrom) = (0, yaw, new Vector3(x, 0, z - 0.5f));
        for (int i = 0; i < 6; i++)
        {
            await Wait(i == 0 ? CaughtSeconds - 0.35f : i == 1 ? 0.15f : 0.35f);
            await Shot($"caught{i}");
        }
        Expect(caughtTime < 0 && caughtScreen.Visible, "says that the ghost caught the player");
        await Wait(1.5f);
        Expect(!caughtScreen.Visible, "and goes again");
        Expect((game.Player.X, game.Player.Y) == start && hintWay!.SequenceEqual(game.GetPathToGoal()!), "hint after being caught");

        if (Argument("menu") != "2") // "--menu=2": without the parts that "--only=" can run beside it
            foreach (var part in Parts.Where(p => p.Key is not ("graphics" or "scores" or "pages" or "story" or "kept" or "builder" or "host" or "join"))) // that one measures and has to run alone
                await part.Value();

        // Leaning: beside an opening, the head looks round the corner while the body stays behind it
        bool Open(int cx, int cy) => cells.TryGetValue((cx, cy), out var c) && game.IsPassable(c);
        var steps = new[] { (0, -1), (1, 0), (0, 1), (-1, 0) };
        var (at, d, right) = (from c in game.Map.Where(c => c.Type == CellType.Path)
                              from i in Enumerable.Range(0, 4)
                              from side in new[] { true, false }
                              let f = steps[i]
                              let n = steps[(i + (side ? 1 : 3)) % 4]
                              where !game.HallCells.ContainsKey((c.X, c.Y)) && Open(c.X, c.Y) && Open(c.X + n.Item1, c.Y + n.Item2) && !Open(c.X + f.Item1, c.Y + f.Item2)
                                    && Open(c.X + n.Item1 + f.Item1, c.Y + n.Item2 + f.Item2) && Open(c.X + n.Item1 + 2 * f.Item1, c.Y + n.Item2 + 2 * f.Item2)
                              select (c, i, side)).First();
        var (look, next) = (steps[d], steps[(d + (right ? 1 : 3)) % 4]);
        game.MovePlayerTo(at.X, at.Y);
        (x, z, yaw) = (at.X + 0.5f + 0.2f * next.Item1, at.Y + 0.5f + 0.2f * next.Item2, d * Mathf.Pi / 2);
        var (farX, farZ) = (at.X + next.Item1 + 2 * look.Item1 + 0.5f, at.Y + next.Item2 + 2 * look.Item2 + 0.5f);
        void Hold(Key key, bool down) => Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Keycode = key, Pressed = down });
        var (toOpening, toWall) = right ? (Key.E, Key.Q) : (Key.Q, Key.E);
        var body = (x, z);
        var (awake, seenGhost) = (game.Ghost, figure);
        (game.Ghost, figure) = (null, null);
        if (seenGhost != null)
            seenGhost.Visible = false;
        Expect(!InSight(farX, farZ), "standing behind the corner");
        await Shot("lean_before");
        Hold(toOpening, true);
        await Wait(0.8f);
        Expect(InSight(farX, farZ) && Mathf.Abs(lean) > 0.35f && (x, z) == body, "leaning looks round the corner");
        await Shot("lean");
        foreach (int way in new[] { -1, 1 }) // and in the open, if there is room
        {
            var stood = (x, z, yaw);
            var (cross, turned) = (from c in cells.Values where Open(c.X, c.Y) from i in Enumerable.Range(0, 4)
                                   let r = steps[(i + 1) % 4] let f = steps[i]
                                   where Open(c.X + r.Item1, c.Y + r.Item2) && Open(c.X - r.Item1, c.Y - r.Item2) && Open(c.X + f.Item1, c.Y + f.Item2)
                                   select (c, i)).First();
            Hold(toOpening, false);
            (x, z, yaw) = (cross.X + 0.5f, cross.Y + 0.5f, turned * Mathf.Pi / 2);
            Hold(way > 0 ? Key.E : Key.Q, true);
            await Wait(0.9f);
            Expect(lean * way > 0.35f, $"leans {way}");
            await Shot(way > 0 ? "lean_right" : "lean_left");
            pitch = -0.95f;
            await Wait(0.3f);
            await Shot(way > 0 ? "lean_right_down" : "lean_left_down");
            pitch = 0;
            Hold(way > 0 ? Key.E : Key.Q, false);
            (x, z, yaw) = stood;
        }
        (game.Ghost, figure) = (awake, seenGhost);
        Hold(toOpening, false);
        (x, z) = (at.X + 0.5f - 0.2f * next.Item1, at.Y + 0.5f - 0.2f * next.Item2);
        if (!Open(at.X - next.Item1, at.Y - next.Item2))
        {
            Hold(toWall, true);
            await Wait(0.8f);
            Expect(Mathf.Abs(lean) < 0.06f, "the head stays out of the wall");
            Hold(toWall, false);
        }
        await Wait(0.8f);
        Expect(Mathf.Abs(lean) < 0.01f, "upright again");

        CheckGhostMoves();

        // Winning: first time, slower, faster
        Expect(options.Best(RecordName) == null, "no record at first");
        await Win();
        double first = options.Best(RecordName) ?? 0;
        Expect(first > 1 && first == played, "first record");
        await Wait(1.6f); // counted up, sealed
        await Shot("menu_victory");
        await Click("Next maze");
        Expect(!menu.Visible && played < 1, "the clock starts again");
        played = first + 60;
        await Win();
        Expect(options.Best(RecordName) == first, "slower: the record stays");
        await Shot("menu_slower");
        await Click("Next maze");
        played = 0.5;
        await Win();
        Expect(options.Best(RecordName) < first, "faster: new record");
        await Press(Key.Escape);
        Expect(menu.Current == Menu.Page.Main && backdrop, "escape leads to the main menu");
        await Click("Play");
        await Shot("menu_record");
        options["ghost"] = 0;
        Expect(options.Best(RecordName) == null, "without the ghost: a record of its own");

        // Options and records survive a restart
        string file = Path.Combine(checkFolder!, "settings.cfg");
        File.Delete(file);
        string ownFile = Menu.FileRecord(@"C:\Meine Labyrinthe\Größe [1] = gut.json");
        var written = new Options(file) { ["volume"] = 0.4f };
        written.RecordTime(ownFile, 83.21);
        var read = new Options(file);
        Expect(Mathf.IsEqualApprox(read["volume"], 0.4f) && read.Best(ownFile) == 83.21 && Menu.Time(83.21) == "01:23.21", "saved and read again");

        GD.Print($"MENU CHECK {(failed.Count == 0 ? "ok" : "FAILED: " + string.Join(", ", failed))}");
        GetTree().Quit(failed.Count == 0 ? 0 : 1);
    }

    /// <summary>
    /// The settings, page by page, other keys, and a game played with a controller (its events only, no real one needed).
    /// </summary>
    private async void CheckSettings()
    {
        async Task Send(params InputEvent[] events)
        {
            foreach (var input in events)
                Input.ParseInputEvent(input);
            await Wait(0.15f);
        }
        InputEventJoypadMotion Axis(JoyAxis axis, float value) => new() { Axis = axis, AxisValue = value };
        InputEventJoypadButton Pad(JoyButton button, bool pressed) => new() { ButtonIndex = button, Pressed = pressed };
        InputEventKey Hold(Key key, bool pressed) => new() { PhysicalKeycode = key, Keycode = key, Pressed = pressed };
        async Task Tap(JoyButton button)
        {
            await Send(Pad(button, true));
            await Send(Pad(button, false));
        }
        Button Of(string action) => (Button)menu.FindChild(action, true, false);
        string Key(string action) => Controls.Name(options, action, false);
        async Task Rebind(string action)
        {
            Of(action).GrabFocus();
            await Wait(0.1f);
            await ClickAt(Of(action).GetGlobalRect().GetCenter());
            Expect(Of(action).Text.StartsWith("Press"), $"waits for a key: {action}");
        }
        float Bus(string name) => Mathf.DbToLinear(AudioServer.GetBusVolumeDb(AudioServer.GetBusIndex(name)));

        Expect(options["help"] == 0, "the help is off at first");
        options["help"] = 1;
        options["ghost"] = 0;
        await Wait(0.5f);
        await Click("Settings");
        foreach (string page in new[] { "Game", "Controls", "Controller", "Video", "Graphics", "Audio" })
        {
            await Click(page);
            await Shot($"settings_{page.ToLowerInvariant()}");
        }

        // Audio, video and graphics count
        await ClickAt(Slider("voices").GetGlobalRect().GetCenter());
        Expect(Mathf.Abs(Bus(Sounds.Ghost) - 0.5f) < 0.06f && Bus(Sounds.Effects) > 0.99f, "volume of the ghost alone");
        await Click("Back to defaults");
        Expect(Bus(Sounds.Ghost) > 0.99f, "audio defaults");
        await Click("Graphics");
        await Click("Low");
        Expect(options.Preset == 0 && options["aa"] == 0 && GetViewport().Scaling3DScale < 0.7f && !environment.SdfgiEnabled && !environment.SsrEnabled && !MazeMesh.Stone.HeightmapEnabled, "preset low");
        await Click("Normal"); // the fog
        Expect(options.Preset == -1 && environment.VolumetricFogEnabled, "own mixture");
        await Click("Ultra");
        Expect(options.Preset == 3 && environment.SsilEnabled && environment.SdfgiEnabled && environment.SsrEnabled && MazeMesh.Stone.HeightmapEnabled && GetViewport().Msaa3D == Viewport.Msaa.Msaa4X, "preset ultra");
        options["aa"] = 5;
        Expect(GetViewport().UseTaa && GetViewport().Msaa3D == Viewport.Msaa.Disabled, "TAA");
        await Shot("settings_custom");
        await Click("High");
        Expect(options.Preset == 2 && GetViewport().Msaa3D == Viewport.Msaa.Msaa4X && GetViewport().Scaling3DScale == 1, "preset high");
        await Click("FSR 2");
        Expect(options.Preset == 2 && GetViewport().Scaling3DMode == Viewport.Scaling3DModeEnum.Fsr2 && GetViewport().Scaling3DScale < 0.7f && GetViewport().Msaa3D == Viewport.Msaa.Disabled, "FSR 2");
        await Shot("settings_fsr");
        await Click("FSR 1");
        Expect(GetViewport().Scaling3DMode == Viewport.Scaling3DModeEnum.Fsr && GetViewport().Msaa3D == Viewport.Msaa.Msaa4X, "FSR 1");
        await Click("Simple");
        Expect(GetViewport().Scaling3DMode == Viewport.Scaling3DModeEnum.Bilinear && GetViewport().Scaling3DScale < 0.7f && GetViewport().Msaa3D == Viewport.Msaa.Msaa4X, "simple upscaling");
        await Click("Ultra");
        Expect(options.Preset == 3 && GetViewport().Scaling3DScale < 0.7f, "a preset leaves the upscaling alone");
        await Click("High");
        options.Reset("fsr", "scale");
        Expect(options.Preset == 2 && GetViewport().Scaling3DScale == 1, "without FSR again");
        options["contrast"] = 1.2f;
        options["fpslimit"] = 2;
        Expect(environment.AdjustmentEnabled && environment.AdjustmentContrast > 1.1f && Engine.MaxFps == 60, "contrast and frame limit");
        options.Reset("contrast", "fpslimit");
        Expect(!environment.AdjustmentEnabled && Engine.MaxFps == 0, "video defaults");
        await Click("Video");
        options["size"] = 0;
        await Wait(0.3f);
        Expect(DisplayServer.WindowGetSize() == Options.Sizes[0], "window size");
        foreach (var (choice, mode) in new[] { ("Borderless", DisplayServer.WindowMode.Fullscreen), ("Fullscreen", DisplayServer.WindowMode.ExclusiveFullscreen), ("Window", DisplayServer.WindowMode.Windowed) })
        {
            options["fullscreen"] = Array.IndexOf(new[] { "Window", "Borderless", "Fullscreen" }, choice);
            await Wait(0.6f);
            Expect(DisplayServer.WindowGetMode() == mode, $"{choice}, not {DisplayServer.WindowGetMode()}");
        }
        options["size"] = 1;
        await Wait(0.5f);
        Expect(DisplayServer.WindowGetSize() == Options.Sizes[1], $"window size again, not {DisplayServer.WindowGetSize()}");

        // Other keys: a free one, a taken one (they swap), none
        await Click("Controls");
        await Rebind("forward");
        await Press(Godot.Key.I);
        Expect(Of("forward").Text == "I" && Key("forward") == "I", "forward on I");
        await Rebind("back");
        await Press(Godot.Key.I);
        Expect(Of("back").Text == "I" && Of("forward").Text == "S", "swapped");
        await Rebind("hint");
        await Press(Godot.Key.Escape);
        Expect(Key("hint") == "H" && menu.Current == Menu.Page.Settings, "escape changes nothing");
        await Rebind("hide");
        await Send(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true }, new InputEventMouseButton { ButtonIndex = MouseButton.Right });
        Expect(Key("hide") == "Right mouse", "a mouse button");
        await Shot("settings_rebound");

        // Controller: change the page, put the hint on a trigger
        await Tap(JoyButton.RightShoulder);
        await Rebind("hint");
        await Send(Axis(JoyAxis.TriggerRight, 0.7f), Axis(JoyAxis.TriggerRight, 1), Axis(JoyAxis.TriggerRight, 0));
        Expect(Of("hint").Text == "RT" && Of("sprint").Text == "Y", "hint on the trigger");
        await Tap(JoyButton.B);
        Expect(menu.Current == Menu.Page.Main, "B goes back");
        Expect(GetViewport().GuiGetFocusOwner() is Button { Text: "Settings" }, "to the button it came from");
        for (int i = 0; i < 12 && GetViewport().GuiGetFocusOwner() is not Button { Text: "Play" }; i++)
            await Tap(JoyButton.DpadUp);
        await Tap(JoyButton.A);
        Expect(menu.Current == Menu.Page.NewGame, "A picks");
        await Click("Start game");

        float Walked(Vector2 from) => new Vector2(x, z).DistanceTo(from);
        async Task<float> Walk(InputEvent on, InputEvent off) // from the start, down the corridor
        {
            PutPlayerAtStart();
            game.MovePlayerTo((int)x, (int)z);
            var from = new Vector2(x, z);
            await Send(on);
            await Wait(0.15f);
            await Send(off);
            return Walked(from);
        }
        float byKey = await Walk(Hold(Godot.Key.S, true), Hold(Godot.Key.S, false));
        Expect(byKey > 0.3f, "walks with the new key");
        Expect(help.Shown.StartsWith("S+A+I+D Walk"), "help shows the new keys");
        float full = await Walk(Axis(JoyAxis.LeftY, -1), Axis(JoyAxis.LeftY, 0)), half = await Walk(Axis(JoyAxis.LeftY, -0.55f), Axis(JoyAxis.LeftY, 0));
        Expect(full > 0.3f && half > 0.05f && half < 0.75f * full, $"walks with the stick, slower with half of it ({full:0.00}, {half:0.00})");
        Expect(await Walk(Axis(JoyAxis.LeftY, -0.1f), Axis(JoyAxis.LeftY, 0)) == 0, "dead zone");
        var (turned, up) = (yaw, pitch);
        await Send(Axis(JoyAxis.RightX, 1), Axis(JoyAxis.RightY, -1));
        Expect(yaw > turned + 0.2f && pitch > up + 0.2f, "looks with the stick");
        await Send(Axis(JoyAxis.RightX, 0), Axis(JoyAxis.RightY, 0));
        await Wait(0.3f);
        await Shot("settings_pad");
        Expect(help.Shown.StartsWith("Left stick Walk") && GetViewport().GetVisibleRect().Encloses(help.GetGlobalRect()), "help shows the controller");
        await Send(Axis(JoyAxis.TriggerRight, 0.3f), Axis(JoyAxis.TriggerRight, 0.6f), Axis(JoyAxis.TriggerRight, 0.8f), Axis(JoyAxis.TriggerRight, 1), Axis(JoyAxis.TriggerRight, 0));
        Expect(hintWay != null, "one pull of the trigger, one press");
        await Send(Pad(JoyButton.RightShoulder, true));
        await Wait(0.3f);
        Expect(Input.GetAxis("lean_left", "lean_right") > 0.9f, "leans with the controller");
        await Send(Pad(JoyButton.RightShoulder, false));
        await Tap(JoyButton.Start);
        Expect(menu.Visible && menu.Current == Menu.Page.Pause, "start pauses");
        await Tap(JoyButton.Start);
        Expect(!menu.Visible, "start continues");
        options["sneaktoggle"] = 1;
        await Send(Hold(Godot.Key.Ctrl, true));
        await Send(Hold(Godot.Key.Ctrl, false));
        Expect(sneaking, "sneak stays on");
        await Send(Hold(Godot.Key.Ctrl, true));
        await Send(Hold(Godot.Key.Ctrl, false));
        Expect(!sneaking, "sneak off again");
        foreach (string part in new[] { "minimap", "clock", "help" })
            options[part] = 0;
        await Wait(0.1f);
        Expect(!minimap.Visible && !clock.Visible && !help.Visible && !frameRate.Visible, "nothing on the screen");

        // Defaults again, and kept over a restart
        await Press(Godot.Key.Escape);
        await Click("Settings");
        await Click("Controls");
        await Click("Back to defaults");
        Expect(Key("forward") == "W" && Key("back") == "S" && Key("hide") == "F" && options["sneaktoggle"] == 0 && Controls.Name(options, "hint", true) == "RT", "key defaults, controller untouched");
        string file = Path.Combine(checkFolder!, "controls.cfg");
        File.Delete(file);
        var written = new Options(file);
        Controls.Bind(written, "sprint", false, new InputEventMouseButton { ButtonIndex = MouseButton.Xbutton1 });
        written.Preset = 1;
        written["fog"] = 0;
        var read = new Options(file);
        Expect(Controls.Name(read, "sprint", false) == "Mouse 4" && read["aa"] == 2 && read["fog"] == 0 && read.Preset == -1, "saved and read again");
        File.WriteAllText(file, "[keys]\nforward=\"key Nonsense\"\nback=5\n[options]\naa=99\ngraphics=\"x\"\n");
        read = new Options(file);
        Controls.Apply(read);
        Expect(Controls.Name(read, "forward", false) == "-" && read["aa"] == 5, "a damaged file does no harm");

        GD.Print($"SETTINGS CHECK {(failed.Count == 0 ? "ok" : "FAILED: " + string.Join(", ", failed))}");
        GetTree().Quit(failed.Count == 0 ? 0 : 1);
    }

    private static string TestMap(string path) => Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "Labryothek.Test", "Maps", path);

    /// <summary>
    /// Walks every hand-made maze from start to goal, with the real movement but without waiting for the frames.
    /// </summary>
    private async void CheckMaps()
    {
        // Not in the menu, but mazes of all shapes to walk through
        var files = new[] { "Easy", "Medium", "Hard" }.SelectMany(level => Directory.GetFiles(TestMap(level), "*.json")).ToList();
        foreach (string file in files)
        {
            NewMaze(file);
            Play();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (MapName is "Easy1" or "Medium1" or "Hard1" or "Hard5")
                await Shot(MapName);

            const float step = 0.02f;
            for (int i = 0; i < 300 / step && wonTime < 0; i++)
            {
                if (hintWay == null)
                    ShowHint(true); // from then on it follows the player
                yaw = Mathf.Atan2(hintWay![0].X + 0.5f - x, z - hintWay[0].Y - 0.5f);
                Move(1, 0, false, step);
            }
            if (wonTime < 0)
                failed.Add($"{MapName} at ({x:0.0}, {z:0.0})");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        GD.Print($"MAPS CHECK {(failed.Count == 0 ? "ok" : "FAILED: " + string.Join(", ", failed))}, {files.Count} maps");
        GetTree().Quit(failed.Count == 0 ? 0 : 1);
    }

    /// <summary>
    /// Takes the pictures for the tools of the level builder: the real things of the game, each on its own before a clear background, cut to its size.
    /// They go to Pictures/ and into the repository: "--check=folder --icons=1" after a change of the models.
    /// </summary>
    private async void TakeIcons()
    {
        var studio = new SubViewport { Size = new Vector2I(900, 900), OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa8X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(studio);
        var light = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Transparent, AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("ffe6cc"), AmbientLightEnergy = 0.9f, TonemapMode = Godot.Environment.ToneMapper.Agx, TonemapExposure = 1.5f
        };
        var eye = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 3.4f, Environment = light };
        studio.AddChild(eye);
        studio.AddChild(new DirectionalLight3D { Rotation = new Vector3(-0.8f, 0.9f, 0), LightColor = new Color("fff0d8"), LightEnergy = 2.4f, ShadowEnabled = true });

        // One cell in a chunk of its own, so nothing around it is drawn
        Node3D Cell(CellType type, KeyColor color = KeyColor.Gold, Furniture piece = Furniture.None)
        {
            var map = (from cy in Enumerable.Range(2, 3) from cx in Enumerable.Range(2, 3)
                       select new Cell { X = cx, Y = cy, Type = (cx, cy) == (3, 3) ? type : type == CellType.Wall ? CellType.Path : CellType.Wall, Furniture = (cx, cy) == (3, 3) ? piece : Furniture.None }).ToList();
            var only = map.Where(c => (c.X, c.Y) == (3, 3)).ToList();
            only[0].KeyColor = color;
            var node = new Node3D();
            if (type is CellType.Key or CellType.Door)
                node.AddChild(new Locks(GameLogic.Unchecked(only), null));
            else
            {
                var all = map.ToDictionary(c => (c.X, c.Y));
                foreach (var other in map.Where(c => (c.X, c.Y) != (3, 3)).ToList()) // only the one is in chunk (0, 0)
                    if (other.X < 4 && other.Y < 4)
                        all.Remove((other.X, other.Y));
                _ = new MazeMesh(GameLogic.Unchecked(map), all, node, (0, 0));
            }
            node.Position = new Vector3(-3.5f, 0, -3.5f);
            return node;
        }
        async Task Take(string name, Node3D what, float turn, float down, Func<Node3D, bool>? hide = null)
        {
            var place = new Node3D();
            place.AddChild(what);
            studio.AddChild(place);
            foreach (var part in place.FindChildren("*", "", true, false).OfType<Node3D>())
                if (part is GpuParticles3D or CpuParticles3D or MeshInstance3D { Mesh: PlaneMesh } || hide?.Invoke(part) == true)
                    part.Visible = false;
            var way = new Basis(Vector3.Up, turn) * new Basis(Vector3.Right, -down);
            eye.Transform = new Transform3D(way, new Vector3(0, 0.6f, 0) + way.Z * 8);
            await Wait(0.4f);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var image = studio.GetTexture().GetImage();
            var used = image.GetUsedRect();
            int side = Math.Max(used.Size.X, used.Size.Y);
            var square = Image.CreateEmpty(side, side, false, image.GetFormat());
            square.BlitRect(image, used, (new Vector2I(side, side) - used.Size) / 2);
            square.Convert(Image.Format.Rgba8);
            square.Resize(160, 160, Image.Interpolation.Lanczos);
            square.SavePng(ProjectSettings.GlobalizePath($"res://Pictures/tool_{name}.png"));
            place.QueueFree();
        }

        await Take("wall", Cell(CellType.Wall), 0.6f, 0.55f);
        await Take("path", Cell(CellType.Path), 0.6f, 0.75f);
        var player = new PlayerFigure();
        await Take("start", player, Mathf.Pi + 0.5f, 0.2f);
        var goal = new Goal();
        goal.Animate(1, new Vector3(1, 0, 2.7f)); // the book lies on its place and faces the camera
        light.TonemapExposure = 0.55f; // or the gold turns white
        await Take("target", goal, 1.1f, 0.6f, part => part is Light3D || part is MeshInstance3D && part.GetParent() == goal); // only the book
        light.TonemapExposure = 1.5f;
        foreach (var each in Enum.GetValues<KeyColor>())
        {
            var key = Locks.KeyModel(each);
            key.Rotation = new Vector3(0, 0.35f, 0.8f);
            key.Scale = Vector3.One * 5;
            await Take($"key_{each.ToString().ToLowerInvariant()}", key, 0, 0.1f);
            await Take($"door_{each.ToString().ToLowerInvariant()}", Cell(CellType.Door, each), 0.45f, 0.2f);
        }
        await Take("table", Cell(CellType.Path, piece: Furniture.Table), 0.5f, 0.5f);
        await Take("altar", Cell(CellType.Path, piece: Furniture.Altar), 0.5f, 0.5f);
        await Take("books", Cell(CellType.Path, piece: Furniture.Books), 0.5f, 0.5f);
        var steps = (from part in Enumerable.Range(0, 3) select new Cell { X = part, Y = 1, Type = CellType.Path, Stairs = (1, part), Furniture = Furniture.None }).ToList();
        var flight = new Node3D { Position = new Vector3(-1.5f, 0, -1.5f) };
        _ = new MazeMesh(GameLogic.Unchecked(steps), steps.ToDictionary(c => (c.X, c.Y)), flight, (0, 0));
        await Take("stairs", flight, 0.6f, 0.35f);
        await Take("wardrobe", Cell(CellType.Path, piece: Furniture.WardrobeUp), 0.5f, 0.35f);
        GetTree().Quit();
    }

    /// <summary>
    /// Builds a maze with the mouse, plays it, saves it and plays the file.
    /// </summary>
    private async void CheckEditor()
    {
        async Task Drag((int x, int y) from, (int x, int y) to, MouseButton with = MouseButton.Left)
        {
            Vector2 a = editor.Middle(from.x, from.y), b = editor.Middle(to.x, to.y);
            var view = GetViewport();
            view.PushInput(new InputEventMouseButton { ButtonIndex = with, Pressed = true, Position = a, GlobalPosition = a }, true);
            view.PushInput(new InputEventMouseMotion { Position = b, GlobalPosition = b, Relative = b - a, ButtonMask = with == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right }, true);
            view.PushInput(new InputEventMouseButton { ButtonIndex = with, Pressed = false, Position = b, GlobalPosition = b }, true);
            await Wait(0.1f);
        }
        Button Named(string text) => editor.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == text);
        void SetSize(int inner) => ((HSlider)editor.FindChildren("*", "HSlider", true, false)[0]).Value = inner;
        bool Ready() => !Named("Save").Disabled && !Named("Play this maze").Disabled;

        await Wait(0.5f);
        await Click("Level Builder");
        Expect(editor.Visible && !Ready(), "empty maze: not playable");
        SetSize(5);
        await Click("Empty");
        await Press(Key.Key2);
        await Drag((1, 1), (5, 1));
        await Drag((1, 1), (1, 4));
        await Press(Key.Key3);
        await Drag((1, 1), (1, 1));
        Expect(!Ready(), "no target yet");
        await Press(Key.Key4);
        await Drag((5, 1), (5, 1));
        Expect(Ready(), "start, way and target: playable");
        await Press(Key.Key6);
        await Press(Key.C);
        await Drag((4, 1), (4, 1));
        Expect(!Ready(), "a door without a key");
        await Press(Key.Key5);
        await Drag((1, 4), (1, 4));
        Expect(Ready(), "a door with its key");
        await Drag((3, 1), (3, 1), MouseButton.Right);
        Expect(!Ready(), "right button: wall");
        await Press(Key.Z, ctrl: true);
        Expect(Ready(), "undo");
        await Press(Key.Y, ctrl: true);
        Expect(!Ready(), "redo");
        await Press(Key.Z, ctrl: true);
        await Shot("editor_small");

        // The real mouse and keys move the view
        async Task<bool> Moves(params InputEvent[] inputs)
        {
            var was = editor.Middle(5, 5);
            foreach (var input in inputs)
                if (input is InputEventKey)
                    Input.ParseInputEvent(input);
                else
                    GetViewport().PushInput(input, true);
            await Wait(0.3f);
            return editor.Middle(5, 5).DistanceTo(was) > 5;
        }
        var spot = editor.Middle(2, 3);
        InputEventMouseButton Wheel(bool down) => new() { ButtonIndex = MouseButton.WheelUp, Pressed = down, Position = spot, GlobalPosition = spot };
        Expect(await Moves(Wheel(true), Wheel(false)), "the wheel zooms");
        Expect(await Moves(new InputEventMouseMotion { Position = spot, GlobalPosition = spot, Relative = new Vector2(80, 0), ButtonMask = MouseButtonMask.Middle }), "the middle button turns");
        Expect(await Moves(new InputEventKey { PhysicalKeycode = Key.D, Keycode = Key.D, Pressed = true }), "D moves");
        await Moves(new InputEventKey { PhysicalKeycode = Key.D, Keycode = Key.D, Pressed = false });
        await Press(Key.F);
        Expect(editor.Middle(2, 3).DistanceTo(spot) < 1, "F shows the whole maze again");

        // Turned, closer and flatter the mouse still finds every cell, and a stroke along a wall digs only this wall
        editor.View.Turn(2.2f, -0.35f);
        editor.View.Zoom(0.8f, GetViewport().GetVisibleRect().GetCenter());
        await Wait(0.2f);
        editor.View.Point((3, 3), CellType.Door, KeyColor.Purple);
        await Shot("editor_turned");
        var wrong = from cy in Enumerable.Range(1, 5) from cx in Enumerable.Range(1, 5) where editor.View.Walls.Contains((cx, cy)) && editor.View.Pick(editor.Middle(cx, cy), editor.View.Heights) != (cx, cy) select (cx, cy);
        Expect(!wrong.Any(), "the mouse finds the walls");
        var stood = new HashSet<(int x, int y)>(editor.View.Walls);
        await Press(Key.Key2);
        await Drag((3, 3), (5, 3));
        Expect(stood.Except(editor.View.Walls).Order().SequenceEqual(new[] { (3, 3), (4, 3), (5, 3) }), "a stroke digs what it passes");
        await Press(Key.Z, ctrl: true);
        Expect(stood.SetEquals(editor.View.Walls), "undone in the model, too");
        await Press(Key.F);

        await Click("Play this maze");
        Expect(!InMenu && game.Map.Count == 49 && game.Map.Single(c => c.Type == CellType.Door).KeyColor == KeyColor.Blue, "the drawn maze runs");
        await CheckDoor();
        await Win();
        Expect(options.Best(RecordName) == null, "a test run is no record");
        await Shot("editor_victory");
        await Click("Same maze again");
        Expect(!InMenu && testMaze != null, "test run again");
        await Press(Key.Escape);
        await Click("Back to editor");
        Expect(editor.Visible && !menu.Visible && Ready(), "back in the editor");

        // The folder of the check itself: empty at first
        foreach (string old in Directory.GetFiles(Editor.Folder, "*.json"))
            File.Delete(old);
        string own = Path.Combine(Editor.Folder, "Mein Labyrinth.json"), broken = Path.Combine(Editor.Folder, "broken.json");
        await Press(Key.Escape);
        await Click("Play");
        await Click("Custom");
        await Shot("own_empty");
        Button Start() => menu.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == "Start game");
        Expect(options["own"] == 1 && menu.OwnFile == null && Start().Disabled, "no maze of one's own yet");
        await Click("Level Builder");
        Expect(editor.Visible, "from the empty list to the level builder");
        editor.SaveTo(own);
        SetSize(29);
        await Click("Generate");
        Expect(Ready(), "generated maze");
        await Wait(1);
        double whole = Engine.GetFramesPerSecond();
        await Shot("editor_generated");
        editor.View.Zoom(0.3f, editor.Middle(15, 15));
        await Wait(1.2f);
        GD.Print($"editor: {whole} FPS with the whole maze, {Engine.GetFramesPerSecond()} near, model built in {editor.View.LastBuild} ms");
        await Shot("editor_near");
        await Press(Key.F);
        await Click("Play this maze");
        Expect(game.Map.Max(c => c.X) == 30, "size 29 plus walls");
        await Press(Key.Escape);
        await Click("Back to editor");

        // A hall without corridors, with pillars and a door in the open: nothing the generator would make
        SetSize(8);
        await Click("Empty");
        await Press(Key.Key2);
        for (int y = 1; y <= 8; y++)
            await Drag((1, y), (8, y));
        await Press(Key.Key1);
        await Drag((3, 3), (3, 3));
        await Drag((6, 5), (6, 6));
        await Press(Key.Key6);
        await Drag((4, 4), (4, 4));
        await Press(Key.Key3);
        await Drag((1, 8), (1, 8));
        Expect(editor.Maze.Single(c => c.Type == CellType.Start).Facing == null, "looks down the way by itself");
        await Press(Key.R);
        await Drag((1, 8), (1, 8));
        Expect(editor.Maze.Single(c => c.Type == CellType.Start).Facing == 1, "R turns the view at the start");
        await Press(Key.Key4);
        await Drag((8, 1), (8, 1));
        Cell At(int cx, int cy) => editor.Maze.First(c => (c.X, c.Y) == (cx, cy));
        Expect(editor.Maze.All(c => c.Furniture == Furniture.None), "a drawn room is free");
        await Press(Key.Key7);
        await Drag((2, 6), (2, 6));
        await Drag((1, 2), (1, 2));
        await Shot("editor_table");
        Expect(At(2, 6).Furniture == Furniture.Table && At(1, 2).Furniture == Furniture.None, "a table stands where there is room, not at a wall");
        await Press(Key.Key9);
        await Drag((4, 7), (4, 7));
        Expect(At(4, 7).Furniture == Furniture.Books, "books in the same room");
        await Press(Key.Key8);
        await Drag((4, 7), (4, 7));
        await Press(Key.Key9);
        await Drag((7, 2), (7, 2));
        await Press(Key.Key0);
        await Drag((4, 1), (4, 1));
        await Press(Key.R);
        await Press(Key.R);
        await Press(Key.R);
        await Drag((1, 3), (1, 3));
        await Press(Key.R);
        await Press(Key.R);
        await Press(Key.R);
        await Drag((3, 8), (3, 8));
        await Drag((4, 3), (4, 3));
        Expect(At(4, 1).Furniture == Furniture.WardrobeUp && At(1, 3).Furniture == Furniture.WardrobeLeft && At(3, 8).Furniture == Furniture.WardrobeDown && At(4, 3).Furniture == Furniture.None,
               "wardrobes on the chosen sides, none without a wall");
        // The right button brings back what was there before, one step per click
        await Drag((4, 7), (4, 7), MouseButton.Right);
        Expect(At(4, 7) is { Type: CellType.Path, Furniture: Furniture.None }, "the altar goes, the path stays");
        await Drag((4, 7), (4, 7), MouseButton.Right);
        Expect(At(4, 7).Type == CellType.Wall, "then the path");
        await Press(Key.Key5);
        await Drag((4, 7), (4, 7));
        await Drag((4, 7), (4, 7), MouseButton.Right);
        Expect(At(4, 7).Type == CellType.Wall, "a key put on a wall leaves the wall");
        for (int i = 0; i < 4; i++)
            await Press(Key.Z, ctrl: true);
        Expect(At(4, 7).Furniture == Furniture.Altar, "undone");
        await Press(Key.Key1);
        await Drag((5, 2), (5, 2));
        Expect(At(5, 2).Type == CellType.Wall, "a wall on the path");
        await Drag((5, 2), (5, 2), MouseButton.Right);
        Expect(At(5, 2).Type == CellType.Path, "the right button brings the path back");
        Expect(At(4, 7).Furniture == Furniture.Altar, "undone: the altar again");
        await Press(Key.Key0);
        // Whichever way the maze is turned, "Top" is the wall further up on the screen
        await Press(Key.R);
        await Press(Key.R);
        editor.View.Turn(Mathf.Pi / 2, 0);
        await Wait(0.2f);
        var (up, away) = editor.Middle(4, 4).Y > editor.Middle(5, 4).Y ? (new Vector2I(8, 5), Furniture.WardrobeRight) : (new Vector2I(1, 5), Furniture.WardrobeLeft);
        await Drag((up.X, up.Y), (up.X, up.Y));
        Expect(At(up.X, up.Y).Furniture == away, $"turned, the top is {away}, not {At(up.X, up.Y).Furniture}");
        await Shot("editor_wardrobe");
        await Press(Key.F);
        await Wait(0.2f);
        await Shot("editor_rooms");
        await Click("Play this maze");
        await Wait(0.3f);
        Expect(game.Furniture.Count == 3 && maze.Wardrobes.Count == 4, $"plays with 3 pieces and 4 wardrobes, not {game.Furniture.Count} and {maze.Wardrobes.Count}");
        Expect(Enumerable.Range(0, 21).All(i => Free(1.62f, 2.5f + i * 0.1f)), "room to walk past a wardrobe in a corridor");
        Expect(Math.Abs(Mathf.AngleDifference(yaw, Mathf.Pi / 2)) < 0.01f, $"starts looking to the right, not {yaw}");
        var ghost = game.Ghost;
        game.Ghost = null;
        foreach (var (spotX, spotY, from, name) in new[] { (1, 3, new Vector2(3.4f, 2.6f), "wall_left"), (3, 8, new Vector2(3.5f, 6.3f), "wall_down") })
        {
            var way = new Vector2(spotX + 0.5f, spotY + 0.5f) - from;
            game.MovePlayerTo((int)from.X, (int)from.Y);
            (x, z, yaw, pitch) = (from.X, from.Y, Mathf.Atan2(way.X, -way.Y), -0.1f);
            await Wait(0.3f);
            await Shot($"editor_{name}");
        }
        game.MovePlayerTo(3, 8);
        (x, z, yaw) = (3.5f, 8.3f, Mathf.Pi);
        await Press(Key.F);
        await Wait(2.5f);
        Expect(game.PlayerHidden && (int)x == 3 && (int)z == 8, $"hidden in a wardrobe set by hand, at {x} {z}");
        await Shot("editor_inside");
        await Press(Key.F);
        await Wait(1.3f);
        Expect(!game.PlayerHidden && Free(x, z), "and out again");
        game.Ghost = ghost;
        PutPlayerAtStart();
        await Wait(0.2f);
        Expect(!editor.View.Visible && GetViewport().GetCamera3D() == camera, "the game has its camera back");
        await Shot("editor_hall");
        await Win();
        await Click("Back to editor");

        editor.LoadFrom(own);
        Expect(Ready(), "loaded again");
        File.WriteAllText(broken, "[{\"Type\":1,\"X\":0");
        editor.LoadFrom(broken);
        await Press(Key.Escape);
        Expect(menu.Visible && !editor.Visible && menu.Current == Menu.Page.Main, "escape leaves the editor");

        await Click("Play");
        Button Of(string name) => menu.FindChildren(name, "Button", true, false).Cast<Button>().First();
        Expect(menu.OwnFile == null && Start().Disabled && Of("broken").Disabled && !Of("Mein Labyrinth").Disabled, "the new maze is listed, the broken one locked");
        foreach (var (name, text) in new[] { ("null", "[null]"), ("nothing", "[]"), ("unfinished", File.ReadAllText(own).Replace("\"Type\": 3", "\"Type\": 1")) })
            File.WriteAllText(Path.Combine(Editor.Folder, name + ".json"), text);
        foreach (string map in new[] { "Easy/Easy1", "Medium/Medium1", "Hard/Hard1", "Hard/Hard5" })
            Expect(Editor.Take(TestMap(map + ".json")) == Path.Combine(Editor.Folder, Path.GetFileName(map) + ".json"), $"takes over {map}");
        Expect(Editor.Take(ProjectSettings.GlobalizePath("res://languages.json")) == null && Directory.GetFiles(Editor.Folder).All(f => f.EndsWith(".json") && !f.EndsWith("languages.json")), "but nothing that is no maze");
        menu.Notification((int)NotificationApplicationFocusIn);
        await Wait(0.1f);
        Expect(Of("null").Disabled && Of("nothing").Disabled && !Of("Hard5").Disabled, "new files appear by themselves");
        await Shot("own_list");
        await Click("unfinished");
        Expect(menu.OwnFile == null, "a locked maze cannot be chosen");
        await Click("Mein Labyrinth");
        Expect(menu.OwnFile == own && !Start().Disabled, "chosen");
        await Shot("own_chosen");
        await Click("Normal");
        await Shot("own_normal");
        await Click("Custom");
        await Wait(0.1f);
        Expect(menu.OwnFile == own && Of("Mein Labyrinth").ButtonPressed, "still chosen");
        await Click("Start game");
        Expect(!InMenu && MapName == "Mein Labyrinth" && game.Map.Count == 49, "own file runs");
        await Win();
        Expect(options.Best(Menu.FileRecord(own)) == played, "a record for the file");
        await Shot("own_victory");

        // The draft: what one editor leaves behind, the next one shows
        string draft = Path.Combine(checkFolder!, "draft.json"), copy = Path.Combine(checkFolder!, "copy.json");
        File.Delete(draft);
        var first = new Editor(draft, menu.Theme);
        first.LoadFrom(own);
        var second = new Editor(draft, menu.Theme);
        second.SaveTo(copy);
        Expect(File.ReadAllText(copy) == File.ReadAllText(own), "the draft is kept");
        first.Free();
        second.Free();

        GD.Print($"EDITOR CHECK {(failed.Count == 0 ? "ok" : "FAILED: " + string.Join(", ", failed))}");
        GetTree().Quit(failed.Count == 0 ? 0 : 1);
    }

    /// <summary>
    /// In the drawn maze (start and key at the left, a door before the goal): locked, still shut with the key, unlocked by hand.
    /// </summary>
    private async Task CheckDoor()
    {
        game.Ghost = null;
        var door = game.Map.Single(c => c.Type == CellType.Door);
        void StandBefore()
        {
            game.MovePlayerTo(3, 1);
            (x, z, yaw) = (3.5f, 1.6f, Mathf.Pi / 2 + 0.2f);
        }
        StandBefore();
        await Wait(0.1f);
        Expect(prompt.Shown.Contains("You need the blue key"), $"says which key, not {prompt.Shown}");
        await Shot("door_locked");
        await Press(Key.F);
        Expect(!locks.Busy, "nothing to unlock without the key");
        game.MovePlayerTo(1, 4);
        game.TakeKey(game.Map.First(c => c.Type == CellType.Key).KeyColor);
        StandBefore();
        await Wait(0.4f);
        Expect(!game.IsPassable(door) && prompt.Shown == "F Unlock the door", $"shut although the key is there, {prompt.Shown}");
        Vector2 middle = prompt.GetGlobalRect().GetCenter(), screen = GetViewport().GetVisibleRect().Size;
        Expect(Math.Abs(middle.X - screen.X / 2) < 2 && middle.Y < screen.Y, $"the prompt is in the middle, not at {middle}");
        await Shot("door_prompt");
        await Press(Key.F);
        Expect(locks.Busy && prompt.Shown == "", "the key goes in");
        locks.Stop();
        await Wait(0.2f);
        Expect(!game.IsPassable(door), "interrupted: still shut");
        await Press(Key.F);
        float began = time, slip = 0;
        var bits = Vector3.Zero;
        int shot = 0;
        while (time < began + 2.2f)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (locks.Busy)
                bits = locks.Bits;
            if (locks.Busy && hero.Reach.Much > 0.99f)
                slip = Math.Max(slip, hero.ReachSlip);
            var times = new[] { 0.3f, 0.6f, 0.85f, 1.05f, 1.2f, 1.45f, 2 };
            if (shot < times.Length && time > began + times[shot])
                await Shot($"unlock{shot++}");
        }
        GD.Print($"the hand is at most {slip:0.000} from the key");
        Expect(bits.Z > 0.9f, $"turned outwards the bits point to the right, not to {bits}");
        Expect(slip < 0.015f, $"the hand holds the key, not {slip:0.000} beside it");
        await Wait(1);
        Expect(game.IsPassable(door) && !locks.Busy, "the door is open");
        for (int i = 0; i < 40 && game.Player.X < 4; i++)
        {
            yaw = Mathf.Atan2(1, z - 1.5f);
            Move(1, 0, false, 0.02f);
        }
        Expect(game.Player.X == 4, "through the door");
    }

    /// <summary>
    /// The player's own body: from outside, and looking down while standing, walking, running, sneaking.
    /// </summary>
    private async Task CheckHero()
    {
        var ghost = game.Ghost;
        game.Ghost = null;
        PutPlayerAtStart();
        await Wait(0.5f);
        Expect(hero.Visible, "the player has a body");
        (x, z) = (game.Player.X + 0.5f, game.Player.Y + 0.5f);
        var before = (x, z, yaw);
        async Task See(string name, float down, bool sneak, bool sprint, float seconds)
        {
            (x, z, yaw) = before;
            (sneaking, sprinting) = (sneak, sprint);
            for (float end = time + 1.2f, last = time; time < end; last = time)
            {
                pitch = down;
                sneaking = sneak;
                if (seconds > 0)
                {
                    Move(1, 0, sprint, 0); // walks on the spot
                    sprinting = sprint;
                    bob = 1;
                    stepPhase = Mathf.Pi * seconds;
                }
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await Shot("hero_" + name);
        }
        // The torch goes along with the steps, more so when running
        async Task<float> Swings(bool sneak, bool sprint)
        {
            (x, z, yaw) = before;
            Vector3 low = Vector3.One * 9, high = -low;
            pitch = 0;
            bool shot = false;
            foreach (var (action, held) in new[] { ("forward", true), ("sneak", sneak), ("sprint", sprint) })
                if (held)
                    Input.ActionPress(action);
            for (float from = time; time < from + 2;)
            {
                (x, z, yaw) = before; // walks on the spot
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (time < from + 0.9f)
                    continue;
                var fire = new Basis(Vector3.Up, yaw) * (lantern.Position - new Vector3(x, 0, z));
                (low, high) = (low.Min(fire), high.Max(fire));
                if (sprint && !shot && time > from + 1.3f)
                {
                    shot = true;
                    await Shot("hero_run_a");
                }
            }
            if (sprint)
                await Shot("hero_run_b");
            foreach (string action in new[] { "forward", "sneak", "sprint" })
                Input.ActionRelease(action);
            return (high - low).Length();
        }
        float strolls = await Swings(false, false), sneaks = await Swings(true, false), runs = await Swings(false, true);
        (sneaking, sprinting) = (false, false);
        Expect(strolls is > 0.03f and < 0.12f && runs > 1.5f * strolls && runs < 0.25f && sneaks < strolls, $"the torch swings: sneaking {sneaks:0.000}, walking {strolls:0.000}, running {runs:0.000}");

        // Its light changes, for the eye as well: how bright the picture is, over some seconds
        float Swing(Func<float, float> power) => Enumerable.Range(0, 60).Select(n => Enumerable.Range(0, 60).Select(i => power(n * 3 + i * 0.05f)).ToList()).Average(p => (p.Max() - p.Min()) / p.Average());
        await Wait(0.5f);
        var seen = new List<float>();
        for (int i = 0; i < 25; i++)
        {
            await Wait(0.1f);
            var small = GetViewport().GetTexture().GetImage();
            small.Resize(16, 9, Image.Interpolation.Trilinear);
            seen.Add(Enumerable.Range(0, 144).Average(n => small.GetPixel(n % 16, n / 16).Luminance));
        }
        GD.Print($"flicker: light {Swing(Flicker):0.00}, picture {(seen.Max() - seen.Min()) / seen.Average():0.00}; torch swings {sneaks:0.000} / {strolls:0.000} / {runs:0.000}");
        Expect(Swing(Flicker) is > 0.4f and < 1.1f && (seen.Max() - seen.Min()) / seen.Average() > 0.12f, "the torch flickers visibly");

        // Feet that are down stay where they are, and the fist stays around the torch, however it goes
        int open = Enumerable.Range(0, 4).MaxBy(d => Enumerable.Range(1, 9).TakeWhile(n => Walkable(before.x + n * new[] { 0, 1, 0, -1 }[d], before.z + n * new[] { -1, 0, 1, 0 }[d])).Count());
        foreach (var (name, keys, down) in new[] { ("walk", new[] { "forward" }, -1.2f), ("run", new[] { "forward", "sprint" }, -1.2f), ("sneak", new[] { "forward", "sneak" }, -1.2f), ("walk_again", new[] { "forward" }, 0f), ("back", new[] { "back" }, 0f),
                                                   ("aside", new[] { "right" }, 0f), ("stand", Array.Empty<string>(), 0f), ("crouch", new[] { "sneak" }, -1.2f), ("crouch_ahead", new[] { "sneak" }, -0.5f) })
        {
            (x, z) = (before.x, before.z);
            (yaw, pitch) = ((open + (name == "back" ? 2 : name == "aside" ? 3 : 0)) * Mathf.Pi / 2, down);
            await Wait(0.4f);
            foreach (string key in keys)
                Input.ActionPress(key);
            await Wait(keys.Contains("forward") || name is "back" or "aside" ? 0.25f : 0.8f);
            float slide = 0, slip = 0, way = 0;
            int steps = 0, shots = 0;
            var last = hero.Soles.ToList();
            for (float from = time; time < from + 0.75f;)
            {
                var at = new Vector2(x, z);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                way += at.DistanceTo(new Vector2(x, z));
                var now = hero.Soles.ToList();
                for (int i = 0; i < 2; i++)
                {
                    if (now[i].Down && last[i].Down && now[i].Toe == last[i].Toe)
                        slide += new Vector2(now[i].Sole.X - last[i].Sole.X, now[i].Sole.Z - last[i].Sole.Z).Length();
                    else if (now[i].Down && !last[i].Down)
                        steps++;
                }
                last = now;
                slip = Math.Max(slip, hero.TorchSlip);
                if (shots < (down != 0 ? 2 : 0) && time > from + 0.3f * (shots + 1))
                    await Shot($"feet_{name}{++shots}");
            }
            GD.Print($"feet {name}: way {way:0.00}, slide {slide:0.000}, steps {steps}, torch out of the hand {slip:0.000}, eyes {camera.Position.Y:0.00}");
            Expect(slide < 0.03f && slip < 0.012f, $"{name}: feet slide {slide:0.00} on {way:0.00} cells, torch slips {slip:0.000}");
            foreach (string key in keys)
                Input.ActionRelease(key);
        }
        (x, z, yaw) = before;
        await Wait(0.3f);
        await See("ahead", 0, false, false, 0);
        await See("down", -1.3f, false, false, 0);
        await See("half", -0.75f, false, false, 0);
        await See("walk", -1.2f, false, false, 0.4f);
        await See("run", -1.2f, false, true, 0.6f);
        await See("sneak", -1.2f, true, false, 0);
        await See("sneakwalk", -1.2f, true, false, 0.5f);
        Input.ActionPress("lean_right");
        await See("lean", -1.2f, false, false, 0);
        Input.ActionRelease("lean_right");
        (sneaking, sprinting, pitch) = (false, false, 0);
        // From outside, turning before a camera that stands in the open corridor
        var eye = new Camera3D { Fov = 42, Near = 0.05f };
        AddChild(eye);
        eye.Position = hero.Position + new Basis(Vector3.Up, -yaw) * new Vector3(0, 0.72f, -1.4f);
        eye.LookAt(hero.Position + new Vector3(0, 0.52f, 0));
        eye.MakeCurrent();
        eye.AddChild(new OmniLight3D { LightEnergy = 0.7f, OmniRange = 3, OmniAttenuation = 0.5f, Position = new Vector3(-0.3f, 0.3f, 0) });
        void Turn() => hero.FirstPerson = false;
        RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePreDraw, Callable.From(Turn));
        foreach (var (name, turn) in new[] { ("front", 0.4f), ("side", 1.6f), ("back", 2.7f) })
        {
            yaw = before.yaw + turn; // the body follows
            await Wait(0.6f);
            await Shot("hero_" + name);
        }
        RenderingServer.Singleton.Disconnect(RenderingServer.SignalName.FramePreDraw, Callable.From(Turn));
        eye.Free();
        yaw = before.yaw;
        camera.MakeCurrent();
        game.Ghost = ghost;
        await Wait(0.3f);
    }

    /// <summary>
    /// One wall of every kind, in a maze and in a tower: from straight ahead and along the wall.
    /// </summary>
    private async Task CheckWalls()
    {
        var kinds = new HashSet<string>();
        foreach (int own in new[] { 0, 2 })
        {
            (options["own"], options["difficulty"]) = (own, 2);
            NewMaze();
            game.Ghost = null;
            figure!.Visible = false;
            foreach (var (kind, at) in maze.Sights)
            {
                kinds.Add(kind);
                if (own == 2 && kind is not ("window" or "bars" or "ivy" or "torch"))
                    continue;
                Vector3 front = at * new Vector3(0.5f, 0, 0.62f), wall = at * new Vector3(0.5f, 0, 0);
                game.MovePlayerTo((int)front.X, (int)front.Z);
                foreach (float aside in new[] { 0, 0.75f })
                {
                    (x, z) = (front.X + at.Basis.X.X * 0.15f * Mathf.Sign(aside), front.Z + at.Basis.X.Z * 0.15f * Mathf.Sign(aside));
                    (yaw, pitch) = (Mathf.Atan2(wall.X - front.X, front.Z - wall.Z) - aside, kind is "window" or "bars" && aside > 0 ? -0.45f : 0);
                    notice.Stop();
                    await Wait(0.4f);
                    await Shot($"wall_{(own == 2 ? "tower_" : "")}{kind}{(aside > 0 ? "_aside" : "")}");
                }
                if (kind is "window" or "bars") // close to the pane, from the left and from the right
                    foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 from = at * new Vector3(0.5f + side * 0.22f, 0, 0.3f), to = at * new Vector3(0.5f, 0, -0.25f);
                        (x, z, yaw, pitch) = (from.X, from.Z, Mathf.Atan2(to.X - from.X, from.Z - to.Z), 0.02f);
                        await Wait(0.3f);
                        await Shot($"wall_{(own == 2 ? "tower_" : "")}{kind}_close{(side < 0 ? "_left" : "_right")}");
                        ulong start = Time.GetTicksUsec();
                        int frames = 0;
                        for (; Time.GetTicksUsec() < start + 2_000_000; frames++)
                            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        GD.Print($"close to a window: {frames / 2} FPS");
                    }
                // From farther away, where the place allows it
                var far = new[] { new Vector3(-1.4f, 0, 0.5f), new Vector3(2.4f, 0, 0.5f), new Vector3(0.5f, 0, 2.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(1.5f, 0, 0.5f) }.Select(p => at * p)
                    .FirstOrDefault(p => Enumerable.Range(0, 11).All(i => front.Lerp(p, i / 10f) is var on && Walkable(on.X, on.Z)), front);
                (x, z) = (far.X, far.Z);
                (yaw, pitch) = (Mathf.Atan2(front.X - x, z - front.Z), kind is "window" or "bars" ? -0.3f : 0);
                await Wait(0.4f);
                await Shot($"wall_{(own == 2 ? "tower_" : "")}{kind}_far");
            }
        }
        Expect(new[] { "window", "bars", "torch", "ivy", "crack", "tapestry", "charts", "broken" }.All(kinds.Contains), $"every kind of wall: {string.Join(", ", kinds)}");
        (options["own"], options["difficulty"]) = (0, 1);
        NewMaze(test: testMaze);
        await Wait(0.2f);
    }

    /// <summary>
    /// Candles, cobwebs and a book that falls: it leaves the shelf, tumbles and lies flat on the floor of the corridor.
    /// </summary>
    private async Task CheckDecor()
    {
        NewMaze(test: MazeGenerator.Generate(21, new Random(8), locks: 1, halls: 3)); // large enough for candles on the floor, which are rare
        await Wait(0.3f);
        var ghost = game.Ghost;
        game.Ghost = null;
        var before = (x, z, yaw, pitch);
        var (low, high, web) = maze.Decor.Sights(new Vector3(x, 0, z));
        async Task See(string name, Vector3 at, float far)
        {
            // From the middle of the cell it is in, or the next one that is open
            var stand = new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1) }.Select(d => new Vector2((int)at.X + d.Item1 + 0.5f, (int)at.Z + d.Item2 + 0.5f))
                .Where(p => Walkable(p.X, p.Y)).MinBy(p => Math.Abs(p.DistanceTo(new Vector2(at.X, at.Z)) - far));
            (x, z) = (stand.X, stand.Y);
            var off = new Vector2(at.X - x, at.Z - z).Normalized() * 0.15f; // a step back
            if (Free(x - off.X, z - off.Y))
                (x, z) = (x - off.X, z - off.Y);
            (yaw, pitch) = (Mathf.Atan2(at.X - x, z - at.Z), Mathf.Atan2(at.Y - EyeHeight, stand.DistanceTo(new Vector2(at.X, at.Z))));
            await Wait(0.6f);
            await Shot(name);
        }
        await See("decor_candle_floor", low, 1.1f);
        await See("decor_candle_shelf", high, 1.1f);
        await See("decor_web", web, 0.8f);
        (x, z, yaw, pitch) = before;
        pitch = -0.35f;
        await Wait(0.3f);
        Expect(maze.Decor.DropBooks(new Vector3(x, 0, z), new Vector3(Mathf.Sin(yaw), 0, -Mathf.Cos(yaw)), InSight), "a book falls near the player");
        foreach (float wait in new[] { 0.6f, 0.4f, 0.25f, 1.6f })
        {
            await Wait(wait);
            await Shot($"decor_book{time:0.0}");
        }
        for (float until = time + 4; maze.Decor.Falling && time < until;) // another one may just have started by itself
            await Wait(0.05f);
        var lies = maze.Decor.LastFallen;
        var middle = lies * new Vector3(0.5f, 0.5f, -0.5f);
        Expect(maze.Decor.Fallen > 0 && middle.Y is > 0 and < 0.05f && Math.Abs(lies.Basis.X.Normalized().Y) > 0.99f && Walkable(middle.X, middle.Z),
               $"it lies flat on the floor, at {middle}, thickness up {lies.Basis.X.Normalized().Y:0.00}");
        (x, z, yaw, pitch) = before;
        game.Ghost = ghost;
        NewMaze(test: testMaze);
        await Wait(0.2f);
    }

    /// <summary>
    /// The torch burns down and goes out, it stays possible to see, and a lighter helps.
    /// </summary>
    private async Task CheckTorch()
    {
        var ghost = game.Ghost;
        var before = (x, z, yaw, pitch);
        game.Ghost = null;
        async Task<float> Bright(string name)
        {
            await Shot(name);
            var image = GetViewport().GetTexture().GetImage();
            image.Resize(64, 36);
            float sum = 0;
            for (int i = 0; i < 64 * 36; i++)
                sum += image.GetPixel(i % 64, i / 64).Luminance;
            return sum / (64 * 36);
        }
        bool Reachable(Node3D l) => FrontOf(l) is var f && Walkable(f.X, f.Z) && f != l.Position && l.Position.Y > 0.4f;
        Expect(lighters.Count >= 2 && lighters.All(Reachable), "lighters lie in the maze");
        options["torch"] = 0;
        fuel = 1;
        await Wait(0.2f);
        Expect(fuel == BurnSeconds && !lighters[0].Visible, "a torch that never burns down");
        options.Reset("torch");
        Expect(lighters[0].Visible, "and burns down again");

        // In front of one, as far as there is room
        var lighter = lighters[0];
        var cell = new Vector2((int)FrontOf(lighter).X + 0.5f, (int)FrontOf(lighter).Z + 0.5f);
        game.MovePlayerTo((int)cell.X, (int)cell.Y);
        (x, z) = (cell.X, cell.Y);
        yaw = Mathf.Atan2(lighter.Position.X - x, z - lighter.Position.Z);
        pitch = -0.2f;
        fuel = BurnSeconds;
        await Wait(0.3f);
        Expect(LighterNear() == null, "a full torch needs no lighter");
        await Shot("torch_lighter");
        int open = Enumerable.Range(0, 4).First(d => Walkable(x + new[] { 0, 1, 0, -1 }[d], z + new[] { -1, 0, 1, 0 }[d]));
        (yaw, pitch) = (open * Mathf.Pi / 2, -0.1f);
        await Wait(0.3f);
        maze.Decor.Visible = false; // candles and moon burn on, here only the torch counts
        await Wait(0.2f);
        float full = await Bright("torch_full");
        fuel = 6;
        await Wait(0.3f);
        float weak = await Bright("torch_weak");
        fuel = 0.1f;
        await Wait(3.2f);
        Expect(fuel == 0 && Strength == 0 && lantern.LightEnergy < 0.15f, "the torch goes out");
        float dark = await Bright("torch_out");
        options["gamma"] = 1.6f;
        await Wait(0.2f);
        float lifted = await Bright("torch_out_gamma");
        options.Reset("gamma");
        GD.Print($"torch: full {full:0.000}, weak {weak:0.000}, out {dark:0.000}, with gamma {lifted:0.000}");
        Expect(dark < 0.3f * full && dark > 0.004f && lifted > 1.2f * dark && lifted < 0.5f * full, "dark, but not black");
        maze.Decor.Visible = true;

        var here = (x, z, yaw, pitch); // how it looks from the next cell
        (x, z) = (x + new[] { 0, 1, 0, -1 }[open], z + new[] { -1, 0, 1, 0 }[open]);
        (yaw, pitch) = (Mathf.Atan2(lighter.Position.X - x, z - lighter.Position.Z), -0.35f);
        await Wait(0.4f);
        foreach (int i in new[] { 0, 1, 2, 3 })
        {
            await Shot($"torch_glint{i}");
            await Wait(0.6f);
        }
        (x, z, yaw, pitch) = here;
        yaw = Mathf.Atan2(lighter.Position.X - x, z - lighter.Position.Z);
        await Wait(0.2f);

        var place = lighter.Position;
        await Press(Key.F);
        Expect(relight >= 0, "F takes the lighter");
        int taken = 0;
        foreach (float at in new[] { 0.2f, 0.36f, 0.55f, 0.7f, 0.86f, 0.98f, 1.06f, 1.2f, 1.36f, 1.45f, 1.65f, 1.85f, 2, 2.2f, 2.4f, 2.6f })
        {
            while (relight >= 0 && relight < at)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await Shot($"torch_light{taken++:00}");
        }
        await Wait(1);
        Expect(relight < 0 && fuel > BurnSeconds - 3 && lantern.LightEnergy > 0.3f, "burns like new");
        Expect(lighter.Position != place && Reachable(lighter), "the lighter turns up elsewhere");
        (x, z, yaw, pitch) = before;
        game.MovePlayerTo((int)x, (int)z);
        game.Ghost = ghost;
    }

    /// <summary>
    /// The camera lives while the player stands still, the picture smears only while the view turns, and both can be switched off.
    /// </summary>
    private async Task CheckLens()
    {
        async Task<float> Moves(float seconds)
        {
            var (from, most) = (camera.Transform, 0f);
            for (float end = time + seconds; time < end;)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                most = Math.Max(most, camera.Position.DistanceTo(from.Origin) + camera.Basis.Z.AngleTo(from.Basis.Z));
            }
            return most;
        }
        float Smear() => lens.GetShaderParameter("sweep").AsVector2().Length();

        var ghost = game.Ghost;
        game.Ghost = null;
        await Wait(1);
        var body = (x, z, yaw, pitch);
        float alive = await Moves(1.5f);
        Expect(alive is > 0.004f and < 0.08f && body == (x, z, yaw, pitch), $"standing, only the head moves a little: {alive:0.0000}");
        options["headbob"] = 0;
        await Wait(0.1f);
        float still = await Moves(0.5f);
        Expect(still < 0.0005f, $"head movement off: {still:0.0000}");
        Expect(Smear() < 0.0004f, "nothing smears while the view rests");

        await Shot("lens_on");
        options["film"] = 0;
        await Wait(0.05f);
        await Shot("lens_off");
        options["film"] = 1;
        async Task<float> Turn()
        {
            float most = 0;
            for (float end = time + 0.4f, last = time; time < end; last = time)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Look(new Vector2(4 * (time - last), 0), false);
                most = Math.Max(most, Smear());
            }
            return most;
        }
        float smeared = await Turn();
        await Shot("lens_turning");
        Expect(smeared is > 0.01f and <= 0.05f, $"turning smears the picture: {smeared:0.0000}");
        options["blur"] = 0;
        await Wait(0.1f);
        Expect(await Turn() == 0, "motion blur off");
        options.Reset("headbob", "film", "blur");
        yaw = body.yaw;
        game.Ghost = ghost;
    }

    /// <summary>
    /// Climbing into a wardrobe and out again: the doors open and shut, hidden only once they are shut, the view never jumps.
    /// </summary>
    private async Task CheckWardrobe()
    {
        var (spot, wardrobe) = maze.Wardrobes.First();
        var ghost = game.Ghost;
        game.Ghost = null;
        game.MovePlayerTo(spot.Item1, spot.Item2);
        (x, z, yaw) = (wardrobe.Front.X, wardrobe.Front.Z, wardrobe.Yaw + 2.6f);
        await Wait(0.8f);
        async Task Climb(string name, float[] shots)
        {
            float from = time, jump = 0, opened = 0;
            int shot = 0;
            var before = (x, z, yaw);
            await Press(Key.F);
            Expect(Busy && prompt.Shown == "", "climbs");
            while (Busy)
            {
                Expect(!game.PlayerHidden, "not hidden while the doors are open");
                jump = Math.Max(jump, new Vector2(x - before.x, z - before.z).Length());
                before = (x, z, yaw);
                opened = Math.Max(opened, wardrobe.Doors.Opened);
                if (shot < shots.Length && time - from > shots[shot])
                    await Shot($"{name}{++shot}");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            Expect(opened == 1 && jump < 0.2f, $"{name}: doors open {opened}, moves at most {jump:0.00}");
        }
        await Climb("climb_in", new[] { 0.33f, 0.55f, 0.75f, 1.2f, 1.62f, 1.85f });
        await Wait(0.1f);
        Expect(game.PlayerHidden && wardrobe.Doors.Opened == 0 && prompt.Shown == "F Leave the wardrobe", $"hidden, doors shut, {prompt.Shown}");
        foreach (int way in new[] { 1, -1 })
        {
            for (int i = 0; i < 40; i++)
                Look(new Vector2(way, way) * 0.1f, false); // far more than a full turn in all
            float aside = Mathf.RadToDeg(Mathf.AngleDifference(wardrobe.Yaw, yaw)), up = Mathf.RadToDeg(pitch);
            Expect(Math.Abs(aside - 10 * way) < 0.1f && Math.Abs(up + 10 * way) < 0.1f, $"looks 10 degrees round in the wardrobe, not {aside:0.0} and {up:0.0}");
            await Wait(0.05f); // the camera follows with the next frame
            await Shot(way > 0 ? "look_right" : "look_left");
        }
        await Climb("climb_out", new[] { 0.2f, 0.4f, 0.65f });
        Expect(!game.PlayerHidden && Free(x, z), "out again, free to walk");
        float was = yaw;
        Look(new Vector2(1, 0), false);
        Expect(Math.Abs(yaw - was - 1) < 0.01f, "outside the view is free again");
        yaw = was;
        await Wait(0.6f);
        Expect(wardrobe.Doors.Opened == 0, "they fall shut behind");

        await Press(Key.F);
        await Wait(0.3f);
        caughtTime = 0;
        (caughtYaw, caughtFrom) = (yaw, new Vector3(x, 0, z) + (wardrobe.Front - wardrobe.Inside));
        game.Ghost = ghost;
        await Wait(CaughtSeconds + 0.8f);
        Expect(!Busy && !game.PlayerHidden && wardrobe.Doors.Opened == 0, "caught while climbing in: starts anew, doors shut");
        caughtScreen.Stop(); // or it lies over the pictures of the next check
    }

    /// <summary>
    /// The halls from inside, and hiding under a table: down, round, hidden, a wider view than in the wardrobe, and out again.
    /// </summary>
    private async Task CheckHalls()
    {
        var easy = testMaze;
        const string plan = "#####################"
                          + "#S.......#.........E#"
                          + "#.###...###...#######"
                          + "#...#...........#####"
                          + "###.###.###.###.#####"
                          + "###.....#.........###"
                          + "#####.#######...#####"
                          + "#.......#####...#####"
                          + "#.......#############"
                          + "#.......#############"
                          + "#####################";
        NewMaze(test: plan.Select((c, i) => new Cell { X = i % 21, Y = i / 21, Type = c switch { '#' => CellType.Wall, 'S' => CellType.Start, 'E' => CellType.End, _ => CellType.Path } }).ToList());
        game.Ghost = null;
        if (figure != null)
            figure.Visible = false;
        Expect(game.Furniture.Values.Distinct().Count() == 3 && game.GetPathToGoal() != null, $"all kinds of halls: {string.Join(", ", game.Furniture)}");
        foreach (var kind in new[] { Furniture.Table, Furniture.Altar, Furniture.Books })
        {
            var (at, _) = game.Furniture.First(f => f.Value == kind);
            foreach (var (name, dx, dz, up) in new[] { ("", 1.12f, 1.1f, -0.2f), ("_up", -1.1f, 1.12f, 0.45f), ("_far", 1.12f, -1.1f, 0.2f) })
            {
                (x, z, pitch) = (at.x + 0.5f + dx, at.y + 0.5f + dz, up);
                yaw = Mathf.Atan2(-dx, dz);
                Expect(Free(x, z) && !Free(at.x + 0.5f, at.y + 0.5f), $"{kind}: stands in the way");
                await Wait(0.7f);
                await Shot($"hall_{kind}{name}");
                if (kind == Furniture.Altar && name == "")
                    foreach (var (canvas, n) in level.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().Where(m => m.Mesh is QuadMesh { Size.X: > 0.3f } && m.Position.Y < 1.5f).Take(4).Select((m, n) => (m, n)))
                    {
                        var eye = canvas.Position + canvas.Basis.Z * 0.7f;
                        (x, z, pitch, yaw) = (eye.X, eye.Z, 0.15f, Mathf.Atan2(-canvas.Basis.Z.X, canvas.Basis.Z.Z));
                        await Wait(0.3f);
                        await Shot($"portrait{n}");
                    }
            }
        }

        var (table, _) = game.Furniture.First(f => f.Value == Furniture.Table);
        game.MovePlayerTo(table.x, table.y + 1);
        (x, z, yaw, pitch) = (table.x + 0.6f, table.y + 1.4f, 2, 0);
        await Wait(0.2f);
        Expect(prompt.Shown == "", $"looks away from the table: {prompt.Shown}");
        yaw = -0.2f;
        await Wait(0.4f);
        Expect(prompt.Shown == "F Hide under the table", prompt.Shown);
        await Shot("table_before");
        async Task Climb(string name, float[] shots)
        {
            float from = time, jump = 0;
            int shot = 0;
            var before = camera.Position;
            await Press(Key.F);
            while (Busy)
            {
                Expect(!game.PlayerHidden, "not hidden on the way");
                jump = Math.Max(jump, camera.Position.DistanceTo(before));
                before = camera.Position;
                if (shot < shots.Length && time - from > shots[shot])
                    await Shot($"{name}{++shot}");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            Expect(jump < 0.3f, $"{name}: moves at most {jump:0.00}");
        }
        await Climb("table_in", new[] { 0.35f, 0.7f, 1, 1.3f, 1.7f });
        await Wait(0.6f);
        Expect(game.PlayerHidden && prompt.Shown == "F Crawl out" && camera.Position.Y is > 0.2f and < MazeMesh.TableHeight - 0.08f, $"under the table: {prompt.Shown}, eyes at {camera.Position.Y:0.00}");
        await Shot("table_under");
        if (figure != null)
        {
            figure.Visible = true;
            for (int i = 0; i < 60; i++) // walks past the table
            {
                figure.Animate(1 / 60f, new Vector3(table.x - 0.6f + i * 0.0167f, 0, table.y + 1.5f), Mathf.Pi / 2, GhostMood.Wandering);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            await Shot("table_ghost");
            figure.Visible = false;
        }
        float outside = yaw, round = 0;
        for (int i = 1; i <= 8; i++) // all the way round
        {
            float was = yaw;
            Look(new Vector2(Mathf.Pi / 4, 0), false);
            round += Mathf.Abs(Mathf.AngleDifference(was, yaw));
            await Wait(0.15f);
            if (i is 2 or 4 or 6)
                await Shot($"table_look{i / 2}");
        }
        Expect(Math.Abs(round - Mathf.Tau) < 0.05f && Math.Abs(Mathf.AngleDifference(outside, yaw)) < 0.05f, $"looks all the way round under the table, not {round:0.0}");
        Look(new Vector2(0, 0.5f), false);
        await Wait(0.15f);
        await Shot("table_down");
        await Climb("table_out", new[] { 0.5f, 0.9f, 1.3f });
        await Wait(0.1f);
        Expect(!game.PlayerHidden && Free(x, z) && Math.Abs(camera.Position.Y - EyeHeight) < 0.05f && (int)x == game.Player.X && (int)z == game.Player.Y, "stands in front of the table again");
        NewMaze(test: easy);
        await Wait(0.3f);
    }

    /// <summary>
    /// The ghost runs along a corridor and round a corner, in even frames: it moves in every one of them, never far at once.
    /// </summary>
    private void CheckGhostMoves()
    {
        var ghost = new GhostFigure();
        AddChild(ghost);
        const float dt = 1 / 60f;
        var bones = (Skeleton3D)ghost.FindChildren("*", "Skeleton3D", true, false)[0];
        Vector3 Bone(string name) => bones.GetBoneGlobalPose(bones.FindBone(name)).Origin;
        float still = 0, most = 0, place = 0;
        var before = (Vector3.Zero, Vector3.Zero, Vector3.Zero);
        for (int i = 0; i < 240; i++)
        {
            float way = i * dt * 2.5f;
            ghost.Animate(dt, way < 4 ? new Vector3(way, 0, 0) : new Vector3(4, 0, way - 4), way < 4 ? Mathf.Pi / 2 : Mathf.Pi, GhostMood.Hunting);
            var now = (Bone("head"), Bone("handL"), ghost.Position);
            if (i > 60)
            {
                float turned = (now.Item1 - before.Item1).Length() + (now.Item2 - before.Item2).Length();
                still += turned < 0.0005f ? 1 : 0;
                most = Math.Max(most, turned);
                place = Math.Max(place, now.Item3.DistanceTo(before.Item3));
            }
            before = now;
        }
        ghost.Free();
        Expect(still <= 2 && most < 0.2f && place < 0.06f, $"the ghost moves smoothly (still {still} of 179 frames, head and hand at most {most:0.000} m, moves at most {place:0.000})");
    }

    /// <summary>
    /// Both figures in a studio of their own, without the filters of the game: all round and close up.
    /// </summary>
    private async Task CheckFigures()
    {
        var studio = new SubViewport { Size = new Vector2I(960, 1080), OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var eye = new Camera3D { Fov = 30, Near = 0.02f };
        AddChild(studio);
        studio.AddChild(new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("2a2622"), AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("8fa0b8"), AmbientLightEnergy = 0.35f, TonemapMode = Godot.Environment.ToneMapper.Aces, SsaoEnabled = true, SsaoRadius = 0.1f
        } });
        studio.AddChild(eye);
        var lights = new Node3D();
        studio.AddChild(lights);
        lights.AddChild(new SpotLight3D { Position = new Vector3(-1.2f, 1.9f, 1.6f), LightColor = new Color("ffd2a0"), LightEnergy = 5, SpotRange = 6, SpotAngle = 40, ShadowEnabled = true, RotationDegrees = new Vector3(-33, -37, 0) });
        lights.AddChild(new OmniLight3D { Position = new Vector3(1.4f, 1.2f, -1.2f), LightColor = new Color("86b4ff"), LightEnergy = 1.6f, OmniRange = 4 });
        studio.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(80, 6) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("3b342d") } });
        PlayerFigure player = new() { FirstPerson = false };
        GhostFigure other = new();
        foreach (var (who, one, tall) in new (string, Node3D, float)[] { ("hero", player, 1), ("ghost", other, 1.34f) })
        {
            studio.AddChild(one);
            one.Rotation = new Vector3(0, Mathf.Pi, 0);
            for (int i = 0; i < 90; i++) // comes to rest
                if (one == player)
                    player.Animate(1 / 60f, null, 0, 0, 0, 0, false, Vector2.Zero);
                else
                    other.Animate(1 / 60f, Vector3.Zero, Mathf.Pi, GhostMood.Wandering);
            foreach (var (name, turn, far, high, height) in new[] { ("front", 0.35f, 2.3f, 0.5f, 0.55f), ("side", 1.6f, 2.3f, 0.5f, 0.55f), ("back", 2.75f, 2.3f, 0.5f, 0.6f), ("face", 0.25f, 0.62f, who == "hero" ? 0.9f : 0.87f, 0.9f), ("chest", -0.45f, 0.95f, 0.72f, 0.78f), ("legs", 0.5f, 1.05f, 0.25f, 0.4f) })
            {
                eye.Position = new Vector3(Mathf.Sin(turn) * far, height, Mathf.Cos(turn) * far) * tall;
                eye.LookAt(new Vector3(0, high * tall, 0));
                for (int i = 0; i < 3; i++)
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                studio.GetTexture().GetImage().SavePng($"{checkFolder}/{who}_{name}.png");
            }
            if (one == other)
                // Every mood of the ghost, seen from the side of the way it goes
                foreach (var (name, mood, pace, prey) in new[] { ("stand", GhostMood.Wandering, 0f, 0f), ("stride", GhostMood.Wandering, 1, 0), ("listen", GhostMood.Listening, 0, 0), ("search", GhostMood.Searching, 0, 0), ("hunt", GhostMood.Hunting, 2.6f, 1.2f), ("crawl", GhostMood.Hunting, 2.6f, 5) })
                {
                    float way = 0, slow = name is "stand" or "listen" or "search" ? 0.6f : pace > 2 ? 0.066f : 0.13f;
                    for (int i = 0, taken = 0; taken < 8; i++)
                    {
                        way += pace / 60;
                        other.Prey = prey == 0 ? null : new Vector3(way + prey, 0.9f, 0.3f);
                        other.Animate(1 / 60f, new Vector3(way, 0, 0), Mathf.Pi / 2, mood);
                        if (i < 90 || i < 90 + taken * slow * 60)
                            continue;
                        lights.Position = new Vector3(way, 0, 0);
                        eye.Position = new Vector3(way + 1.3f, 0.8f, 2.6f);
                        eye.LookAt(new Vector3(way, 0.62f, 0));
                        for (int n = 0; n < 2; n++)
                            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        studio.GetTexture().GetImage().SavePng($"{checkFolder}/ghost_{name}{taken++:00}.png");
                    }
                }
            one.Free();
        }
        studio.Free();
    }

    private void FinishCheck(bool arrived)
    {
        arrived &= lockHolds && hintFollows && (doorsOpened > 0 || Argument("poses") != null);
        checkTimes.Sort();
        double Slower(double share) => checkTimes.Count == 0 ? 0 : checkTimes[(int)((checkTimes.Count - 1) * share)];
        GD.Print($"CHECK {(arrived ? "ok" : "FAILED")}: all fine={arrived}, {time:0} s, "
               + $"{1000 / checkTimes.DefaultIfEmpty(1000).Average():0} FPS (slowest 1 %: {Slower(0.99):0.0} ms, worst {Slower(1):0.0} ms) at {GetViewport().GetVisibleRect().Size} on {RenderingServer.GetVideoAdapterName()}, ghost met={ghostShot}, locked door holds={lockHolds}, doors unlocked={doorsOpened}, hint follows={hintFollows}, shown {hintsShown} times, keys={Enum.GetValues<KeyColor>().Count(game.HasKey)}, "
               + $"caught={caught}, at ({x:0.00}, {z:0.00}), blocked={wasBlocked}, way left={game.GetPathToGoal()?.Count}");
        GetTree().Quit(arrived ? 0 : 1);
    }
}
