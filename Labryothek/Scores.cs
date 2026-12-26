using System.Globalization;
using System.Text;
using System.Text.Json;
using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The list of the daily maze. Nothing is asked or sent before the player opens the list, and no time without a name the player typed in.
/// </summary>
public partial class Menu
{
    /// <summary>
    /// Where the list is, like "https://labryothek.yfserver.de"; empty: no list, and the times stay on this computer. The checks bring their own.
    /// </summary>
    public static string ScoreServer { get; set; } = "";

    private Label? placed; // on the page of the victory

    public string ScoreName => options.Text("scores", "name") ?? "";

    /// <summary>
    /// Asks the server; without an answer it is null.
    /// </summary>
    private void Ask(string path, string? send, Action<JsonElement?> then)
    {
        var request = new HttpRequest { Timeout = 8, BodySizeLimit = 65536 };
        AddChild(request);
        void Done(JsonElement? answer)
        {
            request.QueueFree();
            then(answer);
        }
        request.RequestCompleted += (result, status, _, body) =>
        {
            JsonElement? answer = null;
            try
            {
                if (result == (long)HttpRequest.Result.Success && status == 200)
                    answer = JsonDocument.Parse(body).RootElement;
            }
            catch (JsonException)
            {
            }
            Done(answer);
        };
        var asked = request.Request(ScoreServer + path, new[] { "User-Agent: Labryothek", "Content-Type: application/json" }, send == null ? Godot.HttpClient.Method.Get : Godot.HttpClient.Method.Post, send ?? "");
        if (asked != Error.Ok)
            Done(null);
    }

    /// <summary>
    /// A daily maze is won: sends the time, if the player wants to be on the list.
    /// </summary>
    public void SendScore(DateOnly day, int difficulty, Haunting ghosts, double seconds)
    {
        if (ScoreServer == "" || ScoreName == "")
            return;
        if (options.Text("scores", "player") is not { Length: >= 16 } player)
            options.SetText("scores", "player", player = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)));
        var run = new { version = MapCode.Version, day = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), difficulty, ghost = (int)ghosts, player, name = ScoreName, seconds = Math.Round(seconds, 2) };
        Ask("/scores", JsonSerializer.Serialize(run), answer =>
        {
            if (IsInstanceValid(placed) && placed!.IsInsideTree())
                placed.Text = answer is { ValueKind: JsonValueKind.Object } a && a.TryGetProperty("place", out var place) && place.TryGetInt32(out int number) ? Languages.Say("Place {0} on today's list", number) : "The list cannot be reached";
        });
    }

    private void ShowScores()
    {
        Text("Today's best", 64, Wheat);
        Text("Everybody gets the same mazes today, and new ones tomorrow", 22, Frame);
        Gap(6);
        Choice("Difficulty", "difficulty", Levels, () => Open(Page.Scores));
        Choice("Ghost", "ghost", new[] { "Asleep", "Awake", "Blind", "Nightmare" }, () => Open(Page.Scores));
        var list = new VBoxContainer { CustomMinimumSize = new Vector2(700, 380) };
        list.AddThemeConstantOverride("separation", 0);
        column.AddChild(list);
        into = list;
        var state = Text("One moment …", 26, Frame);
        into = column;
        string day = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Ask($"/scores?version={MapCode.Version}&day={day}&difficulty={(int)options["difficulty"]}&ghost={(int)options["ghost"]}", null, answer =>
        {
            if (!IsInstanceValid(list) || !list.IsInsideTree() || list.IsQueuedForDeletion())
                return; // another page by now
            if (answer is not { ValueKind: JsonValueKind.Array } best)
            {
                state.Text = "The list cannot be reached";
                return;
            }
            state.Text = best.GetArrayLength() == 0 ? "Nobody has found the book yet today" : "";
            state.Visible = state.Text != "";
            int place = 0;
            foreach (var one in best.EnumerateArray().Take(10))
            {
                if (one.ValueKind != JsonValueKind.Object || !one.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String || !one.TryGetProperty("seconds", out var seconds) || !seconds.TryGetDouble(out double time))
                    continue;
                var row = new HBoxContainer();
                list.AddChild(row);
                into = row;
                foreach (var (text, wide) in new[] { ($"{++place}", 60f), (name.GetString()![..Math.Min(20, name.GetString()!.Length)], 480f), (Time(time), 150f) })
                {
                    var label = Text(text, 26, place == 1 ? Gold : Wheat);
                    (label.AutoTranslateMode, label.CustomMinimumSize, label.ClipText) = (AutoTranslateModeEnum.Disabled, new Vector2(wide, 0), true);
                }
                into = column;
            }
        });
        Text("Your name on the list, seen by everybody. Without one your times stay on this computer.", 20, Frame);
        var field = new LineEdit { Name = "scorename", MaxLength = 20, PlaceholderText = "Name", Text = ScoreName, CustomMinimumSize = new Vector2(420, 56), ContextMenuEnabled = false };
        field.TextChanged += text => options.SetText("scores", "name", text.Trim());
        column.AddChild(field);
        Button("Back", Back);
    }
}
