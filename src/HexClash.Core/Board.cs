namespace HexClash;

public enum Piece : byte { Empty = 0, Ember = 1, Frost = 2 }

public static class PieceExtensions
{
    public static Piece Opponent(this Piece p) => p == Piece.Ember ? Piece.Frost : Piece.Ember;
    public static string DisplayName(this Piece p) => p switch
    {
        Piece.Ember => "Ember",
        Piece.Frost => "Frost",
        _ => "-",
    };
}

/// <summary>A move to cell <see cref="To"/>. Clone moves add a piece; jump moves relocate the piece at <see cref="From"/>.</summary>
public readonly record struct Move(int From, int To, bool IsJump);

/// <summary>
/// Hexagonal board with radius 4 (61 cells) minus three holes around the centre.
/// Cells are addressed by a dense index; neighbour tables are precomputed.
/// </summary>
public sealed class Board
{
    public const int Radius = 4;

    public static readonly Hex[] Holes = { new(0, -1), new(1, 0), new(-1, 1) };

    public static readonly Hex[] Cells;
    public static readonly Dictionary<Hex, int> IndexOf = new();
    /// <summary>Cells at distance 1 (clone targets / capture neighbourhood).</summary>
    public static readonly int[][] Adjacent;
    /// <summary>Cells at distance exactly 2 (jump targets).</summary>
    public static readonly int[][] JumpRing;

    static Board()
    {
        var cells = new List<Hex>();
        for (int q = -Radius; q <= Radius; q++)
        {
            for (int r = Math.Max(-Radius, -q - Radius); r <= Math.Min(Radius, -q + Radius); r++)
            {
                var h = new Hex(q, r);
                if (Array.IndexOf(Holes, h) < 0) cells.Add(h);
            }
        }

        Cells = cells.ToArray();
        for (int i = 0; i < Cells.Length; i++) IndexOf[Cells[i]] = i;

        Adjacent = new int[Cells.Length][];
        JumpRing = new int[Cells.Length][];
        for (int i = 0; i < Cells.Length; i++)
        {
            var a = new List<int>();
            var j2 = new List<int>();
            for (int j = 0; j < Cells.Length; j++)
            {
                int d = Cells[i].DistanceTo(Cells[j]);
                if (d == 1) a.Add(j);
                else if (d == 2) j2.Add(j);
            }
            Adjacent[i] = a.ToArray();
            JumpRing[i] = j2.ToArray();
        }
    }

    private readonly Piece[] _cells;

    public Board() => _cells = new Piece[Cells.Length];
    private Board(Piece[] cells) => _cells = (Piece[])cells.Clone();

    public Board Clone() => new(_cells);

    public Piece this[int index] => _cells[index];

    public static Board CreateStart()
    {
        var b = new Board();
        // Pieces alternate around the six corners.
        b._cells[IndexOf[new Hex(-4, 0)]] = Piece.Ember;
        b._cells[IndexOf[new Hex(4, -4)]] = Piece.Ember;
        b._cells[IndexOf[new Hex(0, 4)]] = Piece.Ember;
        b._cells[IndexOf[new Hex(0, -4)]] = Piece.Frost;
        b._cells[IndexOf[new Hex(4, 0)]] = Piece.Frost;
        b._cells[IndexOf[new Hex(-4, 4)]] = Piece.Frost;
        return b;
    }

    public int Count(Piece p)
    {
        int n = 0;
        foreach (var c in _cells) if (c == p) n++;
        return n;
    }

    public bool HasAnyMove(Piece p)
    {
        for (int i = 0; i < _cells.Length; i++)
        {
            if (_cells[i] != p) continue;
            foreach (int j in Adjacent[i]) if (_cells[j] == Piece.Empty) return true;
            foreach (int j in JumpRing[i]) if (_cells[j] == Piece.Empty) return true;
        }
        return false;
    }

    /// <summary>All distinct moves for <paramref name="p"/>. Clone moves are de-duplicated by destination.</summary>
    public List<Move> GetMoves(Piece p)
    {
        var moves = new List<Move>(64);

        for (int to = 0; to < _cells.Length; to++)
        {
            if (_cells[to] != Piece.Empty) continue;
            foreach (int from in Adjacent[to])
            {
                if (_cells[from] == p)
                {
                    moves.Add(new Move(from, to, false));
                    break;
                }
            }
        }

        for (int from = 0; from < _cells.Length; from++)
        {
            if (_cells[from] != p) continue;
            foreach (int to in JumpRing[from])
                if (_cells[to] == Piece.Empty) moves.Add(new Move(from, to, true));
        }

        return moves;
    }

    /// <summary>Number of opponent pieces that would be converted by landing on <paramref name="to"/>.</summary>
    public int CapturesAt(int to, Piece p)
    {
        var opp = p.Opponent();
        int n = 0;
        foreach (int j in Adjacent[to]) if (_cells[j] == opp) n++;
        return n;
    }

    /// <summary>Applies a move, optionally recording the converted cells.</summary>
    public void Apply(Move m, Piece p, List<int>? converted = null)
    {
        if (m.IsJump) _cells[m.From] = Piece.Empty;
        _cells[m.To] = p;

        var opp = p.Opponent();
        foreach (int j in Adjacent[m.To])
        {
            if (_cells[j] == opp)
            {
                _cells[j] = p;
                converted?.Add(j);
            }
        }
    }

    /// <summary>Gives every empty cell to <paramref name="p"/> (used when the other side cannot move).</summary>
    public void FillEmpty(Piece p, List<int>? filled = null)
    {
        for (int i = 0; i < _cells.Length; i++)
        {
            if (_cells[i] != Piece.Empty) continue;
            _cells[i] = p;
            filled?.Add(i);
        }
    }
}
