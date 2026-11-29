using System.Runtime.InteropServices;
using FontStashSharp;
using HexClash.Gfx;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace HexClash.UI;

public static class Palette
{
    public static readonly Color Text = new(235, 240, 250);
    public static readonly Color Dim = new(150, 165, 190);
    public static readonly Color Accent = new(255, 224, 120);
    public static readonly Color PanelBg = new(16, 22, 36);
    public static readonly Color Button = new(40, 52, 78);
    public static readonly Color ButtonHot = new(70, 96, 140);
    public static readonly Color Ember = new(240, 110, 40);
    public static readonly Color Frost = new(60, 190, 230);
    public static readonly Color Grow = new(56, 150, 100);
    public static readonly Color Jump = new(186, 136, 48);
    public static readonly Color Danger = new(230, 100, 90);

    public static Color For(Piece p) => p == Piece.Ember ? Ember : Frost;
}

/// <summary>Immediate-mode drawing helpers.</summary>
public static class Ui
{
    public static void Rect(SpriteBatch b, Textures t, RectangleF r, Color c) =>
        b.Draw(t.Pixel, new Vector2(r.X, r.Y), null, c, 0, Vector2.Zero, new Vector2(r.Width, r.Height), SpriteEffects.None, 0);

    /// <summary>Rounded rectangle via 9-slice of the panel texture.</summary>
    public static void Panel(SpriteBatch b, Textures t, RectangleF r, Color c, float radius, bool outline = false)
    {
        var tex = outline ? t.PanelOutline : t.Panel;
        int s = Textures.PanelSize, k = Textures.PanelCorner;
        radius = MathF.Min(radius, MathF.Min(r.Width, r.Height) / 2f);
        float[] dx = { r.X, r.X + radius, r.Right - radius, r.Right };
        float[] dy = { r.Y, r.Y + radius, r.Bottom - radius, r.Bottom };
        int[] sx = { 0, k, s - k, s };
        for (int j = 0; j < 3; j++)
        for (int i = 0; i < 3; i++)
        {
            float w = dx[i + 1] - dx[i], h = dy[j + 1] - dy[j];
            if (w <= 0 || h <= 0) continue;
            var src = new Rectangle(sx[i], sx[j], sx[i + 1] - sx[i], sx[j + 1] - sx[j]);
            b.Draw(tex, new Vector2(dx[i], dy[j]), src, c, 0, Vector2.Zero,
                   new Vector2(w / src.Width, h / src.Height), SpriteEffects.None, 0);
        }
    }

    /// <summary>Draws text aligned around <paramref name="pos"/> (align 0 = left/top, 0.5 = centre, 1 = right/bottom).</summary>
    public static void Text(SpriteBatch b, SpriteFontBase font, string text, Vector2 pos, Color c, float alignX = 0, float alignY = 0)
    {
        var size = font.MeasureString(text);
        b.DrawString(font, text, new Vector2(MathF.Round(pos.X - size.X * alignX), MathF.Round(pos.Y - size.Y * alignY)), c);
    }

    /// <summary>Word-wraps and draws text; returns the height used.</summary>
    public static float Paragraph(SpriteBatch b, SpriteFontBase font, string text, Vector2 pos, float width, Color c, float alignX = 0, float lineSpacing = 1.15f)
    {
        float y = pos.Y;
        float lh = font.LineHeight * lineSpacing;
        foreach (var line in Wrap(font, text, width))
        {
            Text(b, font, line, new Vector2(pos.X + width * alignX, y), c, alignX);
            y += lh;
        }
        return y - pos.Y;
    }

    public static List<string> Wrap(SpriteFontBase font, string text, float width)
    {
        var lines = new List<string>();
        foreach (var para in text.Split('\n'))
        {
            var line = "";
            foreach (var word in para.Split(' '))
            {
                var test = line.Length == 0 ? word : line + " " + word;
                if (font.MeasureString(test).X > width && line.Length > 0)
                {
                    lines.Add(line);
                    line = word;
                }
                else line = test;
            }
            lines.Add(line);
        }
        return lines;
    }
}

public struct RectangleF
{
    public float X, Y, Width, Height;
    public RectangleF(float x, float y, float w, float h) { X = x; Y = y; Width = w; Height = h; }
    public float Right => X + Width;
    public float Bottom => Y + Height;
    public Vector2 Center => new(X + Width / 2, Y + Height / 2);
    public bool Contains(Point p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;
    public RectangleF Inflate(float d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);
}

/// <summary>System clipboard through SDL2 (shipped with MonoGame DesktopGL).</summary>
public static class Clipboard
{
    // SDL2's file name differs per OS; map the "SDL2" import name to the right one.
    static Clipboard()
    {
        NativeLibrary.SetDllImportResolver(typeof(Clipboard).Assembly, (name, assembly, path) =>
        {
            if (name != "SDL2") return IntPtr.Zero;
            string[] candidates = OperatingSystem.IsWindows() ? new[] { "SDL2.dll" }
                : OperatingSystem.IsMacOS() ? new[] { "libSDL2-2.0.0.dylib", "libSDL2.dylib" }
                : new[] { "libSDL2-2.0.so.0", "libSDL2.so" };
            foreach (var candidate in candidates)
                if (NativeLibrary.TryLoad(candidate, assembly, path, out var handle)) return handle;
            return IntPtr.Zero;
        });
    }

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr SDL_GetClipboardText();

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern int SDL_SetClipboardText([MarshalAs(UnmanagedType.LPUTF8Str)] string text);

    [DllImport("SDL2", CallingConvention = CallingConvention.Cdecl)]
    private static extern void SDL_free(IntPtr mem);

    public static string Get()
    {
        try
        {
            var p = SDL_GetClipboardText();
            if (p == IntPtr.Zero) return "";
            var s = Marshal.PtrToStringUTF8(p) ?? "";
            SDL_free(p);
            return s;
        }
        catch
        {
            return "";
        }
    }

    public static bool Set(string text)
    {
        try { return SDL_SetClipboardText(text) == 0; }
        catch { return false; }
    }
}
