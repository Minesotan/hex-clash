namespace HexClash.Net;

/// <summary>
/// Wraps an <see cref="INetSession"/> with the game handshake: each side sends <see cref="HelloMsg"/>
/// on connect; mismatched protocol versions are rejected. Other messages are queued for the game.
/// </summary>
public sealed class NetLink : IDisposable
{
    private readonly Queue<NetMessage> _inbox = new();
    private bool _helloSent;
    private bool _disposed;

    public INetSession Session { get; }
    public string LocalName { get; }
    public string? RemoteName { get; private set; }
    /// <summary>True once both sides have exchanged a compatible Hello.</summary>
    public bool Ready { get; private set; }
    public string? Error { get; private set; }

    public bool Closed => Error != null || Session.State == NetState.Closed;
    public string CloseReason => Error ?? Session.Error ?? "Connection closed.";

    public NetLink(INetSession session, string localName)
    {
        Session = session;
        LocalName = localName;
    }

    public void Update()
    {
        if (_disposed || Error != null) return;
        Session.Poll();

        if (Session.State == NetState.Connected && !_helloSent)
        {
            Send(new HelloMsg(Protocol.Version, LocalName));
            _helloSent = true;
        }

        while (Session.TryReceive(out var data))
        {
            switch (Protocol.Decode(data))
            {
                case null:
                    break; // ignore garbage
                case HelloMsg h when h.Version != Protocol.Version:
                    Error = $"Version mismatch (you: v{Protocol.Version}, opponent: v{h.Version}). Both players need the same game version.";
                    return;
                case HelloMsg h:
                    RemoteName = Sanitize(h.Name);
                    Ready = true;
                    break;
                case LeaveMsg:
                    Error = "Opponent left the game.";
                    return;
                case var msg:
                    _inbox.Enqueue(msg);
                    break;
            }
        }
    }

    public bool TryReceive(out NetMessage msg) => _inbox.TryDequeue(out msg!);

    public void Send(NetMessage msg)
    {
        if (!_disposed) Session.Send(Protocol.Encode(msg));
    }

    /// <summary>Ends the session because of a local error (e.g. desync).</summary>
    public void Fail(string reason)
    {
        Error ??= reason;
        Dispose();
    }

    public void Dispose()
    {
        if (_disposed) return;
        if (Session.State == NetState.Connected) Session.Send(Protocol.Encode(new LeaveMsg()));
        _disposed = true;
        Session.Dispose();
    }

    private static string Sanitize(string name)
    {
        var clean = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length == 0 ? "Opponent" : clean;
    }
}
