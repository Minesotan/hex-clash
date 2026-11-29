using HexClash.Gfx;
using HexClash.Net;
using HexClash.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace HexClash.Screens;

/// <summary>The board: local vs-computer, local two-player, and online peer-to-peer games.</summary>
public sealed class GameScreen : Screen
{
    private enum Mode { Computer, Local, Online }

    private const float Sqrt3 = 1.7320508f;
    private const double AnimMs = 320;
    private const int ConvertDelayMs = 110, JumpLandMs = 180, FlipStaggerMs = 75;
    private const int AiMinThinkMs = 550;

    private readonly Mode _mode;
    private readonly int _difficulty;
    private readonly Piece _humanSide;

    // Online
    private readonly NetLink? _link;
    private readonly PortMapper? _portMapper;
    private Piece _hostSide, _localSide;
    private bool _localRematch, _remoteRematch;
    private string? _netError;

    private Match _match = new();
    private Piece? _resigned;
    private double _resultAt = double.MaxValue;

    // Interaction
    private int? _selected;
    private readonly HashSet<int> _cloneTargets = new(), _jumpTargets = new();
    private int? _hover;
    private int _cursor;
    private int _lastFrom = -1, _lastTo = -1;

    // Animation: cell -> (start time, piece shown before the change)
    private readonly Dictionary<int, (double Start, Piece From)> _anim = new();

    // AI
    private Task<Move?>? _aiTask;
    private double _aiStarted;

    // Overlays
    private bool _paused;
    private readonly ButtonList _pauseMenu = new();
    private readonly ButtonList _overMenu = new();
    private RectangleF _overlayRect;

    // Layout
    private float _hexSize;
    private Vector2 _origin;
    private float _panelW;

    private GameScreen(HexGame game, Mode mode, int difficulty = 0, Piece humanSide = Piece.Ember,
                       NetLink? link = null, Piece hostSide = Piece.Ember, PortMapper? portMapper = null) : base(game)
    {
        _mode = mode;
        _difficulty = difficulty;
        _humanSide = humanSide;
        _link = link;
        _portMapper = portMapper;
        _hostSide = hostSide;
        _localSide = link == null ? Piece.Ember : (link.Session.IsHost ? hostSide : hostSide.Opponent());
        _cursor = Board.IndexOf[new Hex(0, 4)];
        BuildMenus();
    }

    public static GameScreen VsComputer(HexGame g, int difficulty, Piece humanSide) => new(g, Mode.Computer, difficulty, humanSide);
    public static GameScreen Local(HexGame g) => new(g, Mode.Local);
    public static GameScreen Online(HexGame g, NetLink link, Piece hostSide, PortMapper? portMapper) =>
        new(g, Mode.Online, link: link, hostSide: hostSide, portMapper: portMapper);

    // =====================================================================
    // Lifecycle
    // =====================================================================

    public override void Enter() => ResetBoard(playSound: _mode != Mode.Online); // online plays "connect" instead

    public override void Leave()
    {
        G.Sound.CancelPending();
        _link?.Dispose();
        _portMapper?.Dispose();
    }

    private void ResetBoard(bool playSound = true)
    {
        _match = new Match();
        _resigned = null;
        _resultAt = double.MaxValue;
        _aiTask = null;
        _anim.Clear();
        _lastFrom = _lastTo = -1;
        _paused = false;
        _overMenu.Selected = 0;
        ClearSelection();

        for (int i = 0; i < Board.Cells.Length; i++)
            if (_match.Board[i] != Piece.Empty) _anim[i] = (G.NowMs + 150 + i * 4, Piece.Empty);

        if (playSound) G.Sound.Play(Sfx.Start);
    }

