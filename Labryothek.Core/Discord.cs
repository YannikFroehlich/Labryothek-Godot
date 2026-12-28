using System.IO.Pipes;
using System.Text.Json;

namespace Labryothek.Core;

/// <summary>
/// Tells the Discord app on this computer what is being played, so friends see "Playing Labryothek". Discord takes the name
/// and the picture from the application with this id (discord.com/developers). Without Discord nothing happens.
/// </summary>
/// <remarks>Everything runs in the background: the game never waits for Discord. Nothing is sent over the network by the game itself.</remarks>
public sealed class Discord : IDisposable
{
    /// <summary>
    /// How it stands with Discord, the better the higher.
    /// </summary>
    public enum Standing
    {
        Missing, // no Discord on this computer
        Locked,  // it runs as administrator, and the game does not
        Refused, // it does not want to show the game: Refusal says why
        Shown
    }

    private readonly CancellationTokenSource end = new();
    private readonly long started = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private readonly string application;
    private readonly TimeSpan pause;
    private readonly Standing[] all = new Standing[10];
    private volatile string doing = "", refusal = "";

    /// <param name="pause">Between two looks at whether something changed or Discord was started; it takes 5 changes in 20 seconds.</param>
    public Discord(string application, string pipeName = "discord-ipc-", double pause = 5)
    {
        (this.application, this.pause) = (application, TimeSpan.FromSeconds(pause));
        for (int i = 0; i < all.Length; i++) // several can run side by side (stable, beta), and one that hangs may keep the first pipe: so all are told
        {
            int number = i;
            _ = Task.Run(() => Run(number, pipeName + number));
        }
    }

    /// <summary>
    /// The line below the name of the game.
    /// </summary>
    public string Doing { set => doing = value; }

    public Standing Now => all.Max();

    /// <summary>
    /// What Discord said when it <see cref="Standing.Refused"/>.
    /// </summary>
    public string Refusal => refusal;

    /// <summary>
    /// Closes the connection; Discord then takes the game away by itself.
    /// </summary>
    public void Dispose() => end.Cancel();

    private async Task Run(int number, string pipeName)
    {
        while (!end.IsCancellationRequested)
            try
            {
                try
                {
                    using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                    await pipe.ConnectAsync(0, end.Token); // there or not: it is asked again soon
                    await Tell(pipe, number);
                }
                catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException or JsonException)
                {
                    if (e is not EndOfStreamException) // it said something and hung up: that still counts
                        all[number] = e is UnauthorizedAccessException ? Standing.Locked : Standing.Missing;
                }
                await Task.Delay(pause, end.Token);
            }
            catch (OperationCanceledException) { }
    }

    private async Task Tell(Stream pipe, int number)
    {
        await Send(pipe, 0, new { v = 1, client_id = application });
        await Hear(pipe, number); // it is ready
        async Task Listen()
        {
            while (true)
                await Hear(pipe, number);
        }
        var gone = Listen(); // ends when Discord does
        for (string told = "\0"; !gone.IsCompleted; await Task.Delay(pause, end.Token))
        {
            string now = doing;
            if (now == told)
                continue;
            var activity = new { details = now.Length < 2 ? null : now[..Math.Min(now.Length, 128)], timestamps = new { start = started }, assets = new { large_image = "logo", large_text = "Labryothek" } };
            await Send(pipe, 1, new { cmd = "SET_ACTIVITY", args = new { pid = Environment.ProcessId, activity }, nonce = Guid.NewGuid().ToString() });
            told = now;
        }
        await gone;
    }

    /// <summary>
    /// A message is its kind (0 hello, 1 everything else, 2 the end), its length and JSON.
    /// </summary>
    private async Task Send(Stream pipe, int kind, object message)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
        await pipe.WriteAsync(BitConverter.GetBytes(kind).Concat(BitConverter.GetBytes(json.Length)).Concat(json).ToArray(), end.Token);
    }

    private async Task Hear(Stream pipe, int number)
    {
        byte[] head = new byte[8];
        await pipe.ReadExactlyAsync(head, end.Token);
        byte[] text = new byte[Math.Clamp(BitConverter.ToInt32(head, 4), 0, 1 << 20)];
        await pipe.ReadExactlyAsync(text, end.Token);
        var answer = JsonSerializer.Deserialize<Answer>(text);
        bool over = BitConverter.ToInt32(head, 0) == 2;
        if (over || answer?.evt == "ERROR")
            refusal = (over ? answer?.message : answer?.data?.message) ?? "?";
        all[number] = over || answer?.evt == "ERROR" ? Standing.Refused : Standing.Shown;
    }

    private sealed record Problem(string? message);
    private sealed record Answer(string? evt, string? message, Problem? data);
}
