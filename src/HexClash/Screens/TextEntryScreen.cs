using HexClash.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace HexClash.Screens;

/// <summary>Single-line text field (keyboard typing + Ctrl+V paste) with OK / Back buttons.</summary>
public sealed class TextEntryScreen : Screen
{
    private readonly string _title, _prompt;
    private readonly Func<char, bool> _allowed;
    private readonly int _maxLength;
    private readonly Action<string> _onAccept;
    private readonly Action _onBack;
    private readonly ButtonList _buttons = new();
    private string _text;

    public TextEntryScreen(HexGame game, string title, string prompt, string initial,
                           Func<char, bool> allowed, int maxLength, Action<string> onAccept, Action onBack) : base(game)
    {
        _title = title;
        _prompt = prompt;
        _text = initial;
        _allowed = allowed;
        _maxLength = maxLength;
        _onAccept = onAccept;
        _onBack = onBack;
        _buttons.Add("Connect", Accept, () => _text.Trim().Length > 0);
        _buttons.Add("Back", _onBack);
    }

    private void Accept()
    {
        if (_text.Trim().Length > 0) _onAccept(_text.Trim());
    }

    private void Layout()
    {
        float s = G.Scale;
        _buttons.Layout(new Vector2(G.Width / 2f, G.Height * 0.12f + 330 * s), 480 * s, 58 * s, 14 * s);
    }

    public override void Update()
    {
        var input = G.Input;

        foreach (char c in input.Typed)
            if (_text.Length < _maxLength && _allowed(c)) _text += c;

        if (input.Pressed(Keys.Back) && _text.Length > 0) _text = _text[..^1];
        if (input.Ctrl && input.Pressed(Keys.V))
            foreach (char c in Clipboard.Get().Trim())
                if (_text.Length < _maxLength && _allowed(c)) _text += c;

        if (input.Pressed(Keys.Enter)) { G.Sound.Play(Sfx.Click); Accept(); return; }
        if (input.Back) { G.Sound.Play(Sfx.Deselect); _onBack(); return; }

        Layout();
        // Space is a valid character in some fields, so only buttons react to gamepad/mouse here.
        if (!input.Pressed(Keys.Space)) _buttons.Update(G);
    }

    public override void Draw()
    {
        var b = G.Batch;
        float s = G.Scale, cx = G.Width / 2f, y = G.Height * 0.12f;

        Ui.Text(b, G.Fonts.Bold(60 * s), _title, new Vector2(cx, y), Palette.Text, 0.5f);
        y += 90 * s;
        Ui.Text(b, G.Fonts.Medium(24 * s), _prompt, new Vector2(cx, y), Palette.Dim, 0.5f);
        y += 50 * s;

        var field = new RectangleF(cx - 300 * s, y, 600 * s, 70 * s);
        Ui.Panel(b, G.Tex, field, new Color(10, 14, 24), 12 * s);
        Ui.Panel(b, G.Tex, field, Palette.Accent * 0.8f, 12 * s, outline: true);

        bool caret = (int)(G.NowMs / 500) % 2 == 0;
        var font = G.Fonts.Semi(34 * s);
        Ui.Text(b, font, _text + (caret ? "|" : " "), field.Center, Palette.Text, 0.5f, 0.55f);

        Ui.Text(b, G.Fonts.Medium(19 * s), "Type or paste (Ctrl+V)  ·  Enter to confirm  ·  Esc to go back",
                new Vector2(cx, field.Bottom + 14 * s), Palette.Dim, 0.5f);

        Layout();
        _buttons.Draw(G);
    }
}