    private void BuildMenus()
    {
        _pauseMenu.Add("Resume", () => _paused = false);
        if (_mode != Mode.Online)
        {
            _pauseMenu.Add("Undo Move", () => { Undo(); _paused = false; }, () => CanUndo);
            _pauseMenu.Add("Restart", () => ResetBoard());
        }
        else
        {
            _pauseMenu.Add("Resign", Resign, () => !IsOver && _netError == null);
        }
        _pauseMenu.AddAdjust(() => "Sound: " + (G.Settings.Sound ? "On" : "Off"), _ =>
        {
            G.Settings.Sound = !G.Settings.Sound;
            G.ApplyAudioSettings();
            G.Settings.Save();
        });
        _pauseMenu.Add("Main Menu", () => G.SetScreen(Menus.MainMenu(G)));

        if (_mode == Mode.Online)
        {
            _overMenu.Add(() => _localRematch ? "Waiting for opponent..." : _remoteRematch ? "Accept Rematch" : "Rematch",
                          RequestRematch, () => !_localRematch && _netError == null);
        }
        else
        {
            _overMenu.Add("Play Again", () => ResetBoard());
        }
        _overMenu.Add("Main Menu", () => G.SetScreen(Menus.MainMenu(G)));
    }

    // =====================================================================
    // State helpers
    // =====================================================================

    private bool IsOver => _match.IsOver || _resigned != null;

    private Piece? Winner => _resigned is Piece r ? r.Opponent() : _match.Winner;

    /// <summary>The side the local player cares about (null in hot-seat mode).</summary>
    private Piece? Perspective => _mode switch
    {
        Mode.Computer => _humanSide,
        Mode.Online => _localSide,
        _ => null,
    };

    private bool CanAct => !IsOver && !_paused && _netError == null && _mode switch
    {
        Mode.Computer => _match.Turn == _humanSide,
        Mode.Online => _match.Turn == _localSide,
        _ => true,
    };

    private bool CanUndo => _mode != Mode.Online && _match.CanUndo;

    // =====================================================================
    // Update
    // =====================================================================

    public override void Update()
    {
        var input = G.Input;
        Layout();
        PruneAnimations();

        if (_mode == Mode.Online) PumpNetwork();
        if (_mode == Mode.Computer) UpdateAi();
        if (DebugAutoPlay && _mode == Mode.Online) AutoPlayStep();

        if (_paused)
        {
            LayoutOverlay(_pauseMenu, 1);
            if (_pauseMenu.Update(G)) return;
            if (input.Pause || input.Back) { _paused = false; G.Sound.Play(Sfx.Deselect); }
            return;
        }

        bool showResult = (IsOver && G.NowMs >= _resultAt) || _netError != null;
        if (showResult)
        {
            LayoutOverlay(_overMenu, 2);
            if (_overMenu.Update(G)) return;
            if (input.Pause) { _paused = true; G.Sound.Play(Sfx.Click); }
            return;
        }

        if (input.Pause)
        {
            if (_selected != null && input.Pressed(Keys.Escape)) DropSelection();
            else { _paused = true; _pauseMenu.Selected = 0; G.Sound.Play(Sfx.Click); }
            return;
        }

        if (input.Ctrl && input.Pressed(Keys.Z) && CanUndo) { Undo(); return; }

        // Cursor movement (mouse hover or keyboard/gamepad navigation).
        if (input.MouseMoved)
        {
            _hover = HitTest(input.Mouse);
            if (_hover is int h) _cursor = h;
        }
        if (input.Dir != Point.Zero) _cursor = Navigate(_cursor, input.Dir);

        if (!CanAct) return;

        if (input.Click) ActivateCell(HitTest(input.Mouse));
        else if (input.Confirm) ActivateCell(_cursor);
        else if (input.RightClick || input.Pressed(Buttons.B)) DropSelection();
    }

    private void ActivateCell(int? hit)
    {
        if (hit is not int c) { DropSelection(); return; }
        var board = _match.Board;

        if (board[c] == _match.Turn)
        {
            if (_selected == c) DropSelection();
            else { Select(c); G.Sound.Play(Sfx.Select); }
            return;
        }

        if (_selected is int s && board[c] == Piece.Empty)
        {
            if (_cloneTargets.Contains(c)) { ApplyMove(new Move(s, c, false), remote: false); return; }
            if (_jumpTargets.Contains(c)) { ApplyMove(new Move(s, c, true), remote: false); return; }
        }

        G.Sound.Play(Sfx.Invalid);
        ClearSelection();
    }

