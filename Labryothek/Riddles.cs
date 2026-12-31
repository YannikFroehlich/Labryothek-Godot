using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The riddle of a maze (<see cref="Riddle"/>): three books with a sign on their backs, a note that tells their order, and a bookcase that gives way.
/// Also the golden book that has to be carried home in the last chapter of the story.
/// </summary>
public partial class Main
{
    private const float BookReach = 0.95f, BookOut = 0.075f, SinkSeconds = 2.4f;

    private readonly Dictionary<Sign, Node3D> signBooks = new();
    private readonly List<Node3D?> riddleThings = new(); // books and note: where they lie no bookcase moves to
    private Node3D? note, secretShelf;
    private Node3D? wayHome; // the light over the start, once the book is carried

    private static bool Same(Spot a, Vector3 b) => new Vector2((float)a.X, (float)a.Z).DistanceTo(new(b.X, b.Z)) < 0.3f;

    /// <summary>
    /// Nothing else lies there.
    /// </summary>
    private bool ForRiddle(MazeMesh.Nook nook) => plan?.Riddle is { } riddle && riddle.Books.Select(b => b.Nook).Append(riddle.Note).Any(n => Same(n.Front, nook.Front));

    private void LayRiddle()
    {
        signBooks.Clear();
        riddleThings.Clear();
        (note, secretShelf, wayHome) = (null, null, null);
        if (plan?.Riddle is not { } riddle)
            return;
        MazeMesh.Nook At(Nook nook) => maze.Nooks.MinBy(n => new Vector2(n.Front.X - (float)nook.Front.X, n.Front.Z - (float)nook.Front.Z).Length())!;
        void Put(Node3D thing, Nook where)
        {
            var nook = At(where);
            level.AddChild(thing);
            thing.Transform = new Transform3D(nook.Turn, nook.Place);
            fronts[thing] = nook.Front;
            riddleThings.Add(thing);
        }
        foreach (var (nook, sign) in riddle.Books)
        {
            var book = signBooks[sign] = SignBook(sign);
            Put(book, nook);
            if (!riddle.IsOut(sign))
                continue;
            book.Position += book.Basis.Z * BookOut; // pulled before the maze was left
            Shine(book, true);
        }
        note = new Node3D();
        note.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.15f, 0.2f) }, MaterialOverride = pageLook ??= PageLook(), Position = new Vector3(0, 0.1f, 0.02f), Rotation = new Vector3(-0.3f, 0, -0.08f) });
        note.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One * 0.09f }, MaterialOverride = SignLook(Sign.Star, 0.4f), Position = new Vector3(0, 0.1f, 0.035f), Rotation = new Vector3(-0.3f, 0, -0.08f) });
        Put(note, riddle.Note);
        level.AddChild(secretShelf = maze.Block());
        StandShelf(secretShelf, riddle.Bookcase);
        secretShelf.Visible = plan.Secret != null;
    }

    private static readonly Dictionary<Sign, ImageTexture> signs = new();

    /// <summary>
    /// A golden sign on nothing.
    /// </summary>
    public static ImageTexture SignPicture(Sign sign)
    {
        if (signs.TryGetValue(sign, out var known))
            return known;
        const int size = 96;
        var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        for (int row = 0; row < size; row++)
            for (int column = 0; column < size; column++)
            {
                var at = new Vector2(column + 0.5f, row + 0.5f) / size * 2 - Vector2.One;
                float far = at.Length(), turn = Mathf.Atan2(at.X, -at.Y);
                float Rays(int count, float inner, float outer) => far - Mathf.Lerp(outer, inner, Mathf.Abs(Mathf.PosMod(turn / Mathf.Tau * count + 0.5f, 1) - 0.5f) * 2);
                float edge = sign switch // negative inside
                {
                    Sign.Sun => Mathf.Min(far - 0.42f, Mathf.Max(Rays(12, 0.4f, 0.95f), 0.52f - far)),
                    Sign.Moon => Mathf.Max(far - 0.85f, 0.72f - (at - new Vector2(0.38f, -0.12f)).Length()),
                    _ => Rays(5, 0.36f, 0.95f)
                };
                image.SetPixel(column, row, new Color(1, 0.8f, 0.36f, Mathf.Clamp(0.5f - edge * size / 2, 0, 1)));
            }
        image.GenerateMipmaps();
        return signs[sign] = ImageTexture.CreateFromImage(image);
    }

    private static StandardMaterial3D SignLook(Sign sign, float shines) => new()
    {
        TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear, // it has to be known with coarse textures, too
        AlbedoTexture = SignPicture(sign), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Metallic = 0.4f, Roughness = 0.4f,
        EmissionEnabled = true, EmissionTexture = SignPicture(sign), EmissionEnergyMultiplier = shines
    };

    private static Node3D SignBook(Sign sign)
    {
        var book = new Node3D();
        var leather = new StandardMaterial3D { AlbedoColor = new Color(sign switch { Sign.Sun => "6b1f16", Sign.Moon => "1c2c52", _ => "23422b" }), Roughness = 0.55f };
        var gold = new StandardMaterial3D { AlbedoColor = new Color("b08a3c"), Metallic = 0.8f, Roughness = 0.4f };
        void Box(Material look, Vector3 size, Vector3 at) => book.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = look }, Position = at });
        Box(leather, new(0.13f, 0.27f, 0.17f), new(0, 0.135f, 0));
        foreach (float high in new[] { 0.035f, 0.235f })
            Box(gold, new(0.133f, 0.008f, 0.173f), new(0, high, 0));
        book.AddChild(new MeshInstance3D { Name = "Sign", Mesh = new QuadMesh { Size = Vector2.One * 0.115f }, MaterialOverride = SignLook(sign, 0.35f), Position = new Vector3(0, 0.135f, 0.087f) });
        return book;
    }

    private static void Shine(Node3D book, bool isOut) => ((StandardMaterial3D)book.GetNode<MeshInstance3D>("Sign").MaterialOverride).EmissionEnergyMultiplier = isOut ? 2.2f : 0.35f;

    private Sign? BookNear() => game.PlayerHidden || plan?.Riddle is not { Solved: false } riddle ? null
        : riddle.Books.Where(b => !riddle.IsOut(b.Sign) && signBooks.TryGetValue(b.Sign, out var book) && AtHand(book.Position, FrontOf(book), BookReach)).Select(b => (Sign?)b.Sign).FirstOrDefault();

    private bool NoteNear() => !game.PlayerHidden && plan?.Riddle is { Solved: false } && note != null && AtHand(note.Position, FrontOf(note), BookReach);

    private bool SecretAhead()
    {
        if (plan?.Secret is not { } secret || game.PlayerHidden)
            return false;
        foreach (float far in new[] { 0.5f, 0.8f, 1.1f })
            if (secret.Distance(new(x + Mathf.Sin(yaw) * far, z - Mathf.Cos(yaw) * far)) < 0.05)
                return true;
        return false;
    }

    private void ReadNote()
    {
        effects.Vary("book_slide");
        OpenMenu(Menu.Page.Pause); // stops the game
        menu.OpenNote(plan!.Riddle!.Books.Select(b => b.Sign).ToArray());
    }

    private void PullBook(Sign sign)
    {
        if (Together)
            Rpc(MethodName.BookPulled, (int)sign);
        BookGives(sign, x, z);
    }

    private void BookGives(Sign sign, float atX, float atZ)
    {
        var riddle = plan!.Riddle!;
        bool right = riddle.Pull(sign);
        effects.Vary("book_slide");
        foreach (var (other, book) in signBooks)
        {
            bool isOut = riddle.IsOut(other);
            var tween = book.CreateTween();
            var home = maze.Nooks.MinBy(n => n.Front.DistanceTo(FrontOf(book)))!;
            tween.TweenProperty(book, "position", home.Place + home.Turn.Z * (isOut || other == sign ? BookOut : 0), 0.35).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            if (!isOut) // it was the wrong one: back it goes
                tween.TweenProperty(book, "position", home.Place, 0.3).SetDelay(0.15);
            Shine(book, isOut);
        }
        if (!right)
        {
            GetTree().CreateTimer(0.5).Timeout += () => effects.Vary("book_fall", 3);
            Noise(atX, atZ, Ghost.DoorNoise);
            notice.Show("The books slide back", "That was not their order", no: true);
        }
        else if (riddle.Solved)
            OpenSecretWay();
        else
            notice.Show(Languages.Say("{0} of {1} books", riddle.Pulled, riddle.Books.Count), "Something clicks behind the wall");
        planWay.Clear(); // it leads somewhere else now
        if (hintWay != null)
            ShowHint(true);
    }

    /// <summary>
    /// The bookcase sinks into the floor.
    /// </summary>
    private void OpenSecretWay()
    {
        run = run with { Riddle = true };
        notice.Show("A secret way opens", "Somewhere a bookcase sinks into the floor");
        var (shelf, opened) = (secretShelf!, plan!);
        rumbling.Position = shelf.Position + Vector3.Up;
        rumbling.MaxDistance = 60; // one has to hear where
        rumbling.Play("shelf_move");
        shake = Math.Max(shake, 0.5f);
        Rumble(0.4f, 1.5f);
        var tween = shelf.CreateTween();
        tween.TweenProperty(shelf, "position:y", shelf.Position.Y - Cell.LevelHeight, SinkSeconds).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(() =>
        {
            shelf.Visible = false;
            rumbling.MaxDistance = 16;
            opened.OpenSecret();
            if (plan != opened)
                return;
            planWay.Clear();
            ShowHint(hintWay != null);
        }));
    }

    // ---- The golden book on its way home ----

    private bool carries; // it is the player who has it, not the partner

    /// <param name="partner">They have it and must get out with it; the other one can only help them.</param>
    private void TakeBook(bool partner = false)
    {
        carries = !partner;
        plan!.Homewards = true;
        goal.Found();
        goal.Taken = true;
        effects.Play("key_found");
        if (partner)
            notice.Show("Your partner has the golden book", "Keep the ghosts away until it is back at the door", Picture("tool_target"), KeyLight(KeyColor.Gold));
        else
        {
            notice.Show("You have the golden book", "Carry it back to where you came in", Picture("tool_target"), KeyLight(KeyColor.Gold));
            Noise(x, z, 100); // both of them know
            if (Together)
                Rpc(MethodName.BookTaken);
        }
        wayHome ??= HomeLight();
        wayHome.Visible = true;
        planWay.Clear();
        ShowHint(false);
        nextShift = 5;
    }

    /// <summary>
    /// The ghost takes it back to its place.
    /// </summary>
    private void LoseBook(bool partner = false)
    {
        if (plan?.Homewards != true || carries == partner)
            return;
        if (Together && !partner)
            Rpc(MethodName.BookLost);
        plan.Homewards = goal.Taken = wayHome!.Visible = false;
        planWay.Clear();
        ShowHint(false);
        notice.Show("The golden book is gone", "It lies in its old place again", no: true);
    }

    private Node3D HomeLight()
    {
        var light = new Node3D { Position = new Vector3((float)plan!.Start.X, FloorAt((float)plan.Start.X, (float)plan.Start.Z), (float)plan.Start.Z) };
        light.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = Vector2.One * 1.2f, Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://rune_circle.gdshader") } }, Position = new Vector3(0, 0.02f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        light.AddChild(new OmniLight3D { LightColor = new Color(0.75f, 0.85f, 1), OmniRange = 5, LightEnergy = 1.2f, Position = new Vector3(0, 1.5f, 0) });
        level.AddChild(light);
        return light;
    }
}
