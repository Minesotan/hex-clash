using System.Text;

namespace HexClash.Net;

public abstract record NetMessage;
/// <summary>First message each peer sends; peers with a different protocol version refuse to play.</summary>
public sealed record HelloMsg(ushort Version, string Name) : NetMessage;
/// <summary>Host -> client: a new game begins. Ember always moves first.</summary>
public sealed record StartMsg(Piece HostSide) : NetMessage;
/// <summary>A move, tagged with the ply it was made on so both peers can detect desyncs.</summary>
public sealed record MoveMsg(int Ply, Move Move) : NetMessage;
public sealed record ResignMsg : NetMessage;
public sealed record RematchMsg : NetMessage;
public sealed record LeaveMsg : NetMessage;

/// <summary>Tiny binary wire format: [type byte][payload].</summary>
public static class Protocol
{
    public const ushort Version = 1;

    private enum Kind : byte { Hello = 1, Start = 2, Move = 3, Resign = 4, Rematch = 5, Leave = 6 }

    public static byte[] Encode(NetMessage msg)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms, Encoding.UTF8);
        switch (msg)
        {
            case HelloMsg h:
                w.Write((byte)Kind.Hello);
                w.Write(h.Version);
                w.Write(h.Name.Length > 32 ? h.Name[..32] : h.Name);
                break;
            case StartMsg s:
                w.Write((byte)Kind.Start);
                w.Write((byte)s.HostSide);
                break;
            case MoveMsg m:
                w.Write((byte)Kind.Move);
                w.Write((ushort)m.Ply);
                w.Write((byte)m.Move.From);
                w.Write((byte)m.Move.To);
                w.Write(m.Move.IsJump);
                break;
            case ResignMsg: w.Write((byte)Kind.Resign); break;
            case RematchMsg: w.Write((byte)Kind.Rematch); break;
            case LeaveMsg: w.Write((byte)Kind.Leave); break;
            default: throw new ArgumentException($"Unknown message {msg}");
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Returns null for malformed or unknown data (never throws on untrusted input).</summary>
    public static NetMessage? Decode(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8);
            return (Kind)r.ReadByte() switch
            {
                Kind.Hello => new HelloMsg(r.ReadUInt16(), r.ReadString()),
                Kind.Start => r.ReadByte() is var s && s is 1 or 2 ? new StartMsg((Piece)s) : null,
                Kind.Move => new MoveMsg(r.ReadUInt16(), new Move(r.ReadByte(), r.ReadByte(), r.ReadBoolean())),
                Kind.Resign => new ResignMsg(),
                Kind.Rematch => new RematchMsg(),
                Kind.Leave => new LeaveMsg(),
                _ => null,
            };
        }
        catch (Exception)
        {
            return null;
        }
    }
}