    private void Select(int cell)
    {
        _selected = cell;
        _cloneTargets.Clear();
        _jumpTargets.Clear();
        foreach (int j in Board.Adjacent[cell]) if (_match.Board[j] == Piece.Empty) _cloneTargets.Add(j);
        foreach (int j in Board.JumpRing[cell]) if (_match.Board[j] == Piece.Empty) _jumpTargets.Add(j);
    }

    private void ClearSelection()
    {
        _selected = null;
        _cloneTargets.Clear();
        _jumpTargets.Clear();
    }

    private void DropSelection()
    {
        if (_selected != null) G.Sound.Play(Sfx.Deselect);
        ClearSelection();
    }

    private void ApplyMove(Move m, bool remote)
    {
        int ply = _match.Ply;
        var result = _match.Play(m);
        if (_mode == Mode.Online && !remote) _link!.Send(new MoveMsg(ply, m));

        double now = G.NowMs;
        _anim.Remove(m.From);
        _anim[m.To] = (now + (m.IsJump ? JumpLandMs : 0), Piece.Empty);
        G.Sound.Play(m.IsJump ? Sfx.Jump : Sfx.Grow);

        // Captured pieces flip one after another with rising chimes.
        int land = m.IsJump ? 200 : ConvertDelayMs;
        for (int i = 0; i < result.Converted.Count; i++)
        {
            int delay = land + i * FlipStaggerMs;
            _anim[result.Converted[i]] = (now + delay, result.Player.Opponent());
            G.Sound.PlayFlip(i, delay);
        }
        int endDelay = land + result.Converted.Count * FlipStaggerMs + 250;

        if (result.Filled.Count > 0)
        {
            for (int i = 0; i < result.Filled.Count; i++) _anim[result.Filled[i]] = (now + endDelay + i * 25, Piece.Empty);
            G.Sound.Play(Sfx.Claim, endDelay);
            endDelay += result.Filled.Count * 25 + 500;
        }

        _lastFrom = m.IsJump ? m.From : -1;
        _lastTo = m.To;
        ClearSelection();

        Log($"ply {ply} {result.Player} {m.From}->{m.To}{(m.IsJump ? " jump" : "")} board {BoardHash()}");
        if (result.GameOver) OnGameOver(endDelay);
    }

    private void OnGameOver(int delayMs)
    {
        var winner = Winner;
        bool lost = Perspective is Piece me && winner is Piece w && w != me;
        G.Sound.Play(lost ? Sfx.Lose : Sfx.Win, delayMs);
        Log($"over winner={winner?.ToString() ?? "draw"} resigned={_resigned?.ToString() ?? "-"} E{_match.Count(Piece.Ember)} F{_match.Count(Piece.Frost)}");
        _resultAt = G.NowMs + delayMs;
        _overMenu.Selected = 0;
    }

    private void Undo()
    {
        if (!CanUndo) return;
        _aiTask = null; // discard any pending AI move

        _match.Undo();
        if (_mode == Mode.Computer)
            while (_match.Turn != _humanSide && _match.CanUndo) _match.Undo();

        _resigned = null;
        _resultAt = double.MaxValue;
        _anim.Clear();
        _lastFrom = _lastTo = -1;
        ClearSelection();
        G.Sound.Play(Sfx.Deselect);
    }

    // ---------------------------------------------------------------- AI

    private void UpdateAi()
    {
        if (IsOver || _match.Turn == _humanSide) return;

        if (_aiTask == null)
        {
            var snapshot = _match.Board.Clone();
            var side = _match.Turn;
            (int depth, int slack) = _difficulty switch { 1 => (1, 1), 2 => (2, 0), _ => (5, 0) };
            _aiStarted = G.NowMs;
            _aiTask = Task.Run(() => Ai.FindBestMove(snapshot, side, depth, slack));
            return;
        }

        if (_paused || !_aiTask.IsCompleted || G.NowMs - _aiStarted < AiMinThinkMs) return;

        var move = _aiTask.Status == TaskStatus.RanToCompletion ? _aiTask.Result : null;
        _aiTask = null;
        if (move is Move m && _match.IsLegal(m)) ApplyMove(m, remote: false);
    }

