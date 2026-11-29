using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace HexClash;

public enum GameMode { VsComputer, TwoPlayer }

public sealed class GameForm : Form
{
    private const int SidePanelWidth = 240;
    private const float AnimMs = 320f;
    private const float ConvertDelayMs = 110f;
    private const int FlipStaggerMs = 75;
    private static readonly float Sqrt3 = MathF.Sqrt(3f);

    // ---- game state ----
    private Board _board = Board.CreateStart();
    private Piece _current = Piece.Ember;
    private GameMode _mode = GameMode.VsComputer;
    private Piece _humanSide = Piece.Ember;
    private int _difficulty = 2; // 1 easy, 2 medium, 3 hard
    private bool _gameOver;
    private string _status = "";
    private string _result = "";
    private bool _aiThinking;
    private int _generation;
    private readonly Stack<(Board Board, Piece Turn)> _history = new();

    // ---- interaction ----
    private int? _selected;
    private readonly HashSet<int> _cloneTargets = new();
    private readonly HashSet<int> _jumpTargets = new();
    private int? _hover;
    private int _lastFrom = -1, _lastTo = -1;

    // ---- audio ----
    private readonly SoundEngine _sound = new();
    private int _endSoundDelay;
    private RectangleF _speakerRect;
    private ToolStripMenuItem _soundItem = null!;

