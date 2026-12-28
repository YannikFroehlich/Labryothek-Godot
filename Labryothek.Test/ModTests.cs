using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Labryothek.Core;

namespace Labryothek.Test;

[TestClass]
public class ModTests
{
    private const string About = """{ "format": 1, "id": "a-test", "name": "Test", "version": 2, "author": "Me", "text": { "en": "One", "de": "Eins" } }""";
    private static readonly string Repository = Path.Combine(Path.GetDirectoryName(Here())!, "..");

    private static string Here([CallerFilePath] string here = "") => here;

    /// <summary>
    /// A file of the game, as the game itself would give it.
    /// </summary>
    private static byte[]? Game(string name) => Path.Combine(Repository, "Labryothek", name) is var file && File.Exists(file) ? File.ReadAllBytes(file) : null;

    private static byte[] Png(int wide, int high)
    {
        var file = new byte[33];
        new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 }.CopyTo(file, 0);
        (file[18], file[19], file[22], file[23]) = ((byte)(wide >> 8), (byte)wide, (byte)(high >> 8), (byte)high);
        return file;
    }

    private static string Maze()
    {
        var draft = new Draft { Start = 0, Goal = 1 };
        draft.Nodes.AddRange(new[] { new DraftNode { X = 6, Z = 6 }, new DraftNode { X = 20, Z = 20 } });
        draft.AddWay(0, 1);
        return draft.ToJson();
    }

    private static T With<T>(Func<Mod, T> use, string about, params (string Name, object Content)[] files)
    {
        string zip = Path.GetTempFileName();
        try
        {
            using (var made = new ZipArchive(File.Create(zip), ZipArchiveMode.Create))
                foreach (var (name, content) in files.Prepend(("mod.json", about)))
                    using (var to = made.CreateEntry(name).Open())
                        to.Write(content as byte[] ?? Encoding.UTF8.GetBytes((string)content));
            return use(new Mod(zip));
        }
        finally
        {
            File.Delete(zip);
        }
    }

    /// <summary>
    /// What is wrong with a mod of these files, and what is not used.
    /// </summary>
    private static string Wrong(params (string, object)[] files) => WrongIn(About, files);

    private static string WrongIn(string about, params (string, object)[] files) => With(mod => string.Join("|", mod.Check(Game, out var unused).Concat(unused.Select(u => $"unused {u}"))), about, files.Append(("preview.png", Png(640, 360))).ToArray());

    [TestMethod]
    public void AModOfEveryKindIsTaken()
    {
        byte[] step = Game("Sounds/step_walk1.wav")!, song = Game("Sounds/menu_music.ogg")!, torch = Game("Figures/fackel.glb")!;
        Assert.AreEqual("", Wrong(("Mazes/Größe & Glück.json", Maze()), ("Sounds/step_walk1.wav", step), ("Sounds/menu_music.ogg", song), ("Figures/fackel.glb", torch), ("Looks/stone_tiles_02_color.png", Png(1024, 1024)),
            ("Pictures/gemaelde.webp", Game("Looks/calm_wood_color.webp")!.Length > 0 ? Png(1024, 768) : ""), ("README.txt", "Hello"), ("__MACOSX/._mod.json", "x"), ("Sounds/.DS_Store", "x")));
        With(mod =>
        {
            Assert.AreEqual("mazes,sound,look", string.Join(",", mod.Kinds));
            Assert.AreEqual("Mazes/b.json", mod.Mazes.Single());
            CollectionAssert.AreEqual(step, mod.Read("Sounds/step_walk1.wav"));
            Assert.AreEqual(33, mod.Read("Looks/stone_tiles_02_color.webp")!.Length, "a PNG in place of a WebP");
            Assert.IsNull(mod.Read("languages.json"), "nothing but what a mod may change");
            Assert.IsNull(mod.Read("Pictures/godot.svg"));
            Assert.AreEqual(("Eins", "One", "One"), (mod.Info.Says("de"), mod.Info.Says("en"), mod.Info.Says("zh_CN")));
            return 0;
        }, About, ("Mazes/b.json", Maze()), ("Sounds/step_walk1.wav", step), ("Looks/stone_tiles_02_color.png", Png(8, 8)), ("languages.json", "{}"), ("Pictures/godot.svg", "<svg/>"));
    }

    [TestMethod]
    public void AModMayBeAFolderOrHaveItsFolderInTheZip()
    {
        Assert.AreEqual(2, With(mod => mod.Mazes.Count, About, ("Mazes/a.json", Maze()), ("Mazes\\b.json", Maze())));
        string folder = Directory.CreateTempSubdirectory().FullName, zip = folder + ".zip";
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "mine", "Mazes"));
            File.WriteAllText(Path.Combine(folder, "mine", "mod.json"), "\uFEFF" + About, Encoding.UTF8);
            File.WriteAllText(Path.Combine(folder, "mine", "Mazes", "a.json"), Maze());
            File.WriteAllBytes(Path.Combine(folder, "mine", "preview.png"), Png(640, 360));
            ZipFile.CreateFromDirectory(folder, zip);
            foreach (string place in new[] { Path.Combine(folder, "mine"), zip })
            {
                var mod = new Mod(place);
                Assert.AreEqual("", string.Join("|", mod.Check(Game, out _)));
                Assert.AreEqual(Maze(), Encoding.UTF8.GetString(mod.Read("Mazes/a.json")!));
            }
            File.WriteAllText(Path.Combine(folder, "mine", "README.txt"), "Rain by somebody, CC BY 4.0");
            File.WriteAllText(Path.Combine(folder, "mine", "README.exe"), "MZ");
            File.Delete(zip);
            new Mod(Path.Combine(folder, "mine")).Pack(zip);
            using (var packed = ZipFile.OpenRead(zip))
                Assert.AreEqual("Mazes/a.json|README.txt|mod.json|preview.png", string.Join("|", packed.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal)), "names of others stay in it, nothing else does");
            var listed = new Mod(zip).Listed(out byte[] preview);
            Assert.AreEqual(("a-test-2.zip", "a-test-2.png", 1, 33), (listed.File, listed.Preview, listed.Mazes, preview.Length));
            var read = ModInfo.ReadList(ModInfo.WriteList(new[] { listed, listed with { Id = "later", Format = ModInfo.Known + 1 }, listed with { Id = "outside", Preview = "../x.png" } })).Single();
            Assert.AreEqual((listed.Sha256, listed.Size, "Eins"), (read.Sha256, read.Size, read.Says("de")));
        }
        finally
        {
            Directory.Delete(folder, true);
            File.Delete(zip);
        }
    }

    [TestMethod]
    public void WhatIsNoModIsRefused()
    {
        foreach (string about in new[] { "", "[]", "null", "{", "{}", About.Replace("a-test", "../x"), About.Replace("a-test", "con"), About.Replace("a-test", "a-test\\n"), About.Replace(": 2", ": 0"), About.Replace(": 1", ": 3"), About.Replace("\"Me\"", "null"),
                     About.Replace("\"Test\"", "\"\""), About.Replace("\"en\"", "\"English\""), About.Replace("One", new string('x', 301)), About.Replace("{ \"en\": \"One\", \"de\": \"Eins\" }", "null") })
            Assert.ThrowsException<InvalidDataException>(() => With(mod => 0, about), about);
        Assert.ThrowsException<InvalidDataException>(() => With(mod => 0, About, ("Looks/stone_tiles_02_color.png", "a"), ("Looks/stone_tiles_02_color.webp", "b")), "twice");
        Assert.ThrowsException<InvalidDataException>(() => With(mod => 0, About, Enumerable.Range(0, 300).Select(i => ($"Mazes/{i}.json", (object)"")).ToArray()), "too many");
        string text = Path.GetTempFileName();
        File.WriteAllText(text, "no ZIP");
        Assert.ThrowsException<InvalidDataException>(() => new Mod(text));
        File.Delete(text);
        foreach (string list in new[] { "", "{}", "[]", "{\"mods\":3}" })
            Assert.ThrowsException<InvalidDataException>(() => ModInfo.ReadList(Encoding.UTF8.GetBytes(list)), list);
        Assert.AreEqual(0, ModInfo.ReadList("{\"mods\":[null,{}]}"u8.ToArray()).Count);
    }

    [TestMethod]
    public void ACheckFindsWhatTheGameCannotUse()
    {
        byte[] step = Game("Sounds/step_walk1.wav")!;
        byte[] Changed(int at, params byte[] to)
        {
            var file = step.ToArray();
            to.CopyTo(file, at);
            return file;
        }
        foreach (var (name, content, problem) in new (string, object, string)[]
                 {
                     ("Sounds/step_walk9.wav", step, "unused"), ("sounds/step_walk1.wav", step, "unused"), ("Sounds/step_walk1.mp3", step, "unused"), ("../Sounds/step_walk1.wav", step, "unused"), ("code.dll", "MZ", "unused"),
                     ("Sounds/step_walk1.wav", "no sound", "not a WAV"), ("Sounds/step_walk1.wav", Changed(20, 0x11), "16 bit"), ("Sounds/step_walk1.wav", Changed(40, 0xff, 0xff, 0xff, 0xff), "cut off"), ("Sounds/step_walk1.wav", step[..36], "no sound"),
                     ("Sounds/menu_music.ogg", step, "Ogg"), ("Mazes/a.json", "{}", "golden book|start"), ("Mazes/a.json", "x", "Level Builder"),
                     ("Looks/calm_wood_color.png", Png(8, 9), "square"), ("Looks/calm_wood_color.png", Png(4096, 4096), "possible"), ("Looks/calm_wood_color.png", "x", "not a PNG"), ("Looks/calm_wood_color.jpg", new byte[] { 0xff, 0xd8, 0xff }, "cut off"),
                     ("Pictures/gemaelde.png", Png(1000, 1000), "proportions"), ("Looks/marble_bust_01.glb", step, "GLB")
                 })
            Assert.IsTrue(problem.Split('|').Any(p => Wrong((name, content), ("Mazes/good.json", Maze())).Contains(p)), $"{name}, {problem}: {Wrong((name, content), ("Mazes/good.json", Maze()))}");
        StringAssert.Contains(With(mod => string.Join("|", mod.Check(Game, out _)), About, ("Mazes/a.json", Maze())), "preview");
        StringAssert.Contains(Wrong(), "nothing in it");
        // Unpacked it is larger than it may be
        Assert.IsTrue(Wrong(("Mazes/a.json", new string(' ', 2_000_001))).Contains("larger"));
    }

    [TestMethod]
    public void AnInterfaceIsLookedAt()
    {
        const string File = InterfaceFile.Name, Font = "Interface/letters.ttf";
        byte[] its = Game(File)!, font = System.IO.File.ReadAllBytes(Path.Combine(Repository, "Mods", "eight-bit", Font));
        InterfaceFile.Check(its, its); // the game keeps its own rules
        string about = About.Replace(": 1", ": 2");
        var good = new (string, object)[] { (File, "{ \"text\": \"#fff0f0\", \"panel\": \"#00000080\", \"corners\": 0, /* a note */ \"letters\": \"Arial, sans-serif\", }"), (Font, font), ("Interface/pointer.png", Png(32, 32)), ("Interface/button.png", Png(96, 48)) };
        Assert.AreEqual("", WrongIn(about, good));
        Assert.AreEqual("interface", With(mod => string.Join(",", mod.Kinds), about, good));
        StringAssert.Contains(Wrong(good), "\"format\" has to be 2");
        foreach (var (name, content, problem) in new (string, object, string)[]
                 {
                     (File, "{", "no valid JSON"), (File, "[]", "names with their values"), (File, "{\"txt\":\"#ffffff\"}", "knows no \"txt\""), (File, "{\"text\":\"red\"}", "has to be a colour"), (File, "{\"text\":3}", "has to be a colour"),
                     (File, "{\"corners\":99}", "from 0 to 30"), (File, "{\"corners\":\"1\"}", "from 0 to 30"), (File, "{\"letters\":[]}", "names of fonts"), ("Interface/pointer.png", Png(200, 200), "square"), ("Interface/pointer.png", Png(32, 16), "square"),
                     ("Interface/button_hover.png", Png(4, 4), "from 8 x 8"), (Font, "x", "TrueType"), (Font, font[..2000], "cut off"), (Font, Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(font).Replace("glyf", "CFF ")), "plain TrueType"),
                     ("Interface/letters.otf", font, "unused"), ("Interface/cursor.png", Png(32, 32), "unused")
                 })
            StringAssert.Contains(WrongIn(about, (name, content)), problem, $"{name}: {content}");
    }

    [TestMethod]
    public void AFigureNeedsItsBonesAndMoves()
    {
        byte[] Changed(string name, Action<JsonNode> change)
        {
            byte[] file = Game(name)!;
            int size = BitConverter.ToInt32(file, 12);
            var model = JsonNode.Parse(file.AsSpan(20, size))!;
            change(model);
            byte[] text = Encoding.UTF8.GetBytes(model.ToJsonString());
            text = text.Concat(Enumerable.Repeat((byte)' ', (4 - text.Length % 4) % 4)).ToArray();
            return file.Take(12).Concat(BitConverter.GetBytes(text.Length)).Concat(file.Skip(16).Take(4)).Concat(text).Concat(file.Skip(20 + size)).ToArray();
        }
        foreach (var (name, change, problem) in new (string, Action<JsonNode>, string)[]
                 {
                     ("Figures/geist.glb", _ => { }, ""), ("Figures/geist.glb", m => m["nodes"]!.AsArray().First(n => (string?)n!["name"] == "jaw")!["name"] = "chin", "it has no bones named jaw"),
                     ("Figures/geist.glb", m => m["animations"]![2]!["name"] = "Walk", "it has no moves named Schreiten"), ("Figures/spielfigur.glb", m => m["nodes"]!.AsArray().First(n => (string?)n!["name"] == "Kopf")!["name"] = "Head", "it has no pieces named Kopf"),
                     ("Figures/einrichtung.glb", m => m["materials"]![0]!["name"] = "gold", "the game has no materials named gold"), ("Figures/fackel.glb", m => m["images"]![0]!["uri"] = "file:///secret.png", "inside of the GLB"),
                     ("Figures/fackel.glb", m => m["extensionsRequired"] = new JsonArray("KHR_draco_mesh_compression"), "compression"), ("Figures/fackel.glb", m => m["skins"]![0]!["joints"]![0] = 99, "damaged"), ("Looks/marble_bust_01.glb", m => m["meshes"]![0]!["primitives"]![0]!.AsObject().Remove("material"), "no material")
                 })
            if (problem == "")
                Assert.AreEqual("", Wrong((name, Changed(name, change))));
            else
                StringAssert.Contains(Wrong((name, Changed(name, change))), problem);
    }

    [TestMethod]
    public void SizesOfThePicturesOfTheGame()
    {
        Assert.AreEqual((2048, 1536), Mod.SizeOf(Game("Pictures/gemaelde.png")!));
        Assert.AreEqual((1024, 1024), Mod.SizeOf(Game("Looks/calm_wood_color.webp")!));
        Assert.AreEqual((1920, 1080), Mod.SizeOf(Game("Pictures/laden_mond.webp")!));
        // A JPEG with a comment before its size
        Assert.AreEqual((300, 200), Mod.SizeOf(new byte[] { 0xff, 0xd8, 0xff, 0xfe, 0, 4, 1, 2, 0xff, 0xc0, 0, 17, 8, 0, 200, 1, 44, 3 }));
    }
}