    // ---------------------------------------------------------------- developer showcase

    /// <summary>
    /// Developer helper for store screenshots: fast-forwards the game with AI moves.
    /// With <paramref name="toEnd"/> it plays to the finish (result shown immediately);
    /// otherwise it stops after <paramref name="plies"/> and selects the human's most interesting piece.
    /// </summary>
    public void DebugShowcase(int plies, bool toEnd)
    {
        while (!_match.IsOver && (toEnd || _match.Ply < plies || _match.Turn != _humanSide))
        {
            int depth = _match.Turn == _humanSide ? 2 : 1;
            if (Ai.FindBestMove(_match.Board.Clone(), _match.Turn, depth, 1) is not Move m) break;
            _match.Play(m);
            _lastFrom = m.IsJump ? m.From : -1;
            _lastTo = m.To;
        }
        _anim.Clear();
        _aiTask = null;

        if (_match.IsOver)
        {
            _resultAt = 0;
            return;
        }

        int best = -1, bestScore = -1;
        for (int i = 0; i < Board.Cells.Length; i++)
        {
            if (_match.Board[i] != _humanSide) continue;
            int score = Board.Adjacent[i].Count(j => _match.Board[j] == Piece.Empty) * 3
                      + Board.JumpRing[i].Count(j => _match.Board[j] == Piece.Empty);
            if (score > bestScore) { bestScore = score; best = i; }
        }
        if (best >= 0) Select(best);
    }

    // ---------------------------------------------------------------- developer autoplay

    /// <summary>HEXCLASH_AUTOPLAY=1: the local side plays itself online and accepts rematches (network soak test).</summary>
    private static readonly bool DebugAutoPlay = Environment.GetEnvironmentVariable("HEXCLASH_AUTOPLAY") == "1";
    /// <summary>HEXCLASH_LOG=path: appends every move and result, so two peers' logs can be compared.</summary>
    private static readonly string? DebugLog = Environment.GetEnvironmentVariable("HEXCLASH_LOG");
    private double _autoAt;

    private void AutoPlayStep()
    {
        if (_netError != null) return;
        if (IsOver)
        {
            if (!_localRematch && G.NowMs >= _resultAt + 1200) RequestRematch();
            return;
        }
        if (!CanAct) { _autoAt = 0; return; }
        if (_autoAt == 0) _autoAt = G.NowMs + 120;
        if (G.NowMs < _autoAt) return;
        _autoAt = 0;
        if (Ai.FindBestMove(_match.Board.Clone(), _match.Turn, 1, 2) is Move m) ApplyMove(m, remote: false);
    }

    private void Log(string line)
    {
        if (DebugLog == null) return;
        try { File.AppendAllText(DebugLog, line + Environment.NewLine); } catch { /* ignore */ }
    }

    private string BoardHash()
    {
        var sb = new System.Text.StringBuilder(Board.Cells.Length);
        for (int i = 0; i < Board.Cells.Length; i++) sb.Append((int)_match.Board[i]);
        return sb.ToString();
    }

    // ---------------------------------------------------------------- network

    private void PumpNetwork()
    {
        var link = _link!;
        link.Update();

        while (link.TryReceive(out var msg))
        {
            switch (msg)
            {
                case MoveMsg mm:
                    if (_match.IsOver || _match.Turn == _localSide || mm.Ply != _match.Ply || !_match.IsLegal(mm.Move))
                    {
                        link.Fail("The game got out of sync (received an invalid move).");
                        break;
                    }
                    ApplyMove(mm.Move, remote: true);
                    break;

                case ResignMsg when !IsOver:
                    _resigned = _localSide.Opponent();
                    OnGameOver(0);
                    break;

                case RematchMsg:
                    _remoteRematch = true;
                    if (link.Session.IsHost && _localRematch) StartRematchAsHost();
                    break;

                case StartMsg start when !link.Session.IsHost:
                    BeginOnlineGame(start.HostSide);
                    break;
            }
        }

        if (link.Closed && _netError == null)
        {
            _netError = link.CloseReason;
            _paused = false;
            if (!IsOver) G.Sound.Play(Sfx.Invalid);
            _overMenu.Selected = _overMenu.Items.Count - 1; // "Main Menu"
        }
    }

