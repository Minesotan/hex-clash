namespace HexClash.Net;

public enum NetState { Connecting, Connected, Closed }

/// <summary>
/// A reliable, ordered message pipe to exactly one remote peer.
/// Implemented over Steam relay sockets (no port forwarding) and over direct UDP (LiteNetLib).
/// All members are called from the game thread; <see cref="Poll"/> must be called every frame.
/// </summary>
public interface INetSession : IDisposable
{
    NetState State { get; }
    bool IsHost { get; }
    /// <summary>Human-readable status line for the lobby screen.</summary>
    string Status { get; }
    /// <summary>Reason the session closed, if it was not a clean shutdown.</summary>
    string? Error { get; }

    void Poll();
    void Send(byte[] data);
    bool TryReceive(out byte[] data);
}
