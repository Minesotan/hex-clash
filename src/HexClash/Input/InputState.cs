using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace HexClash.Input;

/// <summary>
/// Unified mouse / keyboard / gamepad input with edge detection and key-repeat for navigation.
/// "Confirm", "Back" and "Dir" map to sensible keys and buttons on every device.
/// </summary>
public sealed class InputState
{
    private KeyboardState _k, _pk;
    private MouseState _m, _pm;
    private GamePadState _g, _pg;
    private readonly List<char> _typed = new();
    private readonly List<char> _typedBuffer = new();

    private Point _heldDir;
    private double _heldSince, _lastRepeat;

    public Point Mouse => _m.Position;
    public bool MouseMoved { get; private set; }
    public bool Click { get; private set; }
    public bool RightClick { get; private set; }
    /// <summary>True when the mouse was the last device used (hides keyboard/gamepad focus cursors).</summary>
    public bool UsingPointer { get; private set; } = true;
    /// <summary>Navigation direction this frame (with auto-repeat), or (0,0).</summary>
    public Point Dir { get; private set; }

    public bool Confirm => Pressed(Keys.Enter) || Pressed(Keys.Space) || Pressed(Buttons.A);
    public bool Back => Pressed(Keys.Escape) || Pressed(Buttons.B) || Pressed(Buttons.Back);
    public bool Pause => Pressed(Keys.Escape) || Pressed(Buttons.Start);
    public bool Ctrl => _k.IsKeyDown(Keys.LeftControl) || _k.IsKeyDown(Keys.RightControl);
    public bool Alt => _k.IsKeyDown(Keys.LeftAlt) || _k.IsKeyDown(Keys.RightAlt);

    /// <summary>Printable characters typed this frame (for text fields).</summary>
    public IReadOnlyList<char> Typed => _typed;

    /// <summary>Hooked to GameWindow.TextInput.</summary>
    public void OnTextInput(char c)
    {
        if (!char.IsControl(c)) _typedBuffer.Add(c);
    }

    public bool Pressed(Keys key) => _k.IsKeyDown(key) && !_pk.IsKeyDown(key);
    public bool Pressed(Buttons b) => _g.IsButtonDown(b) && !_pg.IsButtonDown(b);

    public void Update(bool windowActive, double nowMs)
    {
        _pk = _k; _pm = _m; _pg = _g;
        _k = windowActive ? Keyboard.GetState() : default;
        _m = Microsoft.Xna.Framework.Input.Mouse.GetState();
        _g = windowActive ? GamePad.GetState(PlayerIndex.One) : default;

        _typed.Clear();
        _typed.AddRange(_typedBuffer);
        _typedBuffer.Clear();

        MouseMoved = _m.Position != _pm.Position;
        Click = windowActive && _m.LeftButton == ButtonState.Pressed && _pm.LeftButton == ButtonState.Released;
        RightClick = windowActive && _m.RightButton == ButtonState.Pressed && _pm.RightButton == ButtonState.Released;
        if (MouseMoved || Click) UsingPointer = true;

        // Navigation: arrows, d-pad, left stick.
        var raw = Point.Zero;
        if (_k.IsKeyDown(Keys.Left) || _g.IsButtonDown(Buttons.DPadLeft) || _g.ThumbSticks.Left.X < -0.5f) raw.X = -1;
        if (_k.IsKeyDown(Keys.Right) || _g.IsButtonDown(Buttons.DPadRight) || _g.ThumbSticks.Left.X > 0.5f) raw.X = 1;
        if (_k.IsKeyDown(Keys.Up) || _g.IsButtonDown(Buttons.DPadUp) || _g.ThumbSticks.Left.Y > 0.5f) raw.Y = -1;
        if (_k.IsKeyDown(Keys.Down) || _g.IsButtonDown(Buttons.DPadDown) || _g.ThumbSticks.Left.Y < -0.5f) raw.Y = 1;

        Dir = Point.Zero;
        if (raw != _heldDir)
        {
            _heldDir = raw;
            _heldSince = _lastRepeat = nowMs;
            Dir = raw;
        }
        else if (raw != Point.Zero && nowMs - _heldSince > 380 && nowMs - _lastRepeat > 110)
        {
            _lastRepeat = nowMs;
            Dir = raw;
        }

        if (Dir != Point.Zero || Confirm || Pressed(Buttons.B) || Pressed(Buttons.Start)) UsingPointer = false;
    }
}