    private void RequestRematch()
    {
        _localRematch = true;
        _link!.Send(new RematchMsg());
        if (_link.Session.IsHost && _remoteRematch) StartRematchAsHost();
    }

    private void StartRematchAsHost()
    {
        var newHostSide = _hostSide.Opponent(); // swap who goes first
        _link!.Send(new StartMsg(newHostSide));
        BeginOnlineGame(newHostSide);
    }

    private void BeginOnlineGame(Piece hostSide)
    {
        _hostSide = hostSide;
        _localSide = _link!.Session.IsHost ? hostSide : hostSide.Opponent();
        _localRematch = _remoteRematch = false;
        Log($"start hostSide={hostSide} local={_localSide}");
        ResetBoard();
    }

    private void Resign()
    {
        if (IsOver) return;
        _link!.Send(new ResignMsg());
        _resigned = _localSide;
        _paused = false;
        OnGameOver(0);
    }

    // =====================================================================
    // Geometry
    // =====================================================================

    private void Layout()
    {
        float s = G.Scale;
        _panelW = 320 * s;
        float pad = 30 * s;
        float areaW = G.Width - _panelW - 2 * pad, areaH = G.Height - 2 * pad;
        int n = Board.Radius;
        _hexSize = MathF.Max(4, MathF.Min(areaW / (3f * n + 2f), areaH / (Sqrt3 * (2 * n + 1))));
        _origin = new Vector2(pad + areaW / 2f, pad + areaH / 2f);
    }

    private Vector2 HexCenter(Hex h) =>
        new(_origin.X + _hexSize * 1.5f * h.Q, _origin.Y + _hexSize * Sqrt3 * (h.R + h.Q / 2f));

    private Vector2 CellCenter(int i) => HexCenter(Board.Cells[i]);

    private int? HitTest(Point p)
    {
        float x = (p.X - _origin.X) / _hexSize, y = (p.Y - _origin.Y) / _hexSize;
        var h = Hex.Round(2.0 / 3.0 * x, -1.0 / 3.0 * x + Sqrt3 / 3.0 * y);
        return Board.IndexOf.TryGetValue(h, out int i) ? i : null;
    }

    /// <summary>Moves the keyboard/gamepad cursor to the nearest cell in the pressed direction.</summary>
    private int Navigate(int from, Point dir)
    {
        var d = Vector2.Normalize(new Vector2(dir.X, dir.Y));
        var origin = CellCenter(from);
        int best = from;
        float bestScore = float.MaxValue;
        for (int j = 0; j < Board.Cells.Length; j++)
        {
            if (j == from) continue;
            var v = CellCenter(j) - origin;
            float len = v.Length();
            float cos = Vector2.Dot(v / len, d);
            if (cos < 0.45f) continue;
            float score = len * (1f + 2.5f * (1f - cos));
            if (score < bestScore) { bestScore = score; best = j; }
        }
        return best;
    }

    private void LayoutOverlay(ButtonList menu, int extraLines)
    {
        float s = G.Scale;
        float w = 520 * s;
        float header = (80 + extraLines * 34) * s;
        float buttonsH = menu.Items.Count * 70 * s;
        float h = header + buttonsH + 40 * s;
        float boardCx = (G.Width - _panelW) / 2f;
        _overlayRect = new RectangleF(boardCx - w / 2, (G.Height - h) / 2, w, h);
        menu.Layout(new Vector2(boardCx, _overlayRect.Y + header + 10 * s), w - 80 * s, 56 * s, 14 * s);
    }

    // =====================================================================
    // Drawing
    // =====================================================================

    private void PruneAnimations()
    {
        double now = G.NowMs;
        foreach (var key in _anim.Where(kv => now - kv.Value.Start > AnimMs).Select(kv => kv.Key).ToList())
            _anim.Remove(key);
    }

