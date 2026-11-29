namespace HexClash;

/// <summary>Everything that happened as a result of one move, for the UI to animate.</summary>
public sealed record MoveResult(
    Move Move,
    Piece Player,
    IReadOnlyList<int> Converted,
    Piece? BlockedPlayer,
    IReadOnlyList<int> Filled,
    bool GameOver);

/// <summary>
/// A single game: board, whose turn it is, history for undo, and the end-of-game rules.
/// Used identically by local, AI and network play, so both peers in an online match
/// validate every move with the same code.
/// </summary>
public sealed class Match
{
    private readonly Stack<(Board Board, Piece Turn, bool Over)> _history = new();

    public Board Board { get; private set; } = Board.CreateStart();
    public Piece Turn { get; private set; } = Piece.Ember;
    public bool IsOver { get; private set; }
    public int Ply => _history.Count;
    public bool CanUndo => _history.Count > 0;

    public int Count(Piece p) => Board.Count(p);

    /// <summary>The winner, or null for a draw / game in progress.</summary>
    public Piece? Winner
    {
        get
        {
            if (!IsOver) return null;
            int e = Board.Count(Piece.Ember), f = Board.Count(Piece.Frost);
            return e > f ? Piece.Ember : f > e ? Piece.Frost : null;
        }
    }

    public bool IsLegal(Move m)
    {
        if (IsOver) return false;
        int n = Board.Cells.Length;
        if (m.From < 0 || m.From >= n || m.To < 0 || m.To >= n) return false;
        if (Board[m.From] != Turn || Board[m.To] != Piece.Empty) return false;
        int d = Board.Cells[m.From].DistanceTo(Board.Cells[m.To]);
        return m.IsJump ? d == 2 : d == 1;
    }

    public MoveResult Play(Move m)
    {
        if (!IsLegal(m)) throw new InvalidOperationException($"Illegal move {m} for {Turn}.");

        _history.Push((Board.Clone(), Turn, IsOver));
        var player = Turn;
        var converted = new List<int>();
        Board.Apply(m, player, converted);
        Turn = player.Opponent();

        Piece? blocked = null;
        var filled = new List<int>();
        int e = Board.Count(Piece.Ember), f = Board.Count(Piece.Frost);
        int empty = Board.Cells.Length - e - f;

        if (e == 0 || f == 0 || empty == 0)
        {
            IsOver = true;
        }
        else if (!Board.HasAnyMove(Turn))
        {
            // The side to move is stuck: the opponent claims every empty cell.
            blocked = Turn;
            Board.FillEmpty(Turn.Opponent(), filled);
            IsOver = true;
        }

        return new MoveResult(m, player, converted, blocked, filled, IsOver);
    }

    public void Undo()
    {
        if (_history.Count == 0) return;
        var (b, t, over) = _history.Pop();
        Board = b;
        Turn = t;
        IsOver = over;
    }
}
