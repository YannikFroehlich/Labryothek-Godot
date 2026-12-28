using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Labryothek.Core;

/// <summary>
/// The colours and shapes of the interface, by their names. The game has a file with all of them, a mod one with those it changes.
/// </summary>
public static class InterfaceFile
{
    public const string Name = "Interface/interface.json";

    // From where to where they make sense
    private static readonly Dictionary<string, (double Least, double Most)> Numbers = new()
    {
        ["corners"] = (0, 30), ["edge"] = (0, 8), ["slant"] = (-0.5, 0.5), ["slice"] = (0, 200), ["paper_ornaments"] = (0, 1), ["paper_grid"] = (0, 100), ["saturation"] = (0, 1), ["pixels"] = (1, 8), ["pointer_x"] = (0, 127), ["pointer_y"] = (0, 127)
    };

    /// <exception cref="InvalidDataException">It is no such file.</exception>
    public static Dictionary<string, JsonElement> Read(byte[] file)
    {
        try
        {
            var all = JsonDocument.Parse(Encoding.UTF8.GetString(file).TrimStart('\uFEFF'), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }).RootElement;
            if (all.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("it has to be names with their values, in { and }");
            var values = new Dictionary<string, JsonElement>();
            foreach (var one in all.EnumerateObject())
                values[one.Name] = one.Value;
            return values;
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"no valid JSON: {e.Message}");
        }
    }

    /// <param name="its">The file of the game: it has every name there is.</param>
    /// <exception cref="InvalidDataException">The message says what the game cannot use.</exception>
    public static void Check(byte[] file, byte[] its)
    {
        var known = Read(its);
        foreach (var (name, value) in Read(file))
        {
            string? text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            if (!known.ContainsKey(name))
                throw new InvalidDataException($"the game knows no \"{name}\"");
            if (Numbers.TryGetValue(name, out var range))
            {
                if (value.ValueKind != JsonValueKind.Number || !(value.GetDouble() >= range.Least && value.GetDouble() <= range.Most))
                    throw new InvalidDataException($"\"{name}\" has to be a number from {range.Least} to {range.Most}");
            }
            else if (name == "letters" ? !(text?.Length <= 200) : !Regex.IsMatch(text ?? "", @"^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?\z"))
                throw new InvalidDataException(name == "letters" ? "\"letters\" has to be names of fonts" : $"\"{name}\" has to be a colour like \"#f5deb3\"");
        }
    }
}
