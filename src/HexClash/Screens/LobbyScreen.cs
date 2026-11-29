using HexClash.Net;
using HexClash.UI;
using Microsoft.Xna.Framework;

namespace HexClash.Screens;

/// <summary>Waits for the peer to connect and finish the handshake, then starts an online game.</summary>
public sealed class LobbyScreen : Screen
{
    private readonly NetLink _link;
    private readonly PortMapper? _portMapper;
    private readonly int _port;
    private readonly ButtonList _buttons = new();
    private readonly IReadOnlyList<string> _lanAddresses;
    private bool _handedOff;
    private string? _copiedText;
    private double _copiedAt;

    public LobbyScreen(HexGame game, NetLink link, int port, PortMapper? portMapper) : base(game)
    {
        _link = link;
        _port = port;
        _portMapper = portMapper;
        _lanAddresses = link.Session.IsHost ? DirectSession.LocalAddresses() : Array.Empty<string>();

        if (link.Session.IsHost)
        {
            _buttons.Add("Copy Internet Address", () => Copy(InternetAddress!),
                         () => InternetAddress != null);
            _buttons.Add("Copy LAN Address", () => Copy($"{_lanAddresses[0]}:{_port}"),
                         () => _lanAddresses.Count > 0);
        }
        _buttons.Add("Cancel", () => G.SetScreen(Menus.Online(G)));
    }

    private string? InternetAddress =>
        _portMapper is { State: PortMapper.MapState.Mapped, ExternalIp: { } ip } ? $"{ip}:{_port}" : null;

    private void Copy(string text)
    {
        _copiedText = Clipboard.Set(text) ? $"Copied {text}" : "Couldn't access the clipboard";
        _copiedAt = G.NowMs;
    }

    public override void Update()
    {
        _link.Update();

        if (_link.Ready && !_link.Closed)
        {
            if (_link.Session.IsHost)
            {
                _link.Send(new StartMsg(Piece.Ember));
                HandOff(Piece.Ember);
                return;
            }
            while (_link.TryReceive(out var msg))
            {
                if (msg is StartMsg start)
                {
                    HandOff(start.HostSide);
                    return;
                }
            }
        }

        float s = G.Scale;
        _buttons.Layout(new Vector2(G.Width / 2f, G.Height - 90 * s - _buttons.Items.Count * 72 * s), 480 * s, 58 * s, 14 * s);
        if (_buttons.Update(G)) return;
        if (G.Input.Back) G.SetScreen(Menus.Online(G));
    }

    private void HandOff(Piece hostSide)
    {
        _handedOff = true;
        G.Sound.Play(Sfx.Connect);
        G.SetScreen(GameScreen.Online(G, _link, hostSide, _portMapper));
    }

    public override void Leave()
    {
        if (_handedOff) return;
        _link.Dispose();
        _portMapper?.Dispose();
    }

    public override void Draw()
    {
        var b = G.Batch;
        float s = G.Scale, cx = G.Width / 2f, y = G.Height * 0.10f;
        bool host = _link.Session.IsHost;
        string dots = new('.', (int)(G.NowMs / 400) % 4);

        Ui.Text(b, G.Fonts.Bold(64 * s), host ? "Hosting a Game" : "Joining a Game", new Vector2(cx, y), Palette.Text, 0.5f);
        y += 90 * s;

        if (_link.Closed)
        {
            Ui.Text(b, G.Fonts.Semi(30 * s), "Connection failed", new Vector2(cx, y), Palette.Danger, 0.5f);
            y += 46 * s;
            Ui.Paragraph(b, G.Fonts.Medium(24 * s), _link.CloseReason, new Vector2(cx - 380 * s, y), 760 * s, Palette.Text, 0.5f);
        }
        else
        {
            string status = _link.Session.State == NetState.Connected ? "Connected! Starting game" : _link.Session.Status;
            Ui.Text(b, G.Fonts.Semi(28 * s), status + dots, new Vector2(cx, y), Palette.Accent, 0.5f);
            y += 60 * s;

            if (host) DrawHostInfo(cx, y, s);
        }

        if (_copiedText != null && G.NowMs - _copiedAt < 2500)
            Ui.Text(b, G.Fonts.Medium(22 * s), _copiedText, new Vector2(cx, G.Height - 50 * s), Palette.Accent, 0.5f);

        _buttons.Draw(G);
    }

    private void DrawHostInfo(float cx, float y, float s)
    {
        var b = G.Batch;
        var label = G.Fonts.Medium(22 * s);
        var big = G.Fonts.Bold(40 * s);
        var small = G.Fonts.Medium(20 * s);
        float w = MathF.Min(860 * s, G.Width - 40 * s);

        // Internet
        Ui.Text(b, label, "FRIENDS OVER THE INTERNET", new Vector2(cx, y), Palette.Dim, 0.5f);
        y += 30 * s;
        switch (_portMapper?.State)
        {
            case PortMapper.MapState.Mapped:
                Ui.Text(b, big, InternetAddress!, new Vector2(cx, y), Palette.Text, 0.5f);
                y += 50 * s;
                Ui.Text(b, small, "Your router opened the port automatically. Send this address to your friend.", new Vector2(cx, y), Palette.Grow, 0.5f);
                break;
            case PortMapper.MapState.Searching:
                Ui.Text(b, big, "Opening port" + new string('.', (int)(G.NowMs / 400) % 4), new Vector2(cx, y), Palette.Dim, 0.5f);
                y += 50 * s;
                break;
            default:
                y += Ui.Paragraph(b, small,
                    $"Your router didn't allow automatic setup. To play over the internet, forward UDP port {_port} to this PC in your router settings and share your public IP address (search \"what is my IP\"). Or both players can join the same virtual LAN app (e.g. ZeroTier, Tailscale) and use the LAN address below.",
                    new Vector2(cx - w / 2, y), w, Palette.Text, 0.5f);
                break;
        }
        y += 50 * s;

        // LAN
        Ui.Text(b, label, "SAME NETWORK (LAN / VIRTUAL LAN)", new Vector2(cx, y), Palette.Dim, 0.5f);
        y += 30 * s;
        string lan = _lanAddresses.Count == 0 ? "No network adapter found" : string.Join("   ", _lanAddresses.Take(3).Select(a => $"{a}:{_port}"));
        Ui.Text(b, G.Fonts.Semi(30 * s), lan, new Vector2(cx, y), Palette.Text, 0.5f);
    }
}
