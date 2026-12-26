using Godot;

namespace Labryothek;

/// <summary>
/// The archivist's diary: pages that lie in the bookcases of the mazes, one for each maze. They are found in their order, so the story makes
/// sense from the first maze on, and stay with the player for good.
/// </summary>
public static class Diary
{
    public static readonly string[] Pages =
    {
        "First winter. They gave me the keys, a lamp and forty thousand books. “Keep them in order, Ansgar”, they said. I have never been so happy.",
        "I counted the shelves this morning and again in the evening. There was one more. Nobody has bought a shelf.",
        "Tilda is my new apprentice. She mends the bindings and hears a mouse three rooms away. She says the corridors sound different every day.",
        "Behind the last shelf I found a book of gold. It has no title. Its pages are empty until you look away.",
        "I read all night. The book tells whatever one wishes to know, and it asks for ink. Mine ran out. It did not seem to mind.",
        "My arms are black up to the elbows and will not wash clean. There is so much to copy. If only I had two more hands.",
        "I have two more hands.",
        "Tilda looked into the book without asking me. Now she sees nothing any more. She stands in the dark and listens, and she knows each of my steps.",
        "The light hurts. I keep my small hands over my eyes and find my way without them. I only look when somebody comes for the book.",
        "The house moves its shelves so that nobody finds the way out with it. Or so that nobody finds the way in. I forgot which of them I asked for.",
        "People with torches come. I only want to tell them not to read it. But I have no voice left that does not frighten them.",
        "If you can read this, take the book away from here. Then Tilda and I may close up at last. Put out the light when you go. Ansgar"
    };

    /// <summary>
    /// How many were found.
    /// </summary>
    public static int Found(Options options) => int.TryParse(options.Text("story", "pages"), out int found) ? Math.Clamp(found, 0, Pages.Length) : 0;

    /// <returns>Which page it was, from 0.</returns>
    public static int Find(Options options)
    {
        int found = Found(options);
        if (found < Pages.Length)
            options.SetText("story", "pages", $"{found + 1}");
        return Math.Min(found, Pages.Length - 1);
    }
}

public partial class Menu
{
    private int shownPage;

    /// <param name="page">From 0.</param>
    /// <param name="found">In the maze just now: the way back leads there.</param>
    public void OpenDiary(int page, bool found = false)
    {
        shownPage = page;
        if (found)
            root = Page.Diary;
        Open(Page.Diary);
    }

    private void ShowDiary()
    {
        int found = Diary.Found(options);
        var lines = Sheet();
        InkOn(lines, Languages.Say("Page {0} of {1}", shownPage + 1, Diary.Pages.Length), 24, "8a6a3c");
        into = lines;
        Gap(10);
        var text = InkOn(lines, Diary.Pages[shownPage], 32, "2a1a10");
        (text.AutowrapMode, text.CustomMinimumSize, text.VerticalAlignment) = (TextServer.AutowrapMode.WordSmart, new Vector2(680, 300), VerticalAlignment.Center);
        into = column;
        Gap(12);
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 20);
        column.AddChild(buttons);
        into = buttons;
        if (root == Page.Diary)
            Button("Continue", () => Continue?.Invoke());
        else
        {
            Button("Previous page", () => OpenDiary(shownPage - 1)).Disabled = shownPage == 0;
            Button("Next page", () => OpenDiary(shownPage + 1)).Disabled = shownPage >= found - 1;
            Button("Back", Back);
        }
        foreach (var button in buttons.GetChildren().OfType<Button>())
            button.CustomMinimumSize = new Vector2(300, 62);
        into = column;
    }
}

public partial class Main
{
    private const float PageReach = 0.95f;
    private static StandardMaterial3D? pageLook;

    private Node3D? diaryPage; // the one that lies in this maze

    /// <summary>
    /// One page for each generated maze, until all are found.
    /// </summary>
    private void LayPage()
    {
        diaryPage = null;
        if (code == null || Diary.Found(options) >= Diary.Pages.Length)
            return;
        var page = new Node3D();
        page.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(0.15f, 0.2f) }, MaterialOverride = pageLook ??= PageLook(), Position = new Vector3(0, 0.1f, 0.02f), Rotation = new Vector3(-0.3f, 0, 0.06f) });
        var glint = new MeshInstance3D { Name = "Glint", Mesh = new QuadMesh { Size = Vector2.One * 0.36f }, MaterialOverride = Glint, Position = new Vector3(0, 0.12f, 0.06f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        page.AddChild(glint);
        glint.SetInstanceShaderParameter("own", 0.9f);
        // Away from the way in and from what else lies there
        var free = maze.Nooks.Where(n => locks.Keys.All(k => k.Front.DistanceTo(n.Front) > 0.3f) && lighters.All(l => FrontOf(l).DistanceTo(n.Front) > 0.3f) && !ForRiddle(n)).ToList();
        if (free.Count == 0)
        {
            page.Free();
            return;
        }
        var start = new Vector3(x, FloorAt(x, z), z);
        var nook = Enumerable.Range(0, 3).Select(_ => free[lighterPlaces.Next(free.Count)]).MaxBy(n => n.Front.DistanceTo(start))!;
        level.AddChild(page);
        page.Transform = new Transform3D(nook.Turn, nook.Place);
        fronts[page] = nook.Front;
        diaryPage = page;
    }

    /// <summary>
    /// Old paper with lines of ink.
    /// </summary>
    private static StandardMaterial3D PageLook()
    {
        var image = Image.CreateEmpty(48, 64, false, Image.Format.Rgb8);
        var random = new Random(5);
        for (int row = 0; row < 64; row++)
        {
            int end = 30 + random.Next(13);
            for (int column = 0; column < 48; column++)
            {
                bool ink = row is > 6 and < 56 && row % 5 < 2 && column > 5 && column < end && random.Next(100) < 78;
                image.SetPixel(column, row, (ink ? new Color("4a3420") : new Color("d9c08c")).Darkened((float)random.NextDouble() * 0.12f));
            }
        }
        return new StandardMaterial3D { AlbedoTexture = ImageTexture.CreateFromImage(image), Roughness = 0.95f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
    }

    private Node3D? PageNear() => !game.PlayerHidden && diaryPage is { } page && AtHand(page.Position, FrontOf(page), PageReach) ? page : null;

    private void TakePage(Node3D page)
    {
        page.QueueFree();
        diaryPage = null;
        effects.Vary("book_slide");
        OpenMenu(Menu.Page.Pause); // stops the game
        menu.OpenDiary(Diary.Find(options), found: true);
    }
}