    // ---- animation ----
    private readonly Dictionary<int, (long Start, Piece From)> _anim = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };

    // ---- layout ----
    private readonly MenuStrip _menu = new();
    private float _hexSize;
    private PointF _origin;
    private RectangleF _boardArea;

    private ToolStripMenuItem _undoItem = null!;
    private readonly List<ToolStripMenuItem> _modeItems = new();
    private ToolStripMenuItem _computerFirstItem = null!;

    public GameForm()
    {
        Text = "Hex Clash";
        ClientSize = new Size(1100, 800);
        MinimumSize = new Size(700, 520);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        KeyPreview = true;

        BuildMenu();
        Controls.Add(_menu);
        MainMenuStrip = _menu;

        _timer.Tick += (_, _) => TickAnimations();
        _timer.Start();

        NewGame();
    }

    // =====================================================================
    // Menu
    // =====================================================================

    private void BuildMenu()
    {
        _menu.BackColor = Color.FromArgb(24, 30, 44);
        _menu.ForeColor = Color.Gainsboro;
        _menu.Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors());

        var game = new ToolStripMenuItem("&Game");
        game.DropDownItems.Add(new ToolStripMenuItem("&New Game", null, (_, _) => NewGame(), Keys.Control | Keys.N));
        _undoItem = new ToolStripMenuItem("&Undo Move", null, (_, _) => Undo(), Keys.Control | Keys.Z);
        game.DropDownItems.Add(_undoItem);
        _soundItem = new ToolStripMenuItem("&Sound Effects", null, (_, _) => ToggleMute())
        {
            Checked = true,
            ShortcutKeyDisplayString = "M",
        };
        game.DropDownItems.Add(_soundItem);
        game.DropDownItems.Add(new ToolStripSeparator());
        game.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (_, _) => Close()));

        var opponent = new ToolStripMenuItem("&Opponent");
        AddModeItem(opponent, "Computer - &Easy", GameMode.VsComputer, 1);
        AddModeItem(opponent, "Computer - &Medium", GameMode.VsComputer, 2);
        AddModeItem(opponent, "Computer - &Hard", GameMode.VsComputer, 3);
        AddModeItem(opponent, "&Two Players (same PC)", GameMode.TwoPlayer, 0);
        opponent.DropDownItems.Add(new ToolStripSeparator());
        _computerFirstItem = new ToolStripMenuItem("Computer moves &first") { CheckOnClick = true };
        _computerFirstItem.CheckedChanged += (_, _) =>
        {
            _humanSide = _computerFirstItem.Checked ? Piece.Frost : Piece.Ember;
            NewGame();
        };
        opponent.DropDownItems.Add(_computerFirstItem);

        var help = new ToolStripMenuItem("&Help");
        help.DropDownItems.Add(new ToolStripMenuItem("&How to Play", null, (_, _) => ShowRules(), Keys.F1));

        _menu.Items.AddRange(new ToolStripItem[] { game, opponent, help });
        foreach (var top in new[] { game, opponent, help })
            foreach (ToolStripItem item in top.DropDownItems)
                item.ForeColor = Color.Gainsboro;
        RefreshMenuChecks();
    }

    private void AddModeItem(ToolStripMenuItem parent, string text, GameMode mode, int difficulty)
    {
        var item = new ToolStripMenuItem(text) { Tag = (mode, difficulty) };
        item.Click += (_, _) =>
        {
            _mode = mode;
            if (mode == GameMode.VsComputer) _difficulty = difficulty;
            RefreshMenuChecks();
            NewGame();
        };
        _modeItems.Add(item);
        parent.DropDownItems.Add(item);
    }

    private void RefreshMenuChecks()
    {
        foreach (var item in _modeItems)
        {
            var (mode, diff) = ((GameMode, int))item.Tag!;
            item.Checked = mode == _mode && (mode == GameMode.TwoPlayer || diff == _difficulty);
        }
        if (_computerFirstItem != null) _computerFirstItem.Enabled = _mode == GameMode.VsComputer;
    }

    private void ShowRules()
    {
        MessageBox.Show(this,
            "Goal: own the most cells when the board is full.\n\n" +
            "On your turn, click one of your pieces, then a highlighted cell:\n" +
            "  • Green cells (1 step away): GROW - a new piece is created there.\n" +
            "  • Amber cells (2 steps away): JUMP - your piece moves there,\n" +
            "    leaving its old cell empty.\n\n" +
            "After either move, every enemy piece touching the cell you landed on\n" +
            "switches to your colour.\n\n" +
            "If a player has no legal move, the opponent claims every remaining\n" +
            "empty cell and the game ends.\n\n" +
            "Shortcuts: Ctrl+N new game, Ctrl+Z undo, Esc deselect.",
            "How to Play", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // =====================================================================
    // Game flow
    // =====================================================================

    private void NewGame()
    {
        _generation++; // cancels any pending AI move
        _aiThinking = false;
        _board = Board.CreateStart();
        _current = Piece.Ember;
        _gameOver = false;
        _result = "";
        _status = "";
        _history.Clear();
        _anim.Clear();
        _lastFrom = _lastTo = -1;
        _endSoundDelay = 0;
        ClearSelection();

        long now = _clock.ElapsedMilliseconds;
        for (int i = 0; i < Board.Cells.Length; i++)
            if (_board[i] != Piece.Empty) _anim[i] = (now + i * 4, Piece.Empty);

        Invalidate();
        _sound.Play(Sfx.Start);
        BeginTurn();
    }

    private bool IsHumanTurn => !_gameOver && !_aiThinking &&
        (_mode == GameMode.TwoPlayer || _current == _humanSide);

    private void MakeMove(Move m)
    {
        _history.Push((_board.Clone(), _current));

        var converted = new List<int>();
        _board.Apply(m, _current, converted);

        long now = _clock.ElapsedMilliseconds;
        _anim.Remove(m.From);
        _anim[m.To] = (now + (m.IsJump ? 180 : 0), Piece.Empty); // jumper "lands" with the sound
        _sound.Play(m.IsJump ? Sfx.Jump : Sfx.Grow);

        // Flips ripple outward one after another, each with a rising chime.
        int landDelay = m.IsJump ? 200 : (int)ConvertDelayMs;
        for (int i = 0; i < converted.Count; i++)
        {
            int delay = landDelay + i * FlipStaggerMs;
            _anim[converted[i]] = (now + delay, _current.Opponent());
            _sound.PlayFlip(i, delay);
        }
        _endSoundDelay = landDelay + converted.Count * FlipStaggerMs + 250;

        _lastFrom = m.IsJump ? m.From : -1;
        _lastTo = m.To;
        _status = "";
        ClearSelection();

        _current = _current.Opponent();
        Invalidate();
        BeginTurn();
    }

    /// <summary>Checks for game end, handles a stuck player, or hands the turn to the AI.</summary>
    private void BeginTurn()
    {
        int ember = _board.Count(Piece.Ember), frost = _board.Count(Piece.Frost);
        int empty = Board.Cells.Length - ember - frost;

        if (ember == 0 || frost == 0 || empty == 0)
        {
            EndGame();
            return;
        }

        if (!_board.HasAnyMove(_current))
        {
            var winner = _current.Opponent();
            var filled = new List<int>();
            _board.FillEmpty(winner, filled);
            int claimStart = _endSoundDelay;
            long now = _clock.ElapsedMilliseconds + claimStart;
            for (int i = 0; i < filled.Count; i++) _anim[filled[i]] = (now + i * 25, Piece.Empty);
            _sound.Play(Sfx.Claim, claimStart);
            _endSoundDelay = claimStart + filled.Count * 25 + 500;
            _status = $"{_current.DisplayName()} is blocked - {winner.DisplayName()} claims the remaining {filled.Count} cell(s).";
            EndGame();
            return;
        }

        if (_mode == GameMode.VsComputer && _current != _humanSide)
            RunAiTurn();

        UpdateMenuState();
    }

    private void EndGame()
    {
        _gameOver = true;
        int ember = _board.Count(Piece.Ember), frost = _board.Count(Piece.Frost);
        if (ember == frost) _result = $"Draw  {ember} - {frost}";
        else
        {
            var w = ember > frost ? Piece.Ember : Piece.Frost;
            string who = _mode == GameMode.VsComputer
                ? (w == _humanSide ? "You win!" : "Computer wins")
                : $"{w.DisplayName()} wins!";
            _result = $"{who}  {Math.Max(ember, frost)} - {Math.Min(ember, frost)}";
        }

        bool humanLost = _mode == GameMode.VsComputer && ember != frost &&
                         (ember > frost ? Piece.Ember : Piece.Frost) != _humanSide;
        _sound.Play(humanLost ? Sfx.Lose : Sfx.Win, _endSoundDelay);
        UpdateMenuState();
        Invalidate();
    }

    private async void RunAiTurn()
    {
        _aiThinking = true;
        int gen = _generation;
        var snapshot = _board.Clone();
        var side = _current;
        (int depth, int slack) = _difficulty switch
        {
            1 => (1, 1),
            2 => (2, 0),
            _ => (5, 0),
        };
        UpdateMenuState();
        Invalidate();

        var sw = Stopwatch.StartNew();
        Move? move = await Task.Run(() => Ai.FindBestMove(snapshot, side, depth, slack));
        int wait = 550 - (int)sw.ElapsedMilliseconds;
        if (wait > 0) await Task.Delay(wait);

        if (gen != _generation || IsDisposed) return; // game was reset / undone meanwhile
        _aiThinking = false;
        if (move is Move m) MakeMove(m);
        else BeginTurn();
    }

    private void Undo()
    {
        if (_history.Count == 0) return;

        _generation++;
        _aiThinking = false;
        _gameOver = false;
        _result = "";
        _status = "";

        // In vs-computer mode, rewind to the human's previous turn.
        do
        {
            var (b, turn) = _history.Pop();
            _board = b;
            _current = turn;
        } while (_mode == GameMode.VsComputer && _current != _humanSide && _history.Count > 0);

        _anim.Clear();
        _lastFrom = _lastTo = -1;
        _endSoundDelay = 0;
        ClearSelection();
        _sound.Play(Sfx.Deselect);
        Invalidate();
        BeginTurn();
    }

    private void ToggleMute()
    {
        _sound.Muted = !_sound.Muted;
        _soundItem.Checked = !_sound.Muted;
        if (!_sound.Muted) _sound.Play(Sfx.Select);
        Invalidate();
    }

    private void UpdateMenuState()
    {
        _undoItem.Enabled = _history.Count > 0;
    }

    // =====================================================================
    // Input
    // =====================================================================

    private void Select(int cell)
    {
        _selected = cell;
        _cloneTargets.Clear();
        _jumpTargets.Clear();
        foreach (int j in Board.Adjacent[cell]) if (_board[j] == Piece.Empty) _cloneTargets.Add(j);
        foreach (int j in Board.JumpRing[cell]) if (_board[j] == Piece.Empty) _jumpTargets.Add(j);
        Invalidate();
    }

    private void ClearSelection()
    {
        _selected = null;
        _cloneTargets.Clear();
        _jumpTargets.Clear();
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && _speakerRect.Contains(e.Location)) { ToggleMute(); return; }
        if (e.Button != MouseButtons.Left) { DropSelection(); return; }
        if (!IsHumanTurn) return;

        int? hit = HitTest(e.Location);
        if (hit is not int c) { DropSelection(); return; }

        if (_board[c] == _current)
        {
            if (_selected == c) DropSelection();
            else { Select(c); _sound.Play(Sfx.Select); }
            return;
        }

        if (_selected is int s && _board[c] == Piece.Empty)
        {
            if (_cloneTargets.Contains(c)) { MakeMove(new Move(s, c, false)); return; }
            if (_jumpTargets.Contains(c)) { MakeMove(new Move(s, c, true)); return; }
        }

        // Clicked an empty cell out of reach, or an enemy piece.
        _sound.Play(Sfx.Invalid);
        ClearSelection();
    }

    private void DropSelection()
    {
        if (_selected != null) _sound.Play(Sfx.Deselect);
        ClearSelection();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_speakerRect.Contains(e.Location)) { Cursor = Cursors.Hand; _hover = null; return; }
        int? h = HitTest(e.Location);
        if (h != _hover)
        {
            _hover = h;
            Cursor = h is int c && IsHumanTurn &&
                     (_board[c] == _current || _cloneTargets.Contains(c) || _jumpTargets.Contains(c))
                ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = null;
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) DropSelection();
        else if (e.KeyCode == Keys.M && e.Modifiers == Keys.None) ToggleMute();
    }

    // =====================================================================
    // Geometry
    // =====================================================================

    private void ComputeLayout()
    {
        int top = _menu.Bottom;
        _boardArea = new RectangleF(0, top, ClientSize.Width - PanelWidth, ClientSize.Height - top);
        var inner = RectangleF.Inflate(_boardArea, -24, -24);
        int n = Board.Radius;
        _hexSize = Math.Max(4f, Math.Min(inner.Width / (3f * n + 2f), inner.Height / (Sqrt3 * (2 * n + 1))));
        _origin = new PointF(inner.X + inner.Width / 2f, inner.Y + inner.Height / 2f);
    }

    private PointF CellCenter(int index) => HexCenter(Board.Cells[index]);

    private PointF HexCenter(Hex h)
    {
        return new PointF(
            _origin.X + _hexSize * 1.5f * h.Q,
            _origin.Y + _hexSize * Sqrt3 * (h.R + h.Q / 2f));
    }

    private int? HitTest(Point p)
    {
        if (_hexSize <= 0) return null;
        float x = (p.X - _origin.X) / _hexSize;
        float y = (p.Y - _origin.Y) / _hexSize;
        double q = 2.0 / 3.0 * x;
        double r = -1.0 / 3.0 * x + Sqrt3 / 3.0 * y;
        var h = Hex.Round(q, r);
        return Board.IndexOf.TryGetValue(h, out int i) ? i : null;
    }

    private static PointF[] HexPoints(PointF c, float size)
    {
        var pts = new PointF[6];
        for (int i = 0; i < 6; i++)
        {
            float a = MathF.PI / 3f * i;
            pts[i] = new PointF(c.X + size * MathF.Cos(a), c.Y + size * MathF.Sin(a));
        }
        return pts;
    }

    // =====================================================================
    // Animation
    // =====================================================================

    private void TickAnimations()
    {
        if (_anim.Count == 0 && !_aiThinking) return;
        long now = _clock.ElapsedMilliseconds;
        foreach (var key in _anim.Where(kv => now - kv.Value.Start > AnimMs).Select(kv => kv.Key).ToList())
            _anim.Remove(key);
        Invalidate();
    }

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    // =====================================================================
    // Rendering
    // =====================================================================

    protected override void OnPaintBackground(PaintEventArgs e) { /* everything painted in OnPaint */ }

    protected override void OnPaint(PaintEventArgs e)
    {
        ComputeLayout();
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        DrawBackground(g);
        DrawBoard(g);
        DrawSidePanel(g);
        if (_gameOver && _result.Length > 0) DrawResultBanner(g);
    }

    private void DrawBackground(Graphics g)
    {
        var rect = ClientRectangle;
        using var path = new GraphicsPath();
        path.AddEllipse(_boardArea.X - _boardArea.Width * 0.3f, _boardArea.Y - _boardArea.Height * 0.3f,
                        _boardArea.Width * 1.6f, _boardArea.Height * 1.6f);
        using var bg = new SolidBrush(Color.FromArgb(10, 14, 24));
        g.FillRectangle(bg, rect);
        using var glow = new PathGradientBrush(path)
        {
            CenterColor = Color.FromArgb(34, 48, 74),
            SurroundColors = new[] { Color.FromArgb(10, 14, 24) },
        };
        g.FillPath(glow, path);
    }

    private void DrawBoard(Graphics g)
    {
        float s = _hexSize;
        long now = _clock.ElapsedMilliseconds;
        bool humanTurn = IsHumanTurn;

        // Board base plate (slightly larger hexes underneath, gives a continuous frame)
        using (var plate = new SolidBrush(Color.FromArgb(18, 24, 38)))
            for (int i = 0; i < Board.Cells.Length; i++)
                g.FillPolygon(plate, HexPoints(CellCenter(i), s * 1.06f));
        using (var pit = new SolidBrush(Color.FromArgb(6, 8, 14)))
            foreach (var hole in Board.Holes)
                g.FillPolygon(pit, HexPoints(HexCenter(hole), s * 0.92f));

        for (int i = 0; i < Board.Cells.Length; i++)
        {
            var c = CellCenter(i);
            bool isClone = _cloneTargets.Contains(i);
            bool isJump = _jumpTargets.Contains(i);
            bool hovered = _hover == i && humanTurn;

            // Rim (bevel)
            var outer = HexPoints(c, s * 0.97f);
            using (var rim = new LinearGradientBrush(
                       new PointF(c.X - s, c.Y - s), new PointF(c.X + s, c.Y + s),
                       Color.FromArgb(92, 116, 150), Color.FromArgb(26, 34, 52)))
                g.FillPolygon(rim, outer);

            // Face
            Color faceA = Color.FromArgb(52, 68, 96), faceB = Color.FromArgb(38, 50, 74);
            if (isClone) { faceA = Color.FromArgb(56, 140, 96); faceB = Color.FromArgb(34, 98, 66); }
            else if (isJump) { faceA = Color.FromArgb(170, 124, 44); faceB = Color.FromArgb(118, 82, 26); }
            if (hovered && (isClone || isJump || _board[i] == _current))
            {
                faceA = ControlPaint.Light(faceA, 0.25f);
                faceB = ControlPaint.Light(faceB, 0.15f);
            }

            var inner = HexPoints(c, s * 0.80f);
            using (var face = new LinearGradientBrush(
                       new PointF(c.X, c.Y - s), new PointF(c.X, c.Y + s), faceA, faceB))
                g.FillPolygon(face, inner);

            // Last-move hints
            if (i == _lastTo || i == _lastFrom)
            {
                using var pen = new Pen(Color.FromArgb(i == _lastTo ? 150 : 80, 255, 255, 255), Math.Max(1.5f, s * 0.04f))
                    { DashStyle = i == _lastFrom ? DashStyle.Dash : DashStyle.Solid };
                g.DrawPolygon(pen, HexPoints(c, s * 0.86f));
            }

            if (_selected == i)
            {
                using var pen = new Pen(Color.FromArgb(255, 224, 120), Math.Max(2.5f, s * 0.08f));
                g.DrawPolygon(pen, HexPoints(c, s * 0.88f));
            }

            DrawCellPiece(g, i, c, now);
        }
    }

    private void DrawCellPiece(Graphics g, int i, PointF c, long now)
    {
        var piece = _board[i];
        if (_anim.TryGetValue(i, out var a))
        {
            float t = Math.Clamp((now - a.Start) / AnimMs, 0f, 1f);
            if (now < a.Start)
            {
                if (a.From != Piece.Empty) DrawPiece(g, c, a.From, 1f, 1f);
                return;
            }
            if (a.From == Piece.Empty)
            {
                if (piece == Piece.Empty) return;
                float k = Math.Max(0f, EaseOutBack(t));
                DrawPiece(g, c, piece, k, k);
            }
            else
            {
                // Coin-flip conversion: old colour shrinks, new colour expands.
                float sx = Math.Abs(MathF.Cos(t * MathF.PI));
                float sy = 1f + 0.18f * MathF.Sin(t * MathF.PI);
                DrawPiece(g, c, t < 0.5f ? a.From : piece, sx, sy);
            }
            return;
        }

        if (piece != Piece.Empty) DrawPiece(g, c, piece, 1f, 1f);
    }

    private void DrawPiece(Graphics g, PointF c, Piece p, float scaleX, float scaleY, float? radius = null)
    {
        float r = radius ?? _hexSize * 0.52f;
        float w = r * 2 * scaleX, h = r * 2 * scaleY;
        if (w < 1f || h < 1f) return;
        var rect = new RectangleF(c.X - w / 2, c.Y - h / 2, w, h);

        (Color light, Color mid, Color dark) = p == Piece.Ember
            ? (Color.FromArgb(255, 214, 150), Color.FromArgb(240, 110, 40), Color.FromArgb(140, 30, 10))
            : (Color.FromArgb(220, 252, 255), Color.FromArgb(60, 190, 230), Color.FromArgb(14, 70, 130));

        // Drop shadow
        using (var shadow = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
            g.FillEllipse(shadow, rect.X + r * 0.08f, rect.Y + r * 0.14f, rect.Width, rect.Height);

        using (var path = new GraphicsPath())
        {
            path.AddEllipse(rect);
            using var brush = new PathGradientBrush(path)
            {
                CenterPoint = new PointF(rect.X + rect.Width * 0.38f, rect.Y + rect.Height * 0.32f),
                CenterColor = light,
                SurroundColors = new[] { dark },
            };
            var blend = new ColorBlend
            {
                Colors = new[] { dark, mid, light },
                Positions = new[] { 0f, 0.55f, 1f },
            };
            brush.InterpolationColors = blend;
            g.FillPath(brush, path);
        }

        // Inner ring for a "token" look
        using (var ring = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(1f, r * 0.06f)))
            g.DrawEllipse(ring, rect.X + w * 0.2f, rect.Y + h * 0.2f, w * 0.6f, h * 0.6f);

        using (var edge = new Pen(Color.FromArgb(200, dark), Math.Max(1f, r * 0.07f)))
            g.DrawEllipse(edge, rect);

        // Specular highlight
        using (var hl = new SolidBrush(Color.FromArgb(150, 255, 255, 255)))
            g.FillEllipse(hl, rect.X + w * 0.24f, rect.Y + h * 0.14f, w * 0.26f, h * 0.16f);
    }

    private float Dpi => DeviceDpi / 96f;
    private int PanelWidth => (int)(SidePanelWidth * Dpi);

    private void DrawSidePanel(Graphics g)
    {
        float k = Dpi;
        int top = _menu.Bottom;
        var panel = new RectangleF(ClientSize.Width - PanelWidth, top, PanelWidth, ClientSize.Height - top);
        using (var bg = new SolidBrush(Color.FromArgb(200, 14, 19, 31)))
            g.FillRectangle(bg, panel);
        using (var line = new Pen(Color.FromArgb(50, 70, 100)))
            g.DrawLine(line, panel.X, panel.Y, panel.X, panel.Bottom);

        float x = panel.X + 22 * k, y = panel.Y + 20 * k, w = panel.Width - 44 * k;

        using var titleFont = new Font("Segoe UI", 26f * k, FontStyle.Bold, GraphicsUnit.Pixel);
        using var labelFont = new Font("Segoe UI", 15f * k, FontStyle.Bold, GraphicsUnit.Pixel);
        using var bigFont = new Font("Segoe UI", 30f * k, FontStyle.Bold, GraphicsUnit.Pixel);
        using var smallFont = new Font("Segoe UI", 12.5f * k, GraphicsUnit.Pixel);
        using var white = new SolidBrush(Color.FromArgb(235, 240, 250));
        using var dim = new SolidBrush(Color.FromArgb(150, 165, 190));

        g.DrawString("HEX CLASH", titleFont, white, x, y);
        _speakerRect = new RectangleF(panel.Right - 40 * k, y + 4 * k, 28 * k, 28 * k);
        DrawSpeaker(g, _speakerRect, _sound.Muted, k);
        y += 38 * k;
        string modeText = _mode == GameMode.TwoPlayer
            ? "Two players"
            : $"vs Computer ({(_difficulty == 1 ? "Easy" : _difficulty == 2 ? "Medium" : "Hard")})";
        g.DrawString(modeText, smallFont, dim, x, y);
        y += 32 * k;

        foreach (var p in new[] { Piece.Ember, Piece.Frost })
        {
            float rowH = 64 * k;
            var row = new RectangleF(x - 8 * k, y, w + 16 * k, rowH);
            bool active = !_gameOver && _current == p;
            if (active)
            {
                using var hl = new SolidBrush(Color.FromArgb(40, 120, 160, 220));
                using var path = RoundedRect(row, 10 * k);
                g.FillPath(hl, path);
                using var pen = new Pen(Color.FromArgb(120, 160, 200, 255), 1.5f * k);
                g.DrawPath(pen, path);
            }

            DrawPiece(g, new PointF(x + 16 * k, y + rowH / 2), p, 1f, 1f, 16f * k);

            string count = _board.Count(p).ToString();
            var size = g.MeasureString(count, bigFont);
            float countX = row.Right - size.Width - 2 * k;
            g.DrawString(count, bigFont, white, countX, y + rowH / 2 - size.Height / 2);

            float textX = x + 40 * k;
            var nameRect = new RectangleF(textX, y + 10 * k, countX - textX, 22 * k);
            string name = p.DisplayName();
            if (_mode == GameMode.VsComputer) name += p == _humanSide ? " (You)" : " (CPU)";
            using var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(name, labelFont, white, nameRect, fmt);
            string sub = active ? (_aiThinking ? "thinking" + new string('.', (int)(_clock.ElapsedMilliseconds / 350 % 4)) : "to move") : "";
            g.DrawString(sub, smallFont, dim, textX, y + 34 * k);
            y += rowH + 10 * k;
        }

        // Ownership bar
        int e = _board.Count(Piece.Ember), f = _board.Count(Piece.Frost);
        int total = Board.Cells.Length;
        var bar = new RectangleF(x, y + 4 * k, w, 8 * k);
        using (var empty = new SolidBrush(Color.FromArgb(40, 52, 74))) g.FillRectangle(empty, bar);
        using (var eb = new SolidBrush(Color.FromArgb(240, 110, 40)))
            g.FillRectangle(eb, bar.X, bar.Y, bar.Width * e / total, bar.Height);
        using (var fb = new SolidBrush(Color.FromArgb(60, 190, 230)))
            g.FillRectangle(fb, bar.Right - bar.Width * f / total, bar.Y, bar.Width * f / total, bar.Height);
        y += 28 * k;

        if (_status.Length > 0)
        {
            var sr = new RectangleF(x, y, w, 90 * k);
            g.DrawString(_status, smallFont, white, sr);
            y += 90 * k;
        }

        // Legend at the bottom
        float ly = panel.Bottom - 140 * k;
        if (ly > y)
        {
            g.DrawString("HOW TO MOVE", labelFont, dim, x, ly);
            ly += 26 * k;
            DrawLegend(g, x, ly, k, Color.FromArgb(56, 140, 96), "Grow: copy 1 cell away", smallFont, dim);
            ly += 22 * k;
            DrawLegend(g, x, ly, k, Color.FromArgb(170, 124, 44), "Jump: move 2 cells away", smallFont, dim);
            ly += 30 * k;
            g.DrawString("Adjacent enemies flip.\nCtrl+Z undo   Ctrl+N new", smallFont, dim, x, ly);
        }
    }
    private static void DrawSpeaker(Graphics g, RectangleF r, bool muted, float k)
    {
        float cx = r.X + r.Width * 0.3f, cy = r.Y + r.Height / 2;
        using var fill = new SolidBrush(Color.FromArgb(muted ? 110 : 220, 200, 215, 240));
        // Speaker body: box + cone
        var cone = new[]
        {
            new PointF(cx - 6 * k, cy - 4 * k), new PointF(cx - 1 * k, cy - 4 * k),
            new PointF(cx + 5 * k, cy - 10 * k), new PointF(cx + 5 * k, cy + 10 * k),
            new PointF(cx - 1 * k, cy + 4 * k), new PointF(cx - 6 * k, cy + 4 * k),
        };
        g.FillPolygon(fill, cone);

        if (muted)
        {
            using var x = new Pen(Color.FromArgb(230, 230, 90, 80), 2.2f * k);
            g.DrawLine(x, cx + 9 * k, cy - 5 * k, cx + 18 * k, cy + 5 * k);
            g.DrawLine(x, cx + 18 * k, cy - 5 * k, cx + 9 * k, cy + 5 * k);
        }
        else
        {
            using var wave = new Pen(Color.FromArgb(220, 200, 215, 240), 2f * k);
            g.DrawArc(wave, cx + 1 * k, cy - 6 * k, 12 * k, 12 * k, -50, 100);
            g.DrawArc(wave, cx - 2 * k, cy - 11 * k, 22 * k, 22 * k, -50, 100);
        }
    }

    private static void DrawLegend(Graphics g, float x, float y, float k, Color color, string text, Font font, Brush brush)
    {
        using var b = new SolidBrush(color);
        g.FillPolygon(b, HexPoints(new PointF(x + 7 * k, y + 9 * k), 7 * k));
        g.DrawString(text, font, brush, x + 20 * k, y);
    }

    private void DrawResultBanner(Graphics g)
    {
        using var font = new Font("Segoe UI", 28f, FontStyle.Bold);
        using var small = new Font("Segoe UI", 11f);
        var size = g.MeasureString(_result, font);
        float w = Math.Max(size.Width, 300) + 60, h = size.Height + 60;
        var rect = new RectangleF(_boardArea.X + (_boardArea.Width - w) / 2, _boardArea.Y + (_boardArea.Height - h) / 2, w, h);

        using var path = RoundedRect(rect, 16);
        using (var bg = new SolidBrush(Color.FromArgb(225, 12, 16, 28))) g.FillPath(bg, path);
        using (var pen = new Pen(Color.FromArgb(255, 224, 120), 2f)) g.DrawPath(pen, path);

        using var white = new SolidBrush(Color.White);
        using var dim = new SolidBrush(Color.FromArgb(170, 185, 210));
        g.DrawString(_result, font, white, rect.X + (w - size.Width) / 2, rect.Y + 14);
        const string hint = "Ctrl+N for a new game  -  Ctrl+Z to undo";
        var hs = g.MeasureString(hint, small);
        g.DrawString(hint, small, dim, rect.X + (w - hs.Width) / 2, rect.Bottom - hs.Height - 12);
    }

    private static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        float d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _sound.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class DarkMenuColors : ProfessionalColorTable
    {
        public override Color MenuStripGradientBegin => Color.FromArgb(24, 30, 44);
        public override Color MenuStripGradientEnd => Color.FromArgb(24, 30, 44);
        public override Color ToolStripDropDownBackground => Color.FromArgb(30, 38, 56);
        public override Color ImageMarginGradientBegin => Color.FromArgb(30, 38, 56);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(30, 38, 56);
        public override Color ImageMarginGradientEnd => Color.FromArgb(30, 38, 56);
        public override Color MenuItemSelected => Color.FromArgb(56, 72, 104);
        public override Color MenuItemSelectedGradientBegin => Color.FromArgb(56, 72, 104);
        public override Color MenuItemSelectedGradientEnd => Color.FromArgb(56, 72, 104);
        public override Color MenuItemPressedGradientBegin => Color.FromArgb(40, 52, 76);
        public override Color MenuItemPressedGradientEnd => Color.FromArgb(40, 52, 76);
        public override Color MenuItemBorder => Color.FromArgb(80, 100, 140);
        public override Color MenuBorder => Color.FromArgb(60, 76, 106);
        public override Color SeparatorDark => Color.FromArgb(60, 76, 106);
        public override Color SeparatorLight => Color.FromArgb(30, 38, 56);
        public override Color CheckBackground => Color.FromArgb(70, 100, 150);
        public override Color CheckSelectedBackground => Color.FromArgb(80, 110, 160);
        public override Color CheckPressedBackground => Color.FromArgb(80, 110, 160);
    }
}
