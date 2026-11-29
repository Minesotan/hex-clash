namespace HexClash;

/// <summary>Axial hex coordinate (flat-top layout). S is the implied third cube coordinate.</summary>
public readonly record struct Hex(int Q, int R)
{
    public int S => -Q - R;

    public int DistanceTo(Hex other) =>
        (Math.Abs(Q - other.Q) + Math.Abs(R - other.R) + Math.Abs(S - other.S)) / 2;

    /// <summary>Rounds fractional axial coordinates to the nearest hex.</summary>
    public static Hex Round(double q, double r)
    {
        double s = -q - r;
        double rq = Math.Round(q), rr = Math.Round(r), rs = Math.Round(s);
        double dq = Math.Abs(rq - q), dr = Math.Abs(rr - r), ds = Math.Abs(rs - s);

        if (dq > dr && dq > ds) rq = -rr - rs;
        else if (dr > ds) rr = -rq - rs;

        return new Hex((int)rq, (int)rr);
    }
}
