namespace HexClash;

/// <summary>Negamax search with alpha-beta pruning. Evaluation is simple material difference.</summary>
public static class Ai
{
    private const int WinScore = 100_000;
    private const int Infinity = int.MaxValue / 2;

    /// <param name="depth">Plies to search (1 = greedy).</param>
    /// <param name="slack">Moves scoring within this many points of the best are chosen at random (adds variety on easy).</param>
    public static Move? FindBestMove(Board board, Piece me, int depth, int slack = 0)
    {
        var moves = Ordered(board, me);
        if (moves.Count == 0) return null;

        var rng = Random.Shared;
        var scored = new List<(Move Move, int Score)>(moves.Count);
        int best = -Infinity;

        foreach (var m in moves)
        {
            var child = board.Clone();
            child.Apply(m, me);
            // Window is opened just below (best - slack) so near-ties are scored exactly.
            int alpha = best == -Infinity ? -Infinity : best - slack - 1;
            int score = -Negamax(child, me.Opponent(), depth - 1, -Infinity, -alpha);
            scored.Add((m, score));
            if (score > best) best = score;
        }

        var candidates = scored.Where(s => s.Score >= best - slack).ToList();
        return candidates[rng.Next(candidates.Count)].Move;
    }

    private static int Negamax(Board b, Piece p, int depth, int alpha, int beta)
    {
        var opp = p.Opponent();
        int mine = b.Count(p), theirs = b.Count(opp);
        int empty = Board.Cells.Length - mine - theirs;

        if (mine == 0 || theirs == 0 || empty == 0)
            return Terminal(mine, theirs);

        if (!b.HasAnyMove(p))
            return Terminal(mine, theirs + empty); // opponent claims the rest

        if (depth <= 0)
            return mine - theirs;

        var moves = Ordered(b, p);
        int best = -Infinity;
        foreach (var m in moves)
        {
            var child = b.Clone();
            child.Apply(m, p);
            int score = -Negamax(child, opp, depth - 1, -beta, -alpha);
            if (score > best) best = score;
            if (score > alpha) alpha = score;
            if (alpha >= beta) break;
        }
        return best;
    }

    private static int Terminal(int mine, int theirs)
    {
        int diff = mine - theirs;
        if (diff > 0) return WinScore + diff;
        if (diff < 0) return -WinScore + diff;
        return 0;
    }

    /// <summary>Moves sorted by immediate gain, which makes alpha-beta prune far more.</summary>
    private static List<Move> Ordered(Board b, Piece p)
    {
        var moves = b.GetMoves(p);
        var keys = new int[moves.Count];
        for (int i = 0; i < moves.Count; i++)
            keys[i] = -(b.CapturesAt(moves[i].To, p) * 2 + (moves[i].IsJump ? 0 : 2));
        var arr = moves.ToArray();
        Array.Sort(keys, arr);
        return arr.ToList();
    }
}
