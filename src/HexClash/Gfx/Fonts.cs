using System.Reflection;
using FontStashSharp;

namespace HexClash.Gfx;

/// <summary>
/// Runtime TrueType rendering. The Rajdhani font (SIL Open Font License, see Assets/Fonts/OFL.txt)
/// is embedded in the executable.
/// </summary>
public sealed class Fonts : IDisposable
{
    private readonly FontSystem _bold = new(), _semi = new(), _medium = new();

    public Fonts()
    {
        _bold.AddFont(Load("Rajdhani-Bold.ttf"));
        _semi.AddFont(Load("Rajdhani-SemiBold.ttf"));
        _medium.AddFont(Load("Rajdhani-Medium.ttf"));
    }

    private static byte[] Load(string file)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Fonts." + file)
            ?? throw new FileNotFoundException("Embedded font missing: " + file);
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    // Sizes are rounded so window resizing doesn't create a new glyph atlas every pixel.
    public SpriteFontBase Bold(float px) => _bold.GetFont(MathF.Max(8, MathF.Round(px)));
    public SpriteFontBase Semi(float px) => _semi.GetFont(MathF.Max(8, MathF.Round(px)));
    public SpriteFontBase Medium(float px) => _medium.GetFont(MathF.Max(8, MathF.Round(px)));

    public void Dispose()
    {
        _bold.Dispose();
        _semi.Dispose();
        _medium.Dispose();
    }
}
