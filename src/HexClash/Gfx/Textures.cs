using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace HexClash.Gfx;

/// <summary>
/// All artwork is generated procedurally at startup (supersampled for anti-aliasing),
/// so the game ships with no image files. Textures are premultiplied-alpha.
/// Hex textures are flat-top with circumradius = half the texture width.
/// </summary>
public sealed class Textures : IDisposable
{
    public const int HexW = 256;
    public static readonly int HexH = (int)MathF.Round(HexW * Sqrt3 / 2f);
    public const int PieceSize = 256;
    public const float PieceRadius = 116f; // disc radius inside the piece texture
    public const int PanelSize = 64, PanelCorner = 20;

    private const float Sqrt3 = 1.7320508f;
    private readonly List<Texture2D> _all = new();

    public Texture2D Pixel { get; }
    public Texture2D HexFull { get; }
    public Texture2D HexBevel { get; }
    public Texture2D HexFace { get; }
    public Texture2D HexRing { get; }
    public Texture2D Shadow { get; }
    public Texture2D Glow { get; }
    public Texture2D Background { get; }
    public Texture2D Panel { get; }
    public Texture2D PanelOutline { get; }
    public Texture2D Ember { get; }
    public Texture2D Frost { get; }

    public Textures(GraphicsDevice gd)
    {
        const float R = HexW / 2f - 1f;

        Pixel = Add(new Texture2D(gd, 1, 1));
        Pixel.SetData(new[] { Color.White });

        HexFull = Make(gd, HexW, HexH, (x, y) => (Vector3.One, HexSdf(x, y, R) <= 0 ? 1 : 0));

        HexBevel = Make(gd, HexW, HexH, (x, y) =>
        {
            if (HexSdf(x, y, R) > 0) return (Vector3.Zero, 0);
            float t = Math.Clamp((-(0.6f * x + 0.8f * y) / R + 1f) / 2f, 0f, 1f); // bright top-left
            return (new Vector3(0.42f + 0.58f * t), 1);
        });

        float faceR = R * 0.80f;
        HexFace = Make(gd, HexW, HexH, (x, y) =>
        {
            if (HexSdf(x, y, faceR) > 0) return (Vector3.Zero, 0);
            float t = 1f - (y / (faceR * 0.866f) + 1f) / 2f; // bright top
            return (new Vector3(0.80f + 0.20f * t), 1);
        });

        HexRing = Make(gd, HexW, HexH, (x, y) =>
            (Vector3.One, HexSdf(x, y, R * 0.93f) <= 0 && HexSdf(x, y, R * 0.83f) > 0 ? 1 : 0));

        Shadow = Make(gd, PieceSize, PieceSize, (x, y) =>
        {
            float d = MathF.Sqrt(x * x + y * y) / PieceRadius;
            float a = 1f - SmoothStep(0.80f, 1.08f, d);
            return (Vector3.Zero, a * 0.6f);
        }, 1);

        Glow = Make(gd, 128, 128, (x, y) =>
        {
            float d = MathF.Min(1f, MathF.Sqrt(x * x + y * y) / 64f);
            return (Vector3.One, (1 - d) * (1 - d));
        }, 1);

        Background = Make(gd, 512, 512, (x, y) =>
        {
            float d = MathF.Min(1f, MathF.Sqrt(x * x + y * y) / 300f);
            var center = new Vector3(36, 50, 78) / 255f;
            var edge = new Vector3(9, 12, 22) / 255f;
            return (Vector3.Lerp(center, edge, d * d * (3 - 2 * d)), 1);
        }, 1);

        Panel = Make(gd, PanelSize, PanelSize, (x, y) => (Vector3.One, RoundRectSdf(x, y, PanelSize / 2f, PanelCorner) <= 0 ? 1 : 0));
        PanelOutline = Make(gd, PanelSize, PanelSize, (x, y) =>
        {
            float d = RoundRectSdf(x, y, PanelSize / 2f, PanelCorner);
            return (Vector3.One, d <= 0 && d > -2.5f ? 1 : 0);
        });

        Ember = MakePiece(gd, new Vector3(255, 214, 150), new Vector3(240, 110, 40), new Vector3(140, 30, 10));
        Frost = MakePiece(gd, new Vector3(220, 252, 255), new Vector3(60, 190, 230), new Vector3(14, 70, 130));
    }

