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
    private readonly CancellationTokenSource end = new();
    private readonly long started = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private readonly string application, pipeName;
    private readonly TimeSpan pause;
    private volatile string doing = "";

    /// <param name="pause">Between two looks at whether something changed or Discord was started; it takes 5 changes in 20 seconds.</param>
    public Discord(string application, string pipeName = "discord-ipc-", double pause = 5)
    {
        (this.application, this.pipeName, this.pause) = (application, pipeName, TimeSpan.FromSeconds(pause));
        _ = Task.Run(Run);
    }

    /// <summary>
    /// The line below the name of the game.
    /// </summary>
    public string Doing { set => doing = value; }

    /// <summary>
    /// Closes the connection; Discord then takes the game away by itself.
    /// </summary>
    public void Dispose() => end.Cancel();

    private async Task Run()
    {
        while (!end.IsCancellationRequested)
            try
            {
                for (int i = 0; i < 10; i++) // several Discords (stable, beta) can run side by side
                {
                    using var pipe = new NamedPipeClientStream(".", pipeName + i, PipeDirection.InOut, PipeOptions.Asynchronous);
                    try
                    {
                        await pipe.ConnectAsync(50, end.Token);
                        await Tell(pipe);
                    }
                    catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException) { }
                }
                await Task.Delay(pause, end.Token);
            }
            catch (OperationCanceledException) { }
    }

    private async Task Tell(Stream pipe)
    {
        await Send(pipe, 0, new { v = 1, client_id = application });
        await pipe.ReadAsync(new byte[4096], end.Token); // it is ready
        // What else it answers does not matter, but has to be taken out of the pipe; that ends when Discord does
        var gone = pipe.CopyToAsync(Stream.Null, end.Token);
        for (string told = "\0"; !gone.IsCompleted; await Task.Delay(pause, end.Token))
        {
            string now = doing;
            if (now == told)
                continue;
            var activity = new { details = now.Length < 2 ? null : now[..Math.Min(now.Length, 128)], timestamps = new { start = started }, assets = new { large_image = "logo", large_text = "Labryothek" } };
            await Send(pipe, 1, new { cmd = "SET_ACTIVITY", args = new { pid = Environment.ProcessId, activity }, nonce = Guid.NewGuid().ToString() });
            told = now;
        }
    }

    /// <summary>
    /// A message is its kind (0 hello, 1 everything else), its length and JSON.
    /// </summary>
    private async Task Send(Stream pipe, int kind, object message)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(message, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
        await pipe.WriteAsync(BitConverter.GetBytes(kind).Concat(BitConverter.GetBytes(json.Length)).Concat(json).ToArray(), end.Token);
    }
}
