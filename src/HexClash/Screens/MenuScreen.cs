using HexClash.UI;
using Microsoft.Xna.Framework;

namespace HexClash.Screens;

/// <summary>Title + optional subtitle/body text + a list of buttons.</summary>
public class MenuScreen : Screen
{
    public string Title { get; set; }
    public Func<string>? Subtitle { get; set; }
    public Func<string>? Body { get; set; }
    public ButtonList Buttons { get; } = new();
    public Action? OnBack { get; set; }

    private float _bodyHeight;

    public MenuScreen(HexGame game, string title) : base(game) => Title = title;

    private void Layout()
    {
        float s = G.Scale;
        float top = G.Height * 0.12f + 150 * s + _bodyHeight;
        Buttons.Layout(new Vector2(G.Width / 2f, top), 480 * s, 58 * s, 14 * s);
    }

    public override void Update()
    {
        Layout();
        if (Buttons.Update(G)) return;
        if (G.Input.Back && OnBack != null)
        {
            G.Sound.Play(Sfx.Deselect);
            OnBack();
        }
    }

    public override void Draw()
    {
        var b = G.Batch;
        float s = G.Scale, cx = G.Width / 2f, y = G.Height * 0.12f;

        Ui.Text(b, G.Fonts.Bold(78 * s), Title.ToUpperInvariant(), new Vector2(cx, y), Palette.Text, 0.5f);
        y += 88 * s;
        if (Subtitle != null)
            Ui.Text(b, G.Fonts.Medium(24 * s), Subtitle(), new Vector2(cx, y), Palette.Dim, 0.5f);
        y += 52 * s;

        _bodyHeight = 0;
        if (Body != null)
        {
            float w = MathF.Min(820 * s, G.Width - 60 * s);
            _bodyHeight = Ui.Paragraph(b, G.Fonts.Medium(23 * s), Body(), new Vector2(cx - w / 2, y), w, Palette.Text, 0f) + 20 * s;
        }

        Layout();
        Buttons.Draw(G);
    }
}