    public override void Draw()
    {
        Layout();
        DrawBoard();
        DrawSidePanel();

        if (_paused)
        {
            LayoutOverlay(_pauseMenu, 1);
            DrawOverlay("Paused", _mode == Mode.Online ? "The game keeps running online." : null, null, _pauseMenu, dimAll: true);
        }
        else if (_netError != null && !IsOver)
        {
            LayoutOverlay(_overMenu, 2);
            DrawOverlay("Connection Lost", _netError, null, _overMenu, dimAll: false);
        }
        else if (IsOver && G.NowMs >= _resultAt)
        {
            LayoutOverlay(_overMenu, 2);
            var (title, sub) = ResultText();
            string? extra = _netError
                ?? (_remoteRematch && !_localRematch ? "Your opponent wants a rematch!" : null);
            DrawOverlay(title, sub, extra, _overMenu, dimAll: false);
        }
    }

    private (string Title, string Sub) ResultText()
    {
        int e = _match.Count(Piece.Ember), f = _match.Count(Piece.Frost);
        string score = $"Ember {e}  -  {f} Frost";
        string resigned = _resigned is Piece r ? $"{Name(r)} resigned.  " : "";

        if (Winner is not Piece w) return ("Draw", resigned + score);

        string title = _mode switch
        {
            Mode.Computer => w == _humanSide ? "You Win!" : "Computer Wins",
            Mode.Online => w == _localSide ? "You Win!" : $"{_link!.RemoteName} Wins",
            _ => $"{w.DisplayName()} Wins!",
        };
        return (title, resigned + score);
    }

    private void DrawBoard()
    {
        var b = G.Batch;
        var t = G.Tex;
        float sz = _hexSize;
        double now = G.NowMs;
        bool canAct = CanAct;

        // Base plate and the three holes.
        var plate = new Color(17, 23, 37);
        for (int i = 0; i < Board.Cells.Length; i++) DrawHex(t.HexFull, CellCenter(i), sz * 1.07f, plate);
        foreach (var hole in Board.Holes) DrawHex(t.HexFull, HexCenter(hole), sz * 0.93f, new Color(4, 6, 11));

        float pulse = 0.5f + 0.5f * MathF.Sin((float)(now / 1000 * Math.PI * 2));

        for (int i = 0; i < Board.Cells.Length; i++)
        {
            var c = CellCenter(i);
            bool isClone = _cloneTargets.Contains(i), isJump = _jumpTargets.Contains(i);
            bool focused = canAct && (_hover == i || (!G.Input.UsingPointer && _cursor == i));

            DrawHex(t.HexBevel, c, sz * 0.97f, new Color(112, 138, 178));

            var face = new Color(58, 76, 108);
            if (isClone) face = Palette.Grow;
            else if (isJump) face = Palette.Jump;
            if (focused && (isClone || isJump || _match.Board[i] == _match.Turn))
                face = Color.Lerp(face, Color.White, 0.18f);
            DrawHex(t.HexFace, c, sz * 0.97f, face);

            if (i == _lastTo) DrawHex(t.HexRing, c, sz * 0.97f, Color.White * 0.45f);
            else if (i == _lastFrom) DrawHex(t.HexRing, c, sz * 0.97f, Color.White * 0.2f);

            if (_selected == i) DrawHex(t.HexRing, c, sz * 1.0f, Palette.Accent);

            DrawCellPiece(i, c, now);
        }

        // Keyboard / gamepad cursor.
        if (!G.Input.UsingPointer && canAct)
            DrawHex(t.HexRing, CellCenter(_cursor), sz * 1.02f, Color.White * (0.55f + 0.45f * pulse));
    }

    private void DrawHex(Texture2D tex, Vector2 c, float size, Color color)
    {
        var scale = new Vector2(2 * size / tex.Width, Sqrt3 * size / tex.Height);
        G.Batch.Draw(tex, c, null, color, 0, new Vector2(tex.Width / 2f, tex.Height / 2f), scale, SpriteEffects.None, 0);
    }

