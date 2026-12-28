using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Labryothek.Core;

// Looks at mods as the game does, and puts them on its list if it is told where that is:
//   dotnet run --project Mods/Tool -- <folder or ZIP> ... [--to <folder or host:folder>]

static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;
string game = Path.Combine(Here(), "..", "..", "Labryothek");
var known = Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(game, f).Replace('\\', '/')); // names as they are written: Windows itself would not mind
int target = Array.IndexOf(args, "--to");
string? to = target >= 0 && target == args.Length - 2 ? args[^1] : null;
var places = target >= 0 ? args[..target] : args;
if (places.Length == 0 || target >= 0 && to == null)
    return Fail("dotnet run --project Mods/Tool -- <folder or ZIP> ... [--to <folder or host:folder>]");

var mods = new List<Mod>();
foreach (string place in places)
    try
    {
        var mod = new Mod(place);
        var wrong = mod.Check(name => known.TryGetValue(name, out string? file) ? File.ReadAllBytes(file) : null, out var unused).Concat(unused.Select(u => $"{u}: the game has no such file")).ToList();
        foreach (string maze in wrong.Count == 0 ? mod.Mazes : new())
            if (Draft.Read(Encoding.UTF8.GetString(mod.Read(maze)!))!.Build(out string problem) == null)
                wrong.Add($"{maze}: {problem}");
        Console.WriteLine($"{place}: {mod.Info.Name} {mod.Info.Version} ({string.Join(", ", mod.Kinds)}){string.Concat(wrong.Select(w => $"\n  {w}"))}");
        if (wrong.Count > 0)
            return 1;
        mods.Add(mod);
    }
    catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
    {
        return Fail($"{place}: {e.Message}");
    }
if (to == null)
    return 0;

bool far = Regex.IsMatch(to, @"^[\w.@-]{2,}:"); // not the C: of Windows
string work = Directory.CreateTempSubdirectory("labryothek-mods").FullName, index = Path.Combine(work, "index.json");
try
{
    string? there = far ? Run("ssh", to.Split(':')[0], $"ls {to.Split(':')[1]}") : Directory.Exists(to) ? string.Join('\n', Directory.GetFiles(to).Select(Path.GetFileName)) : null;
    if (there == null || there.Split('\n').Contains("index.json") && !Copy($"{to}/index.json", index)) // or a new list would take the place of the old one
        return Fail($"{to} cannot be read");
    var list = File.Exists(index) ? ModInfo.ReadList(File.ReadAllBytes(index)) : new();
    var files = new List<string>();
    foreach (var mod in mods)
    {
        if (list.FirstOrDefault(m => m.Id == mod.Info.Id) is { } old && old.Version >= mod.Info.Version)
            return Fail($"{mod.Info.Id}: version {old.Version} is on the list already, so \"version\" has to be higher");
        string zip = Path.Combine(work, mod.Info.File); // packed anew: only what was looked at
        mod.Pack(zip);
        var listed = new Mod(zip).Listed(out byte[] preview);
        File.WriteAllBytes(Path.Combine(work, listed.Preview!), preview);
        files.AddRange(new[] { zip, Path.Combine(work, listed.Preview!) });
        list.RemoveAll(m => m.Id == listed.Id);
        list.Add(listed);
    }
    File.WriteAllBytes(index, ModInfo.WriteList(list));
    foreach (string file in files.Append(index)) // the list last: it names only what is there
        if (!Copy(file, $"{to}/{Path.GetFileName(file)}"))
            return Fail($"{Path.GetFileName(file)} did not arrive");
    Console.WriteLine($"On the list: {string.Join(", ", list.Select(m => $"{m.Name} {m.Version}"))}");
    return 0;
}
finally
{
    Directory.Delete(work, true);
}

static int Fail(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

bool Copy(string from, string to)
{
    if (far)
        return Run("scp", "-q", from, to) != null;
    File.Copy(from, to, overwrite: true);
    return true;
}

// What it says; null = it did not work
static string? Run(string program, params string[] with)
{
    var start = new ProcessStartInfo(program) { RedirectStandardError = true, RedirectStandardOutput = true };
    foreach (string one in with)
        start.ArgumentList.Add(one);
    using var run = Process.Start(start)!;
    run.ErrorDataReceived += (_, line) => Console.Error.Write(line.Data is { } text ? text + "\n" : ""); // null: the end
    run.BeginErrorReadLine();
    string said = run.StandardOutput.ReadToEnd();
    run.WaitForExit();
    return run.ExitCode == 0 ? said.Replace("\r", "") : null;
}
