using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Labryothek.Core
{
    /// <summary>
    /// What a mod says about itself in its mod.json. The list on the server says the same about every mod, and what is in its ZIP.
    /// </summary>
    public sealed record ModInfo
    {
        /// <summary>
        /// The form of mods this game knows: 2 may have an interface. A mod for a later game says a higher number.
        /// </summary>
        public const int Known = 2;

        public int Format { get; init; }
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        public int Version { get; init; }
        public string Author { get; init; } = "";
        public Dictionary<string, string> Text { get; init; } = new(); // what it is, by language

        // Only in the list
        public string[]? Kinds { get; init; }
        public int Mazes { get; init; }
        public long Size { get; init; }
        public string? Sha256 { get; init; }
        public string? Preview { get; init; }

        [JsonIgnore] public string File => $"{Id}-{Version}.zip";

        private static readonly JsonSerializerOptions Look = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip,
            WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private sealed record Index(List<ModInfo?>? Mods);

        /// <exception cref="InvalidDataException">The message says what is wrong.</exception>
        public static ModInfo Read(byte[] file)
        {
            var info = Parse<ModInfo>(file) ?? throw new InvalidDataException("mod.json is empty");
            return info.Problem() is { Length: > 0 } problem ? throw new InvalidDataException(problem) : info;
        }

        /// <summary>
        /// The mods of the list this game can use.
        /// </summary>
        /// <exception cref="InvalidDataException">It is no such list.</exception>
        public static List<ModInfo> ReadList(byte[] file) =>
            (Parse<Index>(file)?.Mods ?? throw new InvalidDataException("no list")).Where(m => m != null && m.Problem() == "" && m.Size > 0 && m.Sha256 is { Length: 64 } && Regex.IsMatch(m.Preview ?? "", @"^[a-z0-9-]+\.(png|jpg)\z")).ToList()!;

        public static byte[] WriteList(IEnumerable<ModInfo> mods) => JsonSerializer.SerializeToUtf8Bytes(new Index(mods.OrderBy(m => m.Id, StringComparer.Ordinal).ToList<ModInfo?>()), Look);

        private static T? Parse<T>(byte[] file)
        {
            try
            {
                return JsonSerializer.Deserialize<T>(Encoding.UTF8.GetString(file).TrimStart('\uFEFF'), Look);
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"no valid JSON: {e.Message}");
            }
        }

        private string Problem()
        {
            static bool Short(string? text, int most) => !string.IsNullOrWhiteSpace(text) && text.Length <= most && !text.Any(char.IsControl);
            return Format < 1 ? "\"format\" has to be 1, or 2 for an interface"
                : Format > Known ? "it needs a newer version of the game"
                : !Regex.IsMatch(Id ?? "", @"^[a-z0-9][a-z0-9-]{4,39}\z") ? "\"id\" has to be 5 to 40 small letters, digits or hyphens" // so short names Windows keeps for itself (con, aux) are none
                : !Short(Name, 40) ? "\"name\" has to be 1 to 40 letters"
                : Version is < 1 or > 9999 ? "\"version\" has to be a number from 1 to 9999"
                : !Short(Author, 40) ? "\"author\" has to be 1 to 40 letters"
                : Text is not { Count: > 0 } || Text.Any(t => !Regex.IsMatch(t.Key, @"^[a-z]{2}(_[A-Z]{2})?\z") || !Short(t.Value, 300)) ? "\"text\" needs a language like \"en\" with up to 300 letters"
                : "";
        }

        /// <summary>
        /// What it is, in this language or else in English.
        /// </summary>
        public string Says(string language) => new[] { language, language[..2], "en" }.Select(l => Text.GetValueOrDefault(l)).FirstOrDefault(t => t != null) ?? Text.Values.First();
    }

    /// <summary>
    /// Something other people made for the game: a ZIP, or a folder as long as it is being made. It has a mod.json, a picture of itself (preview.png or preview.jpg),
    /// mazes of the level builder, and files that take the place of the game's own because they have the same names. None of it is ever run, and nothing is unpacked where it wants to be.
    /// </summary>
    public sealed class Mod
    {
        public const long MostPacked = 100_000_000;
        private const int MostFiles = 300, MostPixels = 2048, MostSeconds = 180, MostModelImages = 24;

        // Pictures may be of another type than the game's, so they are known without it
        private static readonly Regex Pictures = new(@"\.(png|jpg|jpeg|webp)\z"),
            Mine = new(@"^(Sounds/[a-z0-9_]+\.(wav|ogg)|Figures/[a-z0-9_]+\.glb|Looks/\w+\.glb|Interface/(interface\.json|letters\.ttf)|(Looks|Pictures|Interface)/\w+)\z"),
            Maze = new(@"^Mazes/[\w][\w .,'()&+-]{0,60}\.json\z"),
            Notes = new(@"^(README|LICENSE)[\w-]*(\.(txt|md))?\z", RegexOptions.IgnoreCase),
            Litter = new(@"(^|/)(\.[^/.][^/]*|__MACOSX|Thumbs\.db|desktop\.ini)(/|\z)"); // what macOS and Windows leave everywhere

        // What the game takes without having such a file itself
        private static readonly string[] Additions = { "Interface/letters.ttf", "Interface/pointer", "Interface/button", "Interface/button_hover", "Interface/button_pressed" };

        /// <summary>
        /// The ZIP or the folder.
        /// </summary>
        public string Place { get; }
        public ModInfo Info { get; }

        private readonly Dictionary<string, string> files = new(); // by the name the game knows, as they are called in there
        private readonly List<string> strange = new();

        public List<string> Mazes => files.Keys.Where(f => Maze.IsMatch(f)).Order(StringComparer.CurrentCultureIgnoreCase).ToList();

        /// <summary>
        /// Whether it changes how the game sounds or looks: that needs a new start.
        /// </summary>
        public bool Changes => files.Keys.Any(f => Mine.IsMatch(f));

        public string[] Kinds => new[] { ("mazes", "Mazes"), ("interface", "Interface"), ("sound", "Sounds"), ("look", "Looks|Pictures|Figures") }.Where(k => files.Keys.Any(f => Regex.IsMatch(f, $"^({k.Item2})/"))).Select(k => k.Item1).ToArray();

        /// <exception cref="InvalidDataException">It is no mod. The message says why.</exception>
        /// <exception cref="IOException">It cannot be read.</exception>
        public Mod(string place)
        {
            Place = place;
            List<string> all;
            if (Directory.Exists(place))
                all = Directory.EnumerateFiles(place, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(place, f)).Take(10 * MostFiles).ToList();
            else if (new FileInfo(place).Length > MostPacked)
                throw new InvalidDataException($"it is larger than {MostPacked / 1_000_000} MB");
            else
                try
                {
                    using var zip = ZipFile.OpenRead(place);
                    all = zip.Entries.Select(e => e.FullName).ToList();
                }
                catch (InvalidDataException)
                {
                    throw new InvalidDataException("it is not a ZIP file, or it is damaged");
                }
            var known = all.Select(f => (Entry: f, Name: f.Replace('\\', '/'))).Where(f => !f.Name.EndsWith('/') && !Litter.IsMatch(f.Name)).ToList();
            // Many pack the folder instead of what is in it
            string top = known.Select(f => f.Name).Where(n => Regex.IsMatch(n, @"^([^/]+/)?mod\.json\z")).MinBy(n => n.Length)?[..^8] ?? throw new InvalidDataException("there is no mod.json in it");
            if (known.Count > MostFiles)
                throw new InvalidDataException($"there are more than {MostFiles} files in it");
            foreach (var (entry, name) in known)
            {
                string mine = name.StartsWith(top) ? name[top.Length..] : name, key = Key(mine);
                if (mine is not ("mod.json" or "preview.png" or "preview.jpg") && !Maze.IsMatch(mine) && !Notes.IsMatch(mine) && !(Mine.IsMatch(key) && Path.HasExtension(mine)))
                    strange.Add(mine);
                else if (!files.TryAdd(key, entry))
                    throw new InvalidDataException($"{key} is in it twice");
            }
            Info = ModInfo.Read(Read("mod.json")!);
        }

        private static string Key(string name) => Pictures.Replace(name, "");

        /// <returns>Null if it has no such file.</returns>
        /// <exception cref="InvalidDataException">The ZIP is damaged, or the file too large.</exception>
        public byte[]? Read(string name)
        {
            if (!files.TryGetValue(Key(name), out string? entry))
                return null;
            // Opened anew each time: so it can be read from several threads, and replaced while the game runs
            using var zip = Directory.Exists(Place) ? null : ZipFile.OpenRead(Place);
            using var from = zip == null ? File.OpenRead(Path.Combine(Place, entry)) : (zip.GetEntry(entry) ?? throw new InvalidDataException($"{entry} is gone")).Open();
            int most = Path.GetExtension(name) switch { ".glb" => 40, ".wav" or ".ogg" => 24, ".json" => 2, _ => Mine.IsMatch(Key(name)) ? 16 : 1 } * 1_000_000;
            var content = new MemoryStream();
            var part = new byte[81920];
            for (int count; (count = from.Read(part)) > 0; content.Write(part, 0, count))
                if (content.Length + count > most) // what a ZIP says about its sizes may be a lie
                    throw new InvalidDataException($"larger than {most / 1_000_000} MB");
            return content.ToArray();
        }

        /// <summary>
        /// Looks into every file.
        /// </summary>
        /// <param name="game">A file of the game: null if it has none of that name, empty if it cannot be read as it was.</param>
        /// <param name="unused">What the game has no use for.</param>
        /// <returns>What is wrong with it. The game takes only a mod without anything.</returns>
        public List<string> Check(Func<string, byte[]?> game, out List<string> unused)
        {
            var wrong = new List<string>();
            unused = strange.ToList();
            if (!files.ContainsKey("preview"))
                wrong.Add("there is no preview.png or preview.jpg in it");
            if (Kinds.Length == 0)
                wrong.Add("there is nothing in it for the game");
            if (Kinds.Contains("interface") && Info.Format < 2)
                wrong.Add("\"format\" has to be 2: older versions of the game know no interfaces");
            foreach (var (key, entry) in files.Where(f => f.Key != "mod.json").OrderBy(f => f.Key, StringComparer.Ordinal))
                try
                {
                    var its = Path.GetExtension(key) != "" || key == "preview" ? game(key) : game(key + ".png") ?? game(key + ".webp");
                    if (Mine.IsMatch(key) && its == null && !Additions.Contains(key))
                        unused.Add(entry);
                    else if (Read(key) is { } file && !Notes.IsMatch(key))
                        Look(key, file, its ?? Array.Empty<byte>());
                }
                catch (Exception e) // whatever somebody else's file does to those who read it
                {
                    wrong.Add($"{entry}: {(e is InvalidDataException ? "" : "it is damaged: ")}{e.Message}");
                }
            return wrong;
        }

        /// <param name="its">The file of the game it takes the place of; empty = unknown.</param>
        private static void Look(string key, byte[] file, byte[] its)
        {
            if (Maze.IsMatch(key))
            {
                string problem = Draft.Read(Encoding.UTF8.GetString(file)) is not { } draft ? "it is not a maze of the Level Builder" : draft.Problem();
                if (problem != "")
                    throw new InvalidDataException(problem);
            }
            else if (key.EndsWith(".wav"))
                Wave(file);
            else if (key.EndsWith(".ogg"))
            {
                if (!file.AsSpan().StartsWith("OggS"u8) || file.AsSpan(0, Math.Min(file.Length, 64)).IndexOf("\u0001vorbis"u8) < 0)
                    throw new InvalidDataException("it is not an Ogg Vorbis file");
            }
            else if (key.EndsWith(".glb"))
                Model(file, its);
            else if (key.EndsWith(".ttf"))
                Letters(file);
            else if (key == InterfaceFile.Name)
                InterfaceFile.Check(file, its);
            else
            {
                var (wide, high) = SizeOf(file);
                if (key.StartsWith("Looks/") && wide != high)
                    throw new InvalidDataException($"surfaces are square, this one is {wide} x {high}");
                if (key == "Interface/pointer" && (wide != high || wide is < 16 or > 128))
                    throw new InvalidDataException($"the pointer has to be square, from 16 x 16 to 128 x 128, this one is {wide} x {high}");
                if (key.StartsWith("Interface/") && Math.Min(wide, high) is < 8 or > 512)
                    throw new InvalidDataException($"a button has to be from 8 x 8 to 512 x 512, this one is {wide} x {high}");
                if (key.StartsWith("Pictures/") && its.Length > 0 && SizeOf(its) is var own && Math.Abs((double)wide * own.High / high / own.Wide - 1) > 0.01)
                    throw new InvalidDataException($"it needs the proportions of {own.Wide} x {own.High}, this one is {wide} x {high}");
            }
        }

        /// <summary>
        /// The size of a PNG, JPEG or WebP picture, without unpacking it: a small file can become a huge picture.
        /// </summary>
        /// <exception cref="InvalidDataException">It is none of them, or too large.</exception>
        public static (int Wide, int High) SizeOf(byte[] file)
        {
            var (wide, high) = (0, 0);
            var at = file.AsSpan();
            int Big(int from) => file[from] << 8 | file[from + 1];
            try
            {
                if (at.StartsWith(new byte[] { 0x89, 0x50, 0x4e, 0x47 }))
                    (wide, high) = (BinaryPrimitives.ReadInt32BigEndian(at[16..]), BinaryPrimitives.ReadInt32BigEndian(at[20..]));
                else if (at.StartsWith(new byte[] { 0xff, 0xd8 }))
                {
                    int part = 2;
                    while (file[part] == 0xff && !(file[part + 1] is >= 0xc0 and <= 0xcf and not 0xc4 and not 0xc8 and not 0xcc)) // up to the one that tells the size
                        part += file[part + 1] is 0xff ? 1 : 2 + Big(part + 2);
                    if (file[part] == 0xff)
                        (wide, high) = (Big(part + 7), Big(part + 5));
                }
                else if (at.StartsWith("RIFF"u8) && at[8..].StartsWith("WEBPVP8"u8))
                    (wide, high) = file[15] switch
                    {
                        (byte)'X' => (1 + (file[24] | file[25] << 8 | file[26] << 16), 1 + (file[27] | file[28] << 8 | file[29] << 16)),
                        (byte)'L' => BinaryPrimitives.ReadInt32LittleEndian(at[21..]) is var both ? ((both & 0x3fff) + 1, (both >> 14 & 0x3fff) + 1) : default,
                        _ => ((file[26] | file[27] << 8) & 0x3fff, (file[28] | file[29] << 8) & 0x3fff)
                    };
            }
            catch (Exception e) when (e is IndexOutOfRangeException or ArgumentOutOfRangeException)
            {
                throw new InvalidDataException("the picture is cut off");
            }
            return wide < 1 || high < 1 ? throw new InvalidDataException("it is not a PNG, JPEG or WebP picture")
                : Math.Max(wide, high) > MostPixels ? throw new InvalidDataException($"it is {wide} x {high}, up to {MostPixels} x {MostPixels} are possible") : (wide, high);
        }

        private static void Wave(byte[] file)
        {
            bool Is(int at, ReadOnlySpan<byte> name) => file.AsSpan(at).StartsWith(name);
            if (file.Length < 12 || !Is(0, "RIFF"u8) || !Is(8, "WAVE"u8))
                throw new InvalidDataException("it is not a WAV file");
            double bytes = 0;
            for (long at = 12; at + 8 <= file.Length;)
            {
                long size = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan((int)at + 4));
                if (Is((int)at, "fmt "u8) && at + 24 <= file.Length)
                {
                    int Two(int from) => BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan((int)at + from));
                    int rate = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan((int)at + 12));
                    if (!((Two(8), Two(22)) is (1, 8 or 16 or 24 or 32) or (3, 32)) || Two(10) is not (1 or 2) || rate is < 8000 or > 96000)
                        throw new InvalidDataException("save it as 16 bit PCM, with one or two channels and up to 96000 Hz");
                    bytes = (double)rate * Two(10) * Two(22) / 8;
                }
                else if (Is((int)at, "data"u8))
                {
                    if (bytes == 0)
                        break;
                    if (size == 0 || at + 8 + size > file.Length)
                        throw new InvalidDataException("the sound is cut off");
                    if (size / bytes > MostSeconds)
                        throw new InvalidDataException($"it is longer than {MostSeconds} seconds");
                    return;
                }
                at += 8 + size + size % 2;
            }
            throw new InvalidDataException("there is no sound in it");
        }

        /// <summary>
        /// Only plain TrueType: every other kind of font is one more thing that has to be read without a mistake.
        /// </summary>
        private static void Letters(byte[] file)
        {
            uint Number(int at) => BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at));
            if (file.Length < 12 || Number(0) != 0x00010000)
                throw new InvalidDataException("it is not a TrueType font (TTF)");
            var parts = new HashSet<string>();
            for (int i = 0; i < Number(4) >> 16; i++)
            {
                parts.Add(Encoding.ASCII.GetString(file, 12 + 16 * i, 4));
                if ((long)Number(20 + 16 * i) + Number(24 + 16 * i) > file.Length)
                    throw new InvalidDataException("the font is cut off");
            }
            if (new[] { "cmap", "glyf", "head", "hhea", "hmtx", "loca", "maxp" }.Except(parts).Any() || parts.Overlaps(new[] { "fvar", "gvar", "CBDT", "COLR", "SVG ", "sbix" }))
                throw new InvalidDataException("the game takes only plain TrueType fonts, neither variable nor coloured ones");
        }

        /// <summary>
        /// The game looks for bones, moves and pieces by their names. Without one of them it could not go on.
        /// </summary>
        private static void Model(byte[] file, byte[] its)
        {
            var (model, images) = Opened(file);
            if (images.Count > MostModelImages)
                throw new InvalidDataException($"there are more than {MostModelImages} pictures in it");
            foreach (var image in images)
                SizeOf(image);
            static IEnumerable<JsonElement> All(JsonElement of, string kind) => of.TryGetProperty(kind, out var all) && all.ValueKind == JsonValueKind.Array ? all.EnumerateArray() : Enumerable.Empty<JsonElement>();
            static string Name(JsonElement one) => one.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "";
            if (!All(model, "meshes").Any())
                throw new InvalidDataException("there is no shape in it");
            if (All(model, "meshes").SelectMany(m => All(m, "primitives")).Any(p => !p.TryGetProperty("material", out _)))
                throw new InvalidDataException("a part of it has no material");
            if (its.Length == 0)
                return;
            var own = Opened(its).Model;
            static HashSet<string> Bones(JsonElement of)
            {
                var nodes = All(of, "nodes").Select(Name).ToList();
                return All(of, "skins").SelectMany(s => All(s, "joints")).Select(j => nodes[j.GetInt32()]).ToHashSet();
            }
            void Needs(string what, IEnumerable<string> names, IEnumerable<string> there)
            {
                if (names.Except(there).ToList() is { Count: > 0 } missing)
                    throw new InvalidDataException($"{what} named {string.Join(", ", missing.Take(8))}");
            }
            Needs("it has no bones", Bones(own), Bones(model));
            Needs("it has no moves", All(own, "animations").Select(Name), All(model, "animations").Select(Name));
            Needs("it has no pieces", All(own, "nodes").Where(n => n.TryGetProperty("mesh", out _)).Select(Name), All(model, "nodes").Where(n => n.TryGetProperty("mesh", out _)).Select(Name));
            if (Bones(own).Count == 0) // furniture gets the surfaces of the game by the names of its materials
                Needs("the game has no materials", All(model, "materials").Select(Name), All(own, "materials").Select(Name));
        }

        private static (JsonElement Model, List<byte[]> Images) Opened(byte[] file)
        {
            uint Number(int at) => BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));
            if (file.Length < 28 || Number(0) != 0x46546c67 || Number(4) != 2 || Number(16) != 0x4e4f534a || Number(12) > file.Length - 28)
                throw new InvalidDataException("it is not a GLB file (glTF 2.0)");
            int binary = 28 + (int)Number(12);
            var model = JsonDocument.Parse(file.AsMemory(20, (int)Number(12))).RootElement;
            if (new[] { "buffers", "images" }.Any(kind => model.TryGetProperty(kind, out var all) && all.EnumerateArray().Any(one => one.TryGetProperty("uri", out _))))
                throw new InvalidDataException("everything has to be inside of the GLB file");
            if (model.TryGetProperty("extensionsRequired", out var needed) && needed.EnumerateArray().Any(n => n.GetString()!.Contains("compression")))
                throw new InvalidDataException("the game cannot read it with compression");
            var images = new List<byte[]>();
            if (model.TryGetProperty("images", out var pictures))
                foreach (var picture in pictures.EnumerateArray())
                {
                    var view = model.GetProperty("bufferViews")[picture.GetProperty("bufferView").GetInt32()];
                    int from = binary + (view.TryGetProperty("byteOffset", out var offset) ? offset.GetInt32() : 0);
                    images.Add(file.AsSpan(from, view.GetProperty("byteLength").GetInt32()).ToArray());
                }
            return (model, images);
        }

        /// <summary>
        /// Writes a ZIP of it with nothing but what the game may use, and the notes: they may name those whose work is in it.
        /// </summary>
        public void Pack(string to)
        {
            using var zip = ZipFile.Open(to, ZipArchiveMode.Create);
            foreach (var (key, entry) in files)
                using (var into = zip.CreateEntry(key + (key.Contains('.') ? "" : Path.GetExtension(entry)), CompressionLevel.SmallestSize).Open())
                    into.Write(Read(key));
        }

        /// <summary>
        /// What the list says about it.
        /// </summary>
        /// <param name="preview">Its picture, and the name it has beside the list.</param>
        public ModInfo Listed(out byte[] preview)
        {
            preview = Read("preview")!;
            using var zip = File.OpenRead(Place);
            return Info with
            {
                Kinds = Kinds, Mazes = Mazes.Count, Size = zip.Length, Sha256 = Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant(),
                Preview = $"{Info.Id}-{Info.Version}{(files["preview"].EndsWith(".png") ? ".png" : ".jpg")}"
            };
        }
    }
}