    private void DrawCellPiece(int i, Vector2 c, double now)
    {
        var piece = _match.Board[i];
        float radius = _hexSize * 0.52f;

        if (_anim.TryGetValue(i, out var a))
        {
            float t = (float)Math.Clamp((now - a.Start) / AnimMs, 0, 1);
            if (now < a.Start)
            {
                if (a.From != Piece.Empty) DrawPiece(a.From, c, radius, 1, 1);
                return;
            }
            if (a.From == Piece.Empty)
            {
                if (piece == Piece.Empty) return;
                float k = MathF.Max(0, EaseOutBack(t));
                DrawPiece(piece, c, radius, k, k);
            }
            else
            {
                // Coin flip: old colour narrows, new colour widens.
                float sx = MathF.Abs(MathF.Cos(t * MathF.PI));
                float sy = 1f + 0.18f * MathF.Sin(t * MathF.PI);
                DrawPiece(t < 0.5f ? a.From : piece, c, radius, sx, sy);
            }
            return;
        }

        if (piece != Piece.Empty) DrawPiece(piece, c, radius, 1, 1);
    }

    private void DrawPiece(Piece p, Vector2 c, float radius, float sx, float sy)
    {
        if (sx <= 0.01f || sy <= 0.01f) return;
        var t = G.Tex;
        float k = radius / Textures.PieceRadius;
        var origin = new Vector2(Textures.PieceSize / 2f);
        G.Batch.Draw(t.Shadow, c + new Vector2(0.08f, 0.16f) * radius, null, Color.White, 0, origin, new Vector2(k * sx, k * sy), SpriteEffects.None, 0);
        G.Batch.Draw(t.PieceTexture(p), c, null, Color.White, 0, origin, new Vector2(k * sx, k * sy), SpriteEffects.None, 0);
    }

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    private string Name(Piece side) => _mode switch
    {
        Mode.Computer => side == _humanSide ? "You" : "Computer",
        Mode.Online => side == _localSide ? $"{_link!.LocalName} (You)" : _link!.RemoteName ?? "Opponent",
        _ => side == Piece.Ember ? "Player 1" : "Player 2",
    };

