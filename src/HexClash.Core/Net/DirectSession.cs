using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using LiteNetLib;

namespace HexClash.Net;

/// <summary>
/// Direct UDP peer-to-peer session (LiteNetLib). The host listens on a port; the client connects by IP.
/// Works on a LAN out of the box; over the internet the host must forward the UDP port.
/// </summary>
public sealed class DirectSession : INetSession
{
    public const int DefaultPort = 27960;
    private const string ConnectionKey = "hexclash/1";

    private readonly EventBasedNetListener _listener = new();
    private readonly NetManager _net;
    private readonly Queue<byte[]> _inbox = new();
    private NetPeer? _peer;

    public NetState State { get; private set; } = NetState.Connecting;
    public bool IsHost { get; }
    public string Status { get; private set; } = "";
    public string? Error { get; private set; }

    private DirectSession(bool isHost)
    {
        IsHost = isHost;
        _net = new NetManager(_listener)
        {
            AutoRecycle = true,
            DisconnectTimeout = 10_000,
            IPv6Enabled = false,
        };

        _listener.ConnectionRequestEvent += request =>
        {
            if (IsHost && _peer == null) request.AcceptIfKey(ConnectionKey);
            else request.Reject();
        };
        _listener.PeerConnectedEvent += peer =>
        {
            _peer = peer;
            State = NetState.Connected;
            Status = $"Connected to {peer}";
        };
        _listener.PeerDisconnectedEvent += (peer, info) =>
        {
            if (peer != _peer && _peer != null) return;
            if (State != NetState.Closed)
            {
                State = NetState.Closed;
                Error ??= info.Reason switch
                {
                    DisconnectReason.RemoteConnectionClose or DisconnectReason.DisconnectPeerCalled => "Opponent left the game.",
                    DisconnectReason.Timeout => "Connection timed out.",
                    DisconnectReason.ConnectionFailed => "Could not reach the host. Check the address and that the host is waiting.",
                    DisconnectReason.ConnectionRejected => "The host refused the connection (game full or different version).",
                    _ => $"Disconnected ({info.Reason}).",
                };
            }
        };
        _listener.NetworkReceiveEvent += (peer, reader, channel, method) =>
        {
            _inbox.Enqueue(reader.GetRemainingBytes());
        };
    }

    public static DirectSession Host(int port = DefaultPort)
    {
        var s = new DirectSession(true);
        if (!s._net.Start(port))
        {
            s.State = NetState.Closed;
            s.Error = $"Could not open UDP port {port}. Is another copy of the game already hosting?";
            return s;
        }
        s.Status = $"Waiting for an opponent on port {port}";
        return s;
    }

    public static DirectSession Join(string address, int port = DefaultPort)
    {
        var s = new DirectSession(false);
        s._net.Start();
        s.Status = $"Connecting to {address}:{port}...";
        try
        {
            s._net.Connect(address, port, ConnectionKey);
        }
        catch (Exception ex)
        {
            s.State = NetState.Closed;
            s.Error = $"Invalid address: {ex.Message}";
        }
        return s;
    }

    /// <summary>Parses "host", "host:port" or "[v6]:port".</summary>
    public static (string Host, int Port) ParseAddress(string text)
    {
        text = text.Trim();
        int colon = text.LastIndexOf(':');
        if (colon > 0 && text.IndexOf(':') == colon && int.TryParse(text[(colon + 1)..], out int port) && port is > 0 and < 65536)
            return (text[..colon], port);
        return (text, DefaultPort);
    }

    /// <summary>This machine's LAN IPv4 addresses, to show the host which address to share.</summary>
    public static IReadOnlyList<string> LocalAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address)
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                .Select(a => a.ToString())
                .Distinct()
                .ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public void Poll() => _net.PollEvents();

    public void Send(byte[] data)
    {
        if (State == NetState.Connected) _peer?.Send(data, DeliveryMethod.ReliableOrdered);
    }

    public bool TryReceive(out byte[] data) => _inbox.TryDequeue(out data!);

    public void Dispose()
    {
        State = NetState.Closed;
        _net.Stop(true);
    }
}
