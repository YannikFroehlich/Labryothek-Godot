using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// Two players in one maze, in the same network or over the internet (Online.cs). The one who opens the game (the host) chooses the maze, leads the ghosts and moves the shelves; everybody walks for themself
/// and tells the other one what they do. Both make the maze from its code, so only that is sent.
/// </summary>
public partial class Main
{
    public const int Port = 24817;
    private const float TellEvery = 1 / 20f;
    private const string Speaks = "3"; // another number whenever two versions would not understand each other

    private long partnerId;    // 0 = plays alone
    private bool partnerReady; // stands in the same maze
    private bool ready;        // so does the player, and has read what the chapter tells
    private bool guest;
    private bool told;         // what happens now was done by the partner: do not tell them
    private float tellIn;
    private readonly Partner partner = new();

    private bool Together => partnerId != 0;
    private bool Guest => Together && guest;
    private bool PartnerPlays => Together && partnerReady;

    /// <summary>
    /// The other player, as far as is known.
    /// </summary>
    private sealed class Partner
    {
        public Vector3 At, Shown;
        public float Yaw, Crouch, Walk, Stride;
        public bool Sneaks, Runs, Dark, Hidden, Inside, Watches; // Inside = in a wardrobe or on the way there, Watches = sees Balthasar
        public PlayerFigure? Figure;
        public readonly OmniLight3D Light = new() { LightColor = new Color(1, 0.8f, 0.55f), OmniRange = 7, OmniAttenuation = 0.9f, LightEnergy = 1 };
    }

    private void CreateTogether()
    {
        AddChild(signMark);
        Multiplayer.PeerConnected += id =>
        {
            partnerId = id;
            if (!guest)
                BeginTogether();
        };
        Multiplayer.PeerDisconnected += _ => PartnerLeft();
        Multiplayer.ServerDisconnected += () =>
        {
            if (Together || Multiplayer.MultiplayerPeer is not OnlinePeer { Problem: var problem })
                PartnerLeft();
            else // nobody had come yet
            {
                Disconnect();
                menu.Waiting(problem);
            }
        };
        Multiplayer.ConnectionFailed += () =>
        {
            string problem = Multiplayer.MultiplayerPeer is OnlinePeer online ? online.Problem : "Nobody answers at this address";
            Disconnect();
            menu.Waiting(problem);
        };
        void Call(string? code)
        {
            Disconnect();
            var peer = new OnlinePeer(code);
            peer.Opened += its => menu.Waiting("Waiting for your partner …", its, online: true);
            guest = code != null;
            menu.Waiting("Connecting …");
            Multiplayer.MultiplayerPeer = peer;
        }
        menu.HostOnline += () => Call(null);
        menu.Host += () =>
        {
            Disconnect();
            var peer = new ENetMultiplayerPeer();
            if (peer.CreateServer(Port, 1) != Error.Ok)
            {
                menu.Waiting("The game could not be opened. Is it already open?");
                return;
            }
            Multiplayer.MultiplayerPeer = peer;
            guest = false;
            menu.Waiting("Waiting for your partner …", Addresses());
        };
        menu.Join += address =>
        {
            if (OnlinePeer.CodeIn(address) is { } code)
            {
                Call(code);
                return;
            }
            Disconnect();
            var peer = new ENetMultiplayerPeer();
            if (address == "" || peer.CreateClient(address, Port) != Error.Ok)
            {
                menu.Waiting("Nobody answers at this address");
                return;
            }
            Multiplayer.MultiplayerPeer = peer;
            guest = true;
            menu.Waiting("Connecting …");
        };
        menu.LeaveTogether += Disconnect;
    }

    /// <summary>
    /// The addresses of this PC in its own network, for the partner to type.
    /// </summary>
    private static string Addresses() => string.Join("   ", IP.GetLocalAddresses().Where(a => System.Net.IPAddress.TryParse(a, out var ip) && ip.GetAddressBytes() is { Length: 4 } b && b[0] is not (127 or 169)).Distinct().Take(3));

