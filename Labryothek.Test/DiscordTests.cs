using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Labryothek.Core;

namespace Labryothek.Test;

[TestClass]
public class DiscordTests
{
    private static async Task<(int Kind, JsonElement Json)> Read(Stream pipe, CancellationToken end)
    {
        byte[] head = new byte[8];
        await pipe.ReadExactlyAsync(head, end);
        byte[] text = new byte[BitConverter.ToInt32(head, 4)];
        await pipe.ReadExactlyAsync(text, end);
        return (BitConverter.ToInt32(head), JsonDocument.Parse(text).RootElement);
    }

    private static NamedPipeServerStream Open(string name) => new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

    private static async Task Answer(Stream pipe, CancellationToken end, string says = "{}")
    {
        byte[] text = Encoding.UTF8.GetBytes(says);
        await pipe.WriteAsync(BitConverter.GetBytes(1).Concat(BitConverter.GetBytes(text.Length)).Concat(text).ToArray(), end);
    }

    /// <summary>
    /// A made-up Discord hears hello, what is played and each change, also after it was restarted.
    /// </summary>
    [TestMethod]
    public async Task DiscordHearsWhatIsPlayed()
    {
        var end = new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token;
        string name = $"labryothek-test-{Guid.NewGuid():N}-";
        using var discord = new Discord("42", name, 0.05) { Doing = "Main menu" };
        for (int start = 0; start < 2; start++)
        {
            using var pipe = Open(name + 0);
            await pipe.WaitForConnectionAsync(end);
            var hello = await Read(pipe, end);
            Assert.AreEqual(0, hello.Kind);
            Assert.AreEqual("42", hello.Json.GetProperty("client_id").GetString());
            await Answer(pipe, end);
            foreach (string doing in new[] { start == 0 ? "Main menu" : "Mittlerer Turm", start == 0 ? "Mittlerer Turm" : "Tutorial" })
            {
                discord.Doing = doing;
                var told = await Read(pipe, end);
                Assert.AreEqual(1, told.Kind);
                Assert.AreEqual("SET_ACTIVITY", told.Json.GetProperty("cmd").GetString());
                Assert.AreEqual(doing, told.Json.GetProperty("args").GetProperty("activity").GetProperty("details").GetString());
                await Answer(pipe, end);
            }
        }
    }

    /// <summary>
    /// A Discord that hangs on the first pipe does not keep the next one from hearing it, and the game can say how it stands.
    /// </summary>
    [TestMethod]
    public async Task AHangingDiscordIsNotInTheWay()
    {
        var end = new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token;
        string name = $"labryothek-test-{Guid.NewGuid():N}-";
        using var discord = new Discord("42", name, 0.05) { Doing = "Main menu" };
        async Task Until(Discord.Standing how)
        {
            while (discord.Now != how)
                await Task.Delay(10, end);
        }
        Assert.AreEqual(Discord.Standing.Missing, discord.Now);
        using var hangs = Open(name + 0);
        await hangs.WaitForConnectionAsync(end); // and never says a word
        var works = Open(name + 1);
        await works.WaitForConnectionAsync(end);
        await Read(works, end);
        await Answer(works, end);
        Assert.AreEqual("Main menu", (await Read(works, end)).Json.GetProperty("args").GetProperty("activity").GetProperty("details").GetString());
        await Until(Discord.Standing.Shown);
        await Answer(works, end, """{ "evt": "ERROR", "data": { "message": "No such application" } }""");
        await Until(Discord.Standing.Refused);
        Assert.AreEqual("No such application", discord.Refusal);
        works.Dispose();
        await Until(Discord.Standing.Missing);
    }
}
