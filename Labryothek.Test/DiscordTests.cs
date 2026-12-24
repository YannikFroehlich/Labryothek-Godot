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

    private static async Task Answer(Stream pipe, CancellationToken end)
    {
        byte[] text = Encoding.UTF8.GetBytes("{}");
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
            using var pipe = new NamedPipeServerStream(name + 0, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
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
}
