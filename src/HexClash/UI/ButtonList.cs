using Microsoft.Xna.Framework;

namespace HexClash.UI;

/// <summary>
/// A vertical list of buttons usable with mouse, keyboard and gamepad.
/// Items may be "adjustable" (left/right changes a value, e.g. difficulty or volume).
/// </summary>
public sealed class ButtonList
{
    public sealed class Item
    {
        public required Func<string> Label { get; init; }
        public Action? OnActivate { get; init; }
        public Action<int>? OnAdjust { get; init; }
        public Func<bool> Enabled { get; init; } = () => true;
        public bool IsAdjustable => OnAdjust != null;
    }

    private readonly List<Item> _items = new();
    private RectangleF[] _rects = Array.Empty<RectangleF>();
    private float _height;

    public int Selected { get; set; }
    public IReadOnlyList<Item> Items => _items;

    public ButtonList Add(string label, Action? onActivate, Func<bool>? enabled = null) =>
        Add(() => label, onActivate, enabled);

    public ButtonList Add(Func<string> label, Action? onActivate, Func<bool>? enabled = null)
    {
        _items.Add(new Item { Label = label, OnActivate = onActivate, Enabled = enabled ?? (() => true) });
        return this;
    }

    public ButtonList AddAdjust(Func<string> label, Action<int> onAdjust, Func<bool>? enabled = null)
    {
        _items.Add(new Item { Label = label, OnAdjust = onAdjust, Enabled = enabled ?? (() => true) });
        return this;
    }

    public void Clear()
    {
        _items.Clear();
        Selected = 0;
    }

    public float Height => _height;

    public void Layout(Vector2 topCenter, float width, float height, float gap)
    {
        _rects = new RectangleF[_items.Count];
        for (int i = 0; i < _items.Count; i++)
            _rects[i] = new RectangleF(topCenter.X - width / 2, topCenter.Y + i * (height + gap), width, height);
        _height = _items.Count == 0 ? 0 : _items.Count * (height + gap) - gap;
        FixSelection(1);
    }

    private void FixSelection(int step)
    {
        if (_items.Count == 0) return;
        Selected = Math.Clamp(Selected, 0, _items.Count - 1);
        for (int n = 0; n < _items.Count && !_items[Selected].Enabled(); n++)
            Selected = (Selected + step + _items.Count) % _items.Count;
    }

    /// <summary>Processes input. Returns true if a button was activated or adjusted.</summary>
    public bool Update(HexGame g)
    {
        var input = g.Input;
        if (_items.Count == 0 || _rects.Length != _items.Count) return false;

        if (input.MouseMoved || input.Click)
        {
            for (int i = 0; i < _rects.Length; i++)
            {
                if (!_rects[i].Contains(input.Mouse) || !_items[i].Enabled()) continue;
                if (Selected != i && input.MouseMoved) Selected = i;
                if (input.Click)
                {
                    Selected = i;
                    var item = _items[i];
                    if (item.IsAdjustable)
                        Adjust(g, item, input.Mouse.X < _rects[i].Center.X ? -1 : 1);
                    else
                        Activate(g, item);
                    return true;
                }
            }
        }

        if (input.Dir.Y != 0)
        {
            int before = Selected;
            Selected = (Selected + input.Dir.Y + _items.Count) % _items.Count;
            FixSelection(input.Dir.Y);
            if (Selected != before) g.Sound.Play(Sfx.Click, 0, 0.6f);
        }

        var sel = _items[Selected];
        if (input.Dir.X != 0 && sel.IsAdjustable && sel.Enabled())
        {
            Adjust(g, sel, input.Dir.X);
            return true;
        }

        if (input.Confirm && sel.Enabled())
        {
            if (sel.IsAdjustable) Adjust(g, sel, 1);
            else Activate(g, sel);
            return true;
        }
        return false;
    }

    private static void Activate(HexGame g, Item item)
    {
        g.Sound.Play(Sfx.Click);
        item.OnActivate?.Invoke();
    }

    private static void Adjust(HexGame g, Item item, int delta)
    {
        g.Sound.Play(Sfx.Click);
        item.OnAdjust!(delta);
    }

    public void Draw(HexGame g)
    {
        var b = g.Batch;
        float s = g.Scale;
        var font = g.Fonts.Semi(26 * s);
        for (int i = 0; i < _rects.Length && i < _items.Count; i++)
        {
            var r = _rects[i];
            var item = _items[i];
            bool enabled = item.Enabled();
            bool hot = i == Selected && enabled;

            Ui.Panel(b, g.Tex, r, enabled ? (hot ? Palette.ButtonHot : Palette.Button) : Palette.Button * 0.5f, 12 * s);
            if (hot) Ui.Panel(b, g.Tex, r, Palette.Accent * 0.9f, 12 * s, outline: true);

            string label = item.Label();
            if (item.IsAdjustable) label = "<   " + label + "   >";
            Ui.Text(b, font, label, r.Center, enabled ? Palette.Text : Palette.Dim * 0.6f, 0.5f, 0.55f);
        }
    }
}