    private void Disconnect()
    {
        (partnerId, partnerReady, guest) = (0, false, false);
        menu.Shared = null;
        menu.Together = menu.Guest = false;
        options.Told = menu.Story?.Ghosts;
        if (partner.Figure != null)
            partner.Figure.Visible = partner.Light.Visible = false;
        minimap.Mate = null;
        signLeft = 0;
        AnimateSign(0);
        if (Multiplayer.MultiplayerPeer is { } peer and (ENetMultiplayerPeer or OnlinePeer))
        {
            peer.Close();
            Multiplayer.MultiplayerPeer = null;
        }
    }

    private void PartnerLeft()
    {
        if (!Together)
            return;
        bool wasGuest = guest, waiting = menu.Visible && menu.Current == Menu.Page.Together;
        Disconnect();
        if (wonTime < 0)
            LoseBook(partner: true);
        if (waiting)
            menu.Waiting("Your partner has left");
        else
            notice.Show("Your partner has left", "You go on alone");
        if (wasGuest) // the ghosts were only shown here; now they live
            foreach (var ghost in Ghosts)
                ghost.Reset();
        if (menu.Visible && menu.Current == Menu.Page.Victory)
            menu.Refresh();
    }

    // ---- The maze ----

    /// <summary>
    /// The host makes a new maze for both.
    /// </summary>
    private void BeginTogether()
    {
        if (!Together || guest || Loading)
            return;
        int chapter = menu.SharedChapter;
        var code = chapter >= 0 ? Story.Chapters[chapter].Code : checkFolder != null ? new MapCode(false, (int)options["difficulty"], int.Parse(Argument("seed") ?? "1239")) : MapCode.New(options["own"] == 2, (int)options["difficulty"], new Random(), (Realm)options["realm"]);
        int ghosts = chapter >= 0 ? (int)Story.Chapters[chapter].Ghosts : (int)options["ghost"];
        Rpc(MethodName.Begin, $"{Speaks} {chapter} {code}", ghosts, options["shift"] > 0);
        EnterTogether(code, (Haunting)ghosts, chapter);
    }

    private void EnterTogether(MapCode code, Haunting ghosts, int chapter)
    {
        partnerReady = ready = false;
        menu.Tell(chapter);
        (menu.Shared, menu.Together, menu.Guest, options.Told) = (code, true, guest, ghosts);
        Load(() =>
        {
            Play();
            partner.At = partner.Shown = new Vector3(x, FloorAt(x, z), z);
            if (chapter < 0)
                TellReady();
            else // both read first, and nobody is caught meanwhile
            {
                OpenMenu(Menu.Page.Pause);
                menu.OpenChapter(chapter);
            }
        });
    }

