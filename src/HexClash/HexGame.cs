using HexClash.Audio;
using HexClash.Gfx;
using HexClash.Input;
using HexClash.Screens;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace HexClash;

public sealed class HexGame : Game
{
    /// <summary>Working title. Rename the game here (window title, menus, side panel).</summary>
    public const string Title = "Hex Clash";

    private readonly GraphicsDeviceManager _graphics;
    private Screen? _screen;
    private bool _resizing;

    public SpriteBatch Batch { get; private set; } = null!;
    public Textures Tex { get; private set; } = null!;
    public Fonts Fonts { get; private set; } = null!;
    public SoundBank Sound { get; private set; } = null!;
    public Settings Settings { get; private set; } = new();
    public InputState Input { get; } = new();

    public int Width => GraphicsDevice.Viewport.Width;
    public int Height => GraphicsDevice.Viewport.Height;
    /// <summary>UI scale relative to a 1280x800 layout.</summary>
    public float Scale => MathF.Max(0.45f, MathF.Min(Width / 1280f, Height / 800f));
    public double NowMs { get; private set; }

    public string PlayerName
    {
        get
        {
            var n = Environment.UserName;
            return string.IsNullOrWhiteSpace(n) ? "Player" : n.Length > 20 ? n[..20] : n;
        }
    }