    public Texture2D PieceTexture(Piece p) => p == Piece.Ember ? Ember : Frost;

    private Texture2D MakePiece(GraphicsDevice gd, Vector3 light, Vector3 mid, Vector3 dark)
    {
        light /= 255f; mid /= 255f; dark /= 255f;
        const float r = PieceRadius;
        return Make(gd, PieceSize, PieceSize, (x, y) =>
        {
            float d = MathF.Sqrt(x * x + y * y);
            if (d > r) return (Vector3.Zero, 0);

            // Radial gradient from an off-centre highlight.
            float hx = x + 0.24f * r, hy = y + 0.30f * r;
            float t = Math.Clamp(MathF.Sqrt(hx * hx + hy * hy) / (r * 1.55f), 0f, 1f);
            var c = t < 0.45f ? Vector3.Lerp(light, mid, t / 0.45f) : Vector3.Lerp(mid, dark, (t - 0.45f) / 0.55f);

            // Inner engraved ring.
            float ring = 1f - SmoothStep(0.012f * r, 0.035f * r, MathF.Abs(d - 0.6f * r));
            c = Vector3.Lerp(c, Vector3.One, ring * 0.35f);

            // Darker rim.
            float rim = SmoothStep(0.88f * r, 0.98f * r, d);
            c = Vector3.Lerp(c, dark * 0.8f, rim * 0.8f);

            // Specular highlight.
            float sx = (x + 0.26f * r) / (0.27f * r), sy = (y + 0.50f * r) / (0.15f * r);
            float spec = 1f - SmoothStep(0.5f, 1f, MathF.Sqrt(sx * sx + sy * sy));
            c = Vector3.Lerp(c, Vector3.One, spec * 0.6f);

            return (c, 1);
        });
    }

    /// <summary>Signed distance to a flat-top hexagon of circumradius R centred at the origin.</summary>
    private static float HexSdf(float x, float y, float R)
    {
        x = MathF.Abs(x); y = MathF.Abs(y);
        return MathF.Max(y, 0.8660254f * x + 0.5f * y) - R * 0.8660254f;
    }

    private static float RoundRectSdf(float x, float y, float half, float radius)
    {
        float qx = MathF.Abs(x) - (half - radius), qy = MathF.Abs(y) - (half - radius);
        float ox = MathF.Max(qx, 0), oy = MathF.Max(qy, 0);
        return MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(qx, qy), 0) - radius;
    }

    private static float SmoothStep(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Renders a texture by evaluating <paramref name="shade"/> at ss×ss sub-samples per pixel.</summary>
    private Texture2D Make(GraphicsDevice gd, int w, int h, Func<float, float, (Vector3 Rgb, float A)> shade, int ss = 3)
    {
        var data = new Color[w * h];
        float cx = w / 2f, cy = h / 2f;
        Parallel.For(0, h, py =>
        {
            for (int px = 0; px < w; px++)
            {
                Vector3 rgb = Vector3.Zero;
                float a = 0;
                for (int sy = 0; sy < ss; sy++)
                for (int sx = 0; sx < ss; sx++)
                {
                    float x = px + (sx + 0.5f) / ss - cx;
                    float y = py + (sy + 0.5f) / ss - cy;
                    var (c, alpha) = shade(x, y);
                    rgb += c * alpha; // premultiply
                    a += alpha;
                }
                float n = ss * ss;
                data[py * w + px] = new Color(rgb.X / n, rgb.Y / n, rgb.Z / n, a / n);
            }
        });
        var tex = new Texture2D(gd, w, h);
        tex.SetData(data);
        return Add(tex);
    }

    private Texture2D Add(Texture2D t)
    {
        _all.Add(t);
        return t;
    }

    public void Dispose()
    {
        foreach (var t in _all) t.Dispose();
    }
}