    private void TellReady()
    {
        if (!Together || ready)
            return;
        ready = true;
        Rpc(MethodName.MazeReady);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Begin(string text, int ghosts, bool _)
    {
        if (!Guest)
            return;
        // An older game only sent the code; and it does not take this for one, so it says the same
        if (text.Split(' ') is not [Speaks, var number, var letters] || !int.TryParse(number, out int chapter) || chapter < -1 || chapter >= Story.Chapters.Length || MapCode.Read(letters, out string _) is not { } code
            || chapter >= 0 && code != Story.Chapters[chapter].Code || !Enum.IsDefined((Haunting)ghosts))
        {
            Disconnect();
            menu.Waiting("Your partner has another version of the game");
            return;
        }
        making = null; // whatever is being made: this one counts
        looks = 0;
        EnterTogether(code, (Haunting)ghosts, chapter);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void MazeReady() => partnerReady = Together;

    // ---- What the players do ----

    /// <summary>
    /// Every frame while two play: tells where the player is, and moves the figure of the other one.
    /// </summary>
    private void AnimateTogether(float dt)
    {
        if (!PartnerPlays)
            return;
        AnimateSign(dt);
        tellIn -= dt;
        if (tellIn <= 0)
        {
            tellIn = TellEvery;
            bool hidden = game.PlayerHidden || hideTime >= 0;
            int state = (sneaking ? 1 : 0) | (sprinting ? 2 : 0) | (fuel <= 0 ? 4 : 0) | (game.PlayerHidden ? 8 : 0) | (hidden ? 16 : 0) | (Watching ? 32 : 0);
            Rpc(MethodName.Here, x, z, yaw, crouch, bob, stepPhase, state);
            if (!guest && game.Ghost != null)
                Rpc(MethodName.GhostsAre, Ghosts.SelectMany(g => new[] { (float)g.X, (float)g.Z, (float)g.Facing, (float)(int)g.Mood, (float)g.Wound }).ToArray());
        }
        var one = partner;
        if (one.Figure == null)
        {
            AddChild(one.Figure = new PlayerFigure { FirstPerson = false });
            AddChild(one.Light);
        }
        one.Shown = one.Shown.DistanceTo(one.At) > 2 ? one.At : one.Shown.Lerp(one.At, 1 - Mathf.Exp(-12 * dt));
        one.Shown.Y = FloorAt(one.Shown.X, one.Shown.Z);
        var figure = one.Figure;
        (figure.Position, figure.Rotation) = (one.Shown, new Vector3(0, Mathf.LerpAngle(figure.Rotation.Y, -one.Yaw, 1 - Mathf.Exp(-12 * dt)), 0));
        figure.Animate(dt, null, one.Crouch, 0, one.Stride, one.Walk, one.Runs, Vector2.Down);
        float burns = one.Dark ? 0 : 0.95f + 0.15f * unrest.GetNoise1D(time * 3 + 500);
        figure.Burn(burns, one.Dark ? 0 : 1, dt);
        one.Light.Position = figure.Transform * figure.Torch.Fire;
        one.Light.LightEnergy = burns;
        figure.Visible = !one.Inside;
        one.Light.Visible = !one.Inside && !one.Dark;
        minimap.Mate = new Vector2(one.Shown.X, one.Shown.Z);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void Here(float atX, float atZ, float turned, float down, float walks, float stride, int state)
    {
        if (!PartnerPlays || new[] { atX, atZ, turned, down, walks, stride }.Any(v => !float.IsFinite(v) || Mathf.Abs(v) > 1e6f) || plan == null)
            return;
        atX = Mathf.Clamp(atX, 0, (float)plan.Wide);
        atZ = Mathf.Clamp(atZ, 0, (float)plan.Deep);
        partner.At = new Vector3(atX, FloorAt(atX, atZ), atZ);
        (partner.Yaw, partner.Crouch, partner.Walk, partner.Stride) = (turned, Mathf.Clamp(down, 0, 1), Mathf.Clamp(walks, 0, 1), stride);
        (partner.Sneaks, partner.Runs, partner.Dark, partner.Hidden, partner.Inside, partner.Watches) = ((state & 1) > 0, (state & 2) > 0, (state & 4) > 0, (state & 8) > 0, (state & 16) > 0, (state & 32) > 0);
    }

    private bool PartnerNear(Block block)
    {
        if (!PartnerPlays)
            return false;
        Spot at = new(partner.At.X, partner.At.Z);
        return (block.At - at).Length < ShiftNear || plan!.Clear(at, block.At + block.Way * 0.65) || plan.Clear(at, block.At - block.Way * 0.65);
    }

    // ---- What happens in the maze ----

    /// <summary>
    /// Does something the partner has done, without telling them.
    /// </summary>
    private void AsTold(Action action)
    {
        if (!Together || plan == null || Loading)
            return;
        told = true;
        action();
        told = false;
    }

    private void TellKey(KeyColor color)
    {
        if (Together && !told)
            Rpc(MethodName.KeyTaken, (int)color);
    }

    private void TellDoor(Block? door)
    {
        if (Together && !told && door != null)
            Rpc(MethodName.DoorUnlocked, plan!.Doors.IndexOf(door));
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void KeyTaken(int color) => AsTold(() =>
    {
        if (Enum.IsDefined((KeyColor)color) && !game.HasKey((KeyColor)color))
            game.TakeKey((KeyColor)color);
    });

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void DoorUnlocked(int door) => AsTold(() =>
    {
        if (door >= 0 && door < plan!.Doors.Count)
            locks.OpenAtOnce(plan.Doors[door], partner.At);
    });

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void BookPulled(int sign) => AsTold(() =>
    {
        if (Enum.IsDefined((Sign)sign) && plan!.Riddle is { Solved: false })
            BookGives((Sign)sign, partner.At.X, partner.At.Z);
    });

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ShelfMoved(int from, int to) => AsTold(() =>
    {
        if (guest && plan!.Shelves.ContainsKey(from) && to >= 0 && to < plan.Corridors.Count)
            MoveShelf(from, to);
    });

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void PartnerWon() => AsTold(() =>
    {
        if (wonTime >= 0)
            return;
        locks.Stop();
        DropLighter();
        (hideTime, dip, crawl, taking, caughtTime) = (-1, 0, 0, -1, -1);
        game.LeaveHiding();
        if (menu.Visible)
            Play();
        partnerWon = true;
        notice.Show(plan!.Homewards ? "The golden book is out of the house" : "Your partner has the golden book", "You have won together", Picture("tool_target"), KeyLight(KeyColor.Gold));
        Finish();
    });

    /// <summary>
    /// In the last chapter. If both take it at the same moment, it is the host who has it.
    /// </summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void BookTaken() => AsTold(() =>
    {
        if (menu.Story is { Escape: true } && (guest || !plan!.Homewards))
            TakeBook(partner: true);
    });

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void BookLost() => AsTold(() => LoseBook(partner: true));

    private bool partnerWon; // far away: there is no book to look at

    // ---- The ghosts ----

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void GhostsAre(float[] data)
    {
        if (!Guest || Loading || data.Any(v => !float.IsFinite(v)))
            return;
        foreach (var (ghost, i) in Ghosts.Select((g, i) => (g, i * 5)).ToList())
            if (i + 4 < data.Length && Enum.IsDefined((GhostMood)(int)data[i + 3]))
                ghost.Mirror(data[i], data[i + 1], data[i + 2], (GhostMood)(int)data[i + 3], Mathf.Clamp(data[i + 4], 0, 1));
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void HearNoise(float atX, float atZ, double reach)
    {
        if (Together && !guest && !Loading && float.IsFinite(atX) && float.IsFinite(atZ) && double.IsFinite(reach))
            foreach (var ghost in Ghosts)
                ghost.Hear(atX, atZ, Math.Clamp(reach, 0, 100));
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void CaughtYou(bool byTheSecond)
    {
        if (Guest && !Loading && caughtTime < 0 && wonTime < 0 && (byTheSecond ? secondFigure : figure) is { } its)
            Catch(its);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ResetGhosts()
    {
        if (!Together || guest || Loading)
            return;
        dreadDark = 0.5f; // the last place heard of may be the one where they were caught
        WarnAgain();
        foreach (var ghost in Ghosts)
            ghost.Reset();
        if (plan != null)
            partner.At = new Vector3((float)plan.Start.X, 0, (float)plan.Start.Z);
    }
}

public partial class Menu
{
    public event Action? Host, HostOnline, LeaveTogether;
    public event Action<string>? Join;

    /// <summary>
    /// The maze two players are in; null = plays alone.
    /// </summary>
    public MapCode? Shared { get; set; }
    public bool Together { get; set; }

    /// <summary>
    /// Plays in the game of somebody else, who chooses the mazes.
    /// </summary>
    public bool Guest { get; set; }

    /// <summary>
    /// The chapter of the story the two will play, from 0; -1 = a maze of their choice.
    /// </summary>
    public int SharedChapter { get; set; } = -1;

    private string waitingFor = "", waitingAt = "";
    private bool waitingOnline;

    /// <summary>
    /// Says on the page for two players how it goes.
    /// </summary>
    /// <param name="where">What the partner has to type: the code of the room, or the addresses in the same network.</param>
    public void Waiting(string what, string where = "", bool online = false)
    {
        (waitingFor, waitingAt, waitingOnline) = (what, where, online);
        Visible = true;
        Open(Page.Together);
    }

    private void ShowTogether()
    {
        Text("Together", 64, Wheat);
        Text("Two players look for the golden book in the same maze", 26, Frame);
        Gap(12);
        Text("One of you opens the game", 34, Wheat);
        bool tale = SharedChapter >= 0;
        const int towers = 4, story = 5;
        Choice("Mazes", new[] { "Library", "Cellar", "Attic", "Observatory", "Tower", "Story" }, tale ? story : options["own"] == 2 ? towers : (int)options["realm"], picked =>
        {
            SharedChapter = picked == story ? Math.Min(Told, Core.Story.Chapters.Length - 1) : -1;
            if (picked < story)
                options["own"] = picked == towers ? 2 : 0;
            bool other = false;
            if (picked < towers)
            {
                options["realm"] = picked;
                other = MoveIn();
            }
            if (tale == (picked == story) && !other)
                return;
            Open(Page.Together); // there are other rows now
            column.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.ToggleMode && b.ButtonPressed).GrabFocus();
        });
        if (tale)
            Cycle("Story", Enumerable.Range(0, Math.Min(Told + 1, Core.Story.Chapters.Length)).Select(i => $"{i + 1}   {Tr(Core.Story.Chapters[i].Title)}").ToArray(), SharedChapter, i => SharedChapter = i);
        else
        {
            Choice("Difficulty", "difficulty", Levels);
            Choice("Ghost", "ghost", Hauntings);
        }
        Pair(410, ("Open over the internet", () => HostOnline?.Invoke()), ("Open in this network", () => Host?.Invoke()));
        Gap(12);
        Text("The other one joins", 34, Wheat);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        column.AddChild(row);
        var field = new LineEdit { Name = "address", MaxLength = 60, PlaceholderText = "ABC-DEF / 192.168.…", Text = options.Text("together", "address") ?? "", CustomMinimumSize = new Vector2(420, 62), ContextMenuEnabled = false, AutoTranslateMode = AutoTranslateModeEnum.Disabled };
        row.AddChild(field);
        into = row;
        void Enter()
        {
            if (OnlinePeer.CodeIn(field.Text) == null) // a code is good only once
                options.SetText("together", "address", field.Text.Trim());
            Join?.Invoke(field.Text.Trim());
        }
        field.TextSubmitted += _ => Enter();
        Button("Join", Enter).CustomMinimumSize = new Vector2(200, 62);
        Button("Back", () =>
        {
            (waitingFor, waitingAt) = ("", "");
            LeaveTogether?.Invoke();
            Open(Page.Main);
        }).CustomMinimumSize = new Vector2(200, 62);
        into = column;
        Gap(4);
        if (!Controls.Touching) // there the button is seen
            Text(Languages.Say("In the maze {0} shows your partner a place, or a ghost you look at", Controls.Name(options, "sign", Controls.UsingPad)), 20, Frame);
        Text(waitingFor, 30, Gold);
        if (waitingAt != "")
        {
            Text(waitingAt, 34, Wheat).AutoTranslateMode = AutoTranslateModeEnum.Disabled;
            Text(waitingOnline ? "Your partner types this code" : Languages.Say("Your partner types one of these addresses. Over the internet port {0} (UDP) has to be open.", Main.Port), 20, Frame);
        }
    }
}