    public HexGame(bool multisample = true)
    {
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1280,
            PreferredBackBufferHeight = 800,
            PreferMultiSampling = multisample,
            SynchronizeWithVerticalRetrace = true,
            HardwareModeSwitch = false, // borderless fullscreen
        };
        IsMouseVisible = true;
        IsFixedTimeStep = false;
        Window.AllowUserResizing = true;
        Window.Title = Title;
    }

    protected override void Initialize()
    {
        Settings = Settings.Load();
        Window.TextInput += (_, e) => Input.OnTextInput(e.Character);
        Window.ClientSizeChanged += OnClientSizeChanged;
        base.Initialize();
        if (Settings.Fullscreen) SetFullscreen(true);
        else SetWindowedDefaultSize();
    }

    protected override void LoadContent()
    {
        Batch = new SpriteBatch(GraphicsDevice);
        Tex = new Textures(GraphicsDevice);
        Fonts = new Fonts();
        Sound = new SoundBank();
        ApplyAudioSettings();
        SetScreen(Menus.MainMenu(this));
        DebugStart(Environment.GetEnvironmentVariable("HEXCLASH_DEBUG"));
    }

    /// <summary>
    /// Developer shortcut: HEXCLASH_DEBUG=computer | local | host | join:ADDRESS | howto | settings | online
    /// opens that screen directly (used for automated screenshots and two-instance network tests).
    /// </summary>
    private void DebugStart(string? mode)
    {
        if (string.IsNullOrEmpty(mode)) return;
        switch (mode.Split(':')[0])
        {
            case "computer": SetScreen(GameScreen.VsComputer(this, 3, Piece.Ember)); break;
            case "local": SetScreen(GameScreen.Local(this)); break;
            case "showcase-select":
            case "showcase-over":
            {
                var gs = GameScreen.VsComputer(this, 2, Piece.Ember);
                SetScreen(gs);
                int plies = mode.Split(':') is { Length: > 1 } parts && int.TryParse(parts[1], out var p) ? p : 16;
                gs.DebugShowcase(plies, toEnd: mode.StartsWith("showcase-over"));
                break;
            }
            case "join-screen":
                SetScreen(Menus.Online(this));
                break;
            case "online": SetScreen(Menus.Online(this)); break;
            case "howto": SetScreen(Menus.HowTo(this)); break;
            case "settings": SetScreen(Menus.Settings(this, () => Menus.MainMenu(this))); break;
            case "host":
            {
                var session = Net.DirectSession.Host();
                SetScreen(new LobbyScreen(this, new Net.NetLink(session, PlayerName + "-host"), Net.DirectSession.DefaultPort, new Net.PortMapper(Net.DirectSession.DefaultPort)));
                break;
            }
            case "join":
            {
                var (host, port) = Net.DirectSession.ParseAddress(mode["join:".Length..]);
                SetScreen(new LobbyScreen(this, new Net.NetLink(Net.DirectSession.Join(host, port), PlayerName + "-guest"), port, null));
                break;
            }
        }
    }

    protected override void UnloadContent()
    {
        _screen?.Leave();
        _screen = null;
        Settings.Save();
        Sound.Dispose();
        Fonts.Dispose();
        Tex.Dispose();
        Batch.Dispose();
    }

    public void SetScreen(Screen next)
    {
        _screen?.Leave();
        _screen = next;
        next.Enter();
    }

    public void ApplyAudioSettings()
    {
        Sound.Enabled = Settings.Sound;
        Sound.Volume = Settings.Volume;
    }

    public void SetFullscreen(bool on)
    {
        Settings.Fullscreen = on;
        Settings.Save();
        _resizing = true;
        if (on)
        {
            var mode = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
            _graphics.PreferredBackBufferWidth = mode.Width;
            _graphics.PreferredBackBufferHeight = mode.Height;
            _graphics.IsFullScreen = true;
        }
        else
        {
            _graphics.IsFullScreen = false;
            _resizing = false;
            SetWindowedDefaultSize();
            return;
        }
        _graphics.ApplyChanges();
        _resizing = false;
    }

    /// <summary>A 16:10 window covering ~75% of the screen, centred (crisp on high-DPI displays).</summary>
    private void SetWindowedDefaultSize()
    {
        var mode = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
        int h = (int)(mode.Height * 0.75f);
        int w = Math.Min((int)(h * 1.6f), (int)(mode.Width * 0.9f));
        h = Math.Min(h, (int)(w / 1.6f) + 1);
        _resizing = true;
        _graphics.PreferredBackBufferWidth = Math.Max(960, w);
        _graphics.PreferredBackBufferHeight = Math.Max(600, h);
        _graphics.ApplyChanges();
        Window.Position = new Point((mode.Width - _graphics.PreferredBackBufferWidth) / 2,
                                    (mode.Height - _graphics.PreferredBackBufferHeight) / 2);
        _resizing = false;
    }

    private void OnClientSizeChanged(object? sender, EventArgs e)
    {
        if (_resizing || _graphics.IsFullScreen) return;
        var bounds = Window.ClientBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0) return; // minimised
        _resizing = true;
        _graphics.PreferredBackBufferWidth = bounds.Width;
        _graphics.PreferredBackBufferHeight = bounds.Height;
        _graphics.ApplyChanges();
        _resizing = false;
    }

    protected override void Update(GameTime gameTime)
    {
        NowMs = gameTime.TotalGameTime.TotalMilliseconds;
        Input.Update(IsActive, NowMs);

        if (Input.Pressed(Keys.F11) || (Input.Alt && Input.Pressed(Keys.Enter)))
            SetFullscreen(!Settings.Fullscreen);
        else
            _screen?.Update();

        Sound.Update();
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);
        Batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, null, RasterizerState.CullNone);
        Batch.Draw(Tex.Background, new Rectangle(0, 0, Width, Height), Color.White);
        _screen?.Draw();
        Batch.End();
        DebugCaptureFrame();
        base.Draw(gameTime);
    }

    /// <summary>
    /// Developer switch HEXCLASH_SCREENSHOT=path.png: saves the rendered frame ~3 s after start
    /// (platform-independent, used to verify rendering on Linux/VMs).
    /// </summary>
    private static readonly string? DebugScreenshotPath = Environment.GetEnvironmentVariable("HEXCLASH_SCREENSHOT");
    private bool _debugCaptured;

    private void DebugCaptureFrame()
    {
        if (DebugScreenshotPath == null || _debugCaptured || NowMs < 3000) return;
        _debugCaptured = true;
        try
        {
            int w = GraphicsDevice.PresentationParameters.BackBufferWidth;
            int h = GraphicsDevice.PresentationParameters.BackBufferHeight;
            var pixels = new Color[w * h];
            GraphicsDevice.GetBackBufferData(pixels);
            using var tex = new Texture2D(GraphicsDevice, w, h);
            tex.SetData(pixels);
            using var file = File.Create(DebugScreenshotPath);
            tex.SaveAsPng(file, w, h);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Screenshot failed: " + ex.Message);
        }
    }
}