    private void DrawSidePanel()
    {
        var b = G.Batch;
        var t = G.Tex;
        float s = G.Scale;
        var panel = new RectangleF(G.Width - _panelW, 0, _panelW, G.Height);
        Ui.Rect(b, t, panel, Palette.PanelBg * 0.88f);
        Ui.Rect(b, t, new RectangleF(panel.X, 0, MathF.Max(1, s), G.Height), new Color(50, 70, 100));

        float x = panel.X + 24 * s, w = panel.Width - 48 * s, y = 22 * s;
        Ui.Text(b, G.Fonts.Bold(40 * s), HexGame.Title.ToUpperInvariant(), new Vector2(x, y), Palette.Text);
        y += 46 * s;
        string mode = _mode switch
        {
            Mode.Computer => "vs Computer (" + (_difficulty switch { 1 => "Easy", 2 => "Medium", _ => "Hard" }) + ")",
            Mode.Online => _link!.Session.IsHost ? "Online - hosting" : "Online - joined",
            _ => "Local 2 players",
        };
        Ui.Text(b, G.Fonts.Medium(20 * s), mode, new Vector2(x, y), Palette.Dim);
        y += 44 * s;

        foreach (var p in new[] { Piece.Ember, Piece.Frost })
        {
            float rowH = 74 * s;
            var row = new RectangleF(x - 10 * s, y, w + 20 * s, rowH);
            bool active = !IsOver && _match.Turn == p;
            if (active)
            {
                Ui.Panel(b, t, row, new Color(40, 60, 95) * 0.8f, 12 * s);
                Ui.Panel(b, t, row, Palette.For(p) * 0.8f, 12 * s, outline: true);
            }

            DrawPiece(p, new Vector2(x + 20 * s, y + rowH / 2), 19 * s, 1, 1);

            var countFont = G.Fonts.Bold(44 * s);
            string count = _match.Count(p).ToString();
            float countW = countFont.MeasureString(count).X;
            Ui.Text(b, countFont, count, new Vector2(row.Right - 12 * s, y + rowH / 2), Palette.Text, 1f, 0.55f);

            var nameFont = G.Fonts.Semi(24 * s);
            string name = Name(p);
            float maxNameW = row.Right - 12 * s - countW - 12 * s - (x + 50 * s);
            while (name.Length > 3 && nameFont.MeasureString(name).X > maxNameW) name = name[..^2] + "…";
            Ui.Text(b, nameFont, name, new Vector2(x + 50 * s, y + 12 * s), Palette.Text);

            string sub = "";
            if (active)
            {
                bool waitingOnOther = (_mode == Mode.Computer && p != _humanSide) || (_mode == Mode.Online && p != _localSide);
                string dots = new('.', (int)(G.NowMs / 350) % 4);
                sub = waitingOnOther ? (_mode == Mode.Computer ? "thinking" + dots : "their move" + dots) : (_mode == Mode.Local ? "to move" : "your move");
            }
            Ui.Text(b, G.Fonts.Medium(19 * s), sub, new Vector2(x + 50 * s, y + 42 * s), Palette.Dim);
            y += rowH + 10 * s;
        }

        // Ownership bar.
        int e = _match.Count(Piece.Ember), f = _match.Count(Piece.Frost), total = Board.Cells.Length;
        var bar = new RectangleF(x, y + 4 * s, w, 8 * s);
        Ui.Rect(b, t, bar, new Color(40, 52, 74));
        Ui.Rect(b, t, new RectangleF(bar.X, bar.Y, bar.Width * e / total, bar.Height), Palette.Ember);
        Ui.Rect(b, t, new RectangleF(bar.Right - bar.Width * f / total, bar.Y, bar.Width * f / total, bar.Height), Palette.Frost);
        y += 34 * s;

        // Controls.
        var small = G.Fonts.Medium(18 * s);
        float ly = G.Height - 190 * s;
        if (ly > y)
        {
            Ui.Text(b, G.Fonts.Semi(20 * s), "HOW TO MOVE", new Vector2(x, ly), Palette.Dim);
            ly += 30 * s;
            DrawLegend(x, ly, Palette.Grow, "Grow: copy 1 cell away", small, s);
            ly += 26 * s;
            DrawLegend(x, ly, Palette.Jump, "Jump: move 2 cells away", small, s);
            ly += 34 * s;
            Ui.Paragraph(b, small, "Adjacent enemies flip.\nEsc / Start: menu" + (CanUndo ? "   Ctrl+Z: undo" : ""),
                         new Vector2(x, ly), w, Palette.Dim);
        }
    }

    private void DrawLegend(float x, float y, Color color, string text, FontStashSharp.SpriteFontBase font, float s)
    {
        DrawHex(G.Tex.HexFull, new Vector2(x + 8 * s, y + 11 * s), 8 * s, color);
        Ui.Text(G.Batch, font, text, new Vector2(x + 24 * s, y), Palette.Dim);
    }

    private void DrawOverlay(string title, string? sub, string? extra, ButtonList menu, bool dimAll)
    {
        var b = G.Batch;
        var t = G.Tex;
        float s = G.Scale;
        if (dimAll) Ui.Rect(b, t, new RectangleF(0, 0, G.Width, G.Height), Color.Black * 0.55f);

        var r = _overlayRect;
        Ui.Panel(b, t, r.Inflate(6 * s), Color.Black * 0.35f, 22 * s);
        Ui.Panel(b, t, r, new Color(14, 19, 32) * 0.96f, 18 * s);
        Ui.Panel(b, t, r, Palette.Accent * 0.85f, 18 * s, outline: true);

        float cx = r.Center.X, y = r.Y + 22 * s;
        Ui.Text(b, G.Fonts.Bold(52 * s), title, new Vector2(cx, y), Palette.Text, 0.5f);
        y += 62 * s;
        if (sub != null)
        {
            y += Ui.Paragraph(b, G.Fonts.Medium(22 * s), sub, new Vector2(r.X + 30 * s, y), r.Width - 60 * s, Palette.Dim, 0.5f);
        }
        if (extra != null)
            Ui.Paragraph(b, G.Fonts.Semi(22 * s), extra, new Vector2(r.X + 30 * s, y), r.Width - 60 * s, Palette.Accent, 0.5f);

        menu.Draw(G);
    }
}
