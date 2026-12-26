using Godot;

namespace Labryothek;

/// <summary>
/// The line to a partner over the internet. Both players connect to the relay (Relay/server.py), which only passes on what they send; the partner is found with a code.
/// To the game it is a peer like the one for the own network: the host is 1, the guest 2.
/// </summary>
public partial class OnlinePeer : MultiplayerPeerExtension
{
    /// <summary>
    /// Where the relay is; a check may take another one.
    /// </summary>
    public static string Server { get; set; } = "wss://labryothek.yfserver.de";

    private const string Letters = "23456789ABCDEFGHJKMNPQRSTVWXYZ"; // as in Relay/server.py
    private const int Longest = 16 * 1024, Crowded = 8 * 1024;
    private const double Patience = 12; // seconds until the relay has answered

    private readonly WebSocketPeer line = new() { HeartbeatInterval = 10, InboundBufferSize = 1 << 18, OutboundBufferSize = 1 << 18, MaxQueuedPackets = 4096 };
    private readonly Queue<byte[]> heard = new();
    private readonly string wish;
    private readonly bool host;
    private readonly ulong since = Time.GetTicksMsec();
    private ConnectionStatus status = ConnectionStatus.Connecting;
    private TransferModeEnum mode = TransferModeEnum.Reliable;
    private bool asked, partner;

    /// <summary>
    /// The room is open: its code.
    /// </summary>
    public event Action<string>? Opened;

    /// <summary>
    /// What to tell the player if it does not work.
    /// </summary>
    public string Problem { get; private set; } = "The server cannot be reached";

    /// <param name="code">The room to enter; null = opens one.</param>
    public OnlinePeer(string? code)
    {
        host = code == null;
        wish = host ? "host" : $"join {code}";
        if (line.ConnectToUrl(Server) != Error.Ok)
            status = ConnectionStatus.Disconnected;
    }

    public OnlinePeer() : this(null) { } // the engine wants one without arguments

    /// <summary>
    /// The code of a room as the relay knows it, however it was typed; null = this is none, but maybe an address.
    /// </summary>
    public static string? CodeIn(string text)
    {
        string code = text.Trim().Replace("-", "").Replace(" ", "").ToUpperInvariant();
        return code.Length == 6 && code.All(Letters.Contains) ? code : null;
    }

    public override void _Poll()
    {
        if (status == ConnectionStatus.Disconnected)
            return;
        line.Poll();
        if (line.GetReadyState() == WebSocketPeer.State.Open && !asked)
        {
            asked = true;
            line.SendText(wish);
        }
        while (status != ConnectionStatus.Disconnected && line.GetAvailablePacketCount() > 0)
        {
            byte[] data = line.GetPacket();
            if (!line.WasStringPacket())
            {
                if (partner)
                    heard.Enqueue(data);
                continue;
            }
            string said = data.GetStringFromUtf8();
            if (host && said.StartsWith("code ") && CodeIn(said[5..]) is { } code)
            {
                status = ConnectionStatus.Connected;
                Problem = "The connection was lost";
                Opened?.Invoke($"{code[..3]}-{code[3..]}");
            }
            else if (said == "joined" && !partner)
            {
                partner = true;
                status = ConnectionStatus.Connected;
                EmitSignal(MultiplayerPeer.SignalName.PeerConnected, host ? 2 : 1);
            }
            else if (said == "none")
            {
                Problem = host ? "Too many games are open. Try again later" : "There is no open game with this code";
                _Close();
            }
        }
        if (line.GetReadyState() == WebSocketPeer.State.Closed && heard.Count == 0 || status == ConnectionStatus.Connecting && Time.GetTicksMsec() - since > Patience * 1000)
            _Close();
    }

    public override void _Close()
    {
        status = ConnectionStatus.Disconnected;
        partner = false;
        heard.Clear();
        line.Close();
    }

    public override Error _PutPacketScript(byte[] data)
    {
        if (!partner || data.Length > Longest)
            return Error.Unavailable;
        // Where somebody stands is out of date before a slow line has sent it: the next one will do
        if (mode != TransferModeEnum.Reliable && line.GetCurrentOutboundBufferedAmount() > Crowded)
            return Error.Ok;
        return line.Send(data);
    }

    public override byte[] _GetPacketScript() => heard.TryDequeue(out var data) ? data : Array.Empty<byte>();
    public override int _GetAvailablePacketCount() => heard.Count;
    public override int _GetMaxPacketSize() => Longest;
    public override int _GetPacketPeer() => host ? 2 : 1;
    public override int _GetPacketChannel() => 0;
    public override TransferModeEnum _GetPacketMode() => TransferModeEnum.Reliable;
    public override int _GetTransferChannel() => 0;
    public override void _SetTransferChannel(int channel) { }
    public override TransferModeEnum _GetTransferMode() => mode;
    public override void _SetTransferMode(TransferModeEnum to) => mode = to;
    public override void _SetTargetPeer(int peer) { } // there is only one
    public override void _DisconnectPeer(int peer, bool force) => _Close();
    public override ConnectionStatus _GetConnectionStatus() => status;
    public override int _GetUniqueId() => host ? 1 : 2;
    public override bool _IsServer() => host;
    public override bool _IsServerRelaySupported() => false;
    public override bool _IsRefusingNewConnections() => false;
    public override void _SetRefuseNewConnections(bool enable) { }
}
