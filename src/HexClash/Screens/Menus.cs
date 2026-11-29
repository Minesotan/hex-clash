using System.Net;
using HexClash.Net;

namespace HexClash.Screens;

/// <summary>Factories for the menu screens.</summary>
public static class Menus
{
    public static Screen MainMenu(HexGame g)
    {
        var m = new MenuScreen(g, HexGame.Title) { Subtitle = () => "Grow. Jump. Take over the board." };
        m.Buttons
            .Add("Play vs Computer", () => g.SetScreen(Computer(g)))
            .Add("Local 2 Players", () => g.SetScreen(GameScreen.Local(g)))
            .Add("Online Multiplayer", () => g.SetScreen(Online(g)))
            .Add("How to Play", () => g.SetScreen(HowTo(g)))
            .Add("Settings", () => g.SetScreen(Settings(g, () => MainMenu(g))))
            .Add("Quit", g.Exit);
        return m;
    }

    public static Screen Computer(HexGame g)
    {
        var st = g.Settings;
        var m = new MenuScreen(g, "Vs Computer") { Subtitle = () => "Ember always moves first.", OnBack = () => g.SetScreen(MainMenu(g)) };
        m.Buttons
            .AddAdjust(() => "Difficulty: " + (st.Difficulty switch { 1 => "Easy", 2 => "Medium", _ => "Hard" }),
                       d => st.Difficulty = (st.Difficulty - 1 + d + 3) % 3 + 1)
            .AddAdjust(() => st.PlayFirst ? "You play: Ember (first)" : "You play: Frost (second)",
                       _ => st.PlayFirst = !st.PlayFirst)
            .Add("Start", () => { st.Save(); g.SetScreen(GameScreen.VsComputer(g, st.Difficulty, st.PlayFirst ? Piece.Ember : Piece.Frost)); })
            .Add("Back", () => g.SetScreen(MainMenu(g)));
        m.Buttons.Selected = 2;
        return m;
    }

    public static Screen Online(HexGame g)
    {
        var m = new MenuScreen(g, "Online")
        {
            Subtitle = () => "Peer-to-peer: one player hosts, the other connects to their address.",
            OnBack = () => g.SetScreen(MainMenu(g)),
        };
        m.Buttons
            .Add("Host a Game", () => HostDirect(g))
            .Add("Join a Game", () => g.SetScreen(JoinDirect(g)))
            .Add("Back", () => g.SetScreen(MainMenu(g)));
        return m;
    }

    private static void HostDirect(HexGame g)
    {
        int port = DirectSession.DefaultPort;
        var session = DirectSession.Host(port);
        var mapper = session.State == NetState.Closed ? null : new PortMapper(port);
        g.SetScreen(new LobbyScreen(g, new NetLink(session, g.PlayerName), port, mapper));
    }

    private static Screen JoinDirect(HexGame g) => new TextEntryScreen(g,
        "Join a Game",
        "Enter the host's address (for example 203.0.113.5 or 192.168.1.20:27960)",
        g.Settings.LastAddress,
        c => char.IsLetterOrDigit(c) || c is '.' or ':' or '-' or '[' or ']',
        64,
        text =>
        {
            g.Settings.LastAddress = text;
            g.Settings.Save();
            var (host, port) = DirectSession.ParseAddress(text);
            g.SetScreen(new LobbyScreen(g, new NetLink(DirectSession.Join(host, port), g.PlayerName), port, null));
        },
        () => g.SetScreen(Online(g)));

    public static Screen Settings(HexGame g, Func<Screen> back)
    {
        var st = g.Settings;
        void Done() { st.Save(); g.SetScreen(back()); }
        var m = new MenuScreen(g, "Settings") { OnBack = Done };
        m.Buttons
            .AddAdjust(() => "Fullscreen: " + (st.Fullscreen ? "On" : "Off"), _ => g.SetFullscreen(!st.Fullscreen))
            .AddAdjust(() => "Sound: " + (st.Sound ? "On" : "Off"), _ => { st.Sound = !st.Sound; g.ApplyAudioSettings(); })
            .AddAdjust(() => $"Volume: {(int)MathF.Round(st.Volume * 100)}%", d =>
            {
                st.Volume = Math.Clamp(MathF.Round(st.Volume * 10 + d) / 10f, 0f, 1f);
                g.ApplyAudioSettings();
            }, () => st.Sound)
            .Add("Back", Done);
        return m;
    }

    public static Screen HowTo(HexGame g)
    {
        var m = new MenuScreen(g, "How to Play")
        {
            Body = () =>
                "Take turns moving one of your pieces. Click a piece, then a highlighted cell:\n" +
                "GREEN cells are 1 step away: GROW - a copy of your piece appears there.\n" +
                "AMBER cells are 2 steps away: JUMP - your piece moves there, leaving its old cell empty.\n" +
                "Every enemy piece touching the cell you land on flips to your colour.\n" +
                "If a player has no legal move, the other player claims every empty cell.\n" +
                "When the board is full, whoever owns the most cells wins.\n\n" +
                "Controls: mouse, or arrows / d-pad to move the cursor, Enter / A to select, Esc / B to cancel. " +
                "Esc / Start opens the menu during a game. F11 or Alt+Enter toggles fullscreen.",
            OnBack = () => g.SetScreen(MainMenu(g)),
        };
        m.Buttons.Add("Back", () => g.SetScreen(MainMenu(g)));
        return m;
    }
}
