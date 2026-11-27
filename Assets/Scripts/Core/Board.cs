using System;
using System.Collections.Generic;

namespace Match3.Core
{
    /// <summary>
    /// The match-3 board: a Width x Height grid of optional tiles plus every rule
    /// that manipulates it (swapping, match detection, gravity, refilling).
    ///
    /// This class is PURE C# — no UnityEngine anywhere (enforced by the Match3.Core
    /// assembly definition with "noEngineReferences"). That makes every rule unit-testable
    /// without an editor or play mode, and is the backbone of the project's architecture:
    /// MonoBehaviours render and animate; this class decides.
    ///
    /// Coordinate system: x = column (0 = left), y = row (0 = BOTTOM). Gravity moves
    /// tiles towards y = 0; new tiles spawn above the top row (y = Height - 1).
    ///
    /// Shaped boards: a HOLE is a cell that is not part of the board at all. It stays
    /// inside the Width x Height rectangle (so every scan and the indexer keep
    /// working) but it is permanently empty: nothing fills it, nothing is swapped
    /// into it, and a null there breaks runs and squares exactly like any gap.
    /// Gravity passes STRAIGHT THROUGH a hole — a candy above it lands on the next
    /// playable cell below, the genre's convention — which is why holes are
    /// immobile for swaps and shuffles but never act as a floor.
    ///
    /// C# note for Java readers: <c>Tile?</c> is a nullable VALUE type — conceptually
    /// like Optional&lt;Tile&gt;, but built into the type system. An empty cell is
    /// represented by null; the compiler forces a .HasValue / pattern-match check
    /// before the tile can be used.
    /// </summary>
    public sealed class Board
    {
        private const int MinMatchLength = 3;

        /// <summary>The <see cref="FromLayout"/> value for a hole (-1 is an empty playable cell).</summary>
        public const int HoleCell = -2;

        private readonly Tile?[,] _tiles;
        private readonly bool[,] _holes; // null => rectangular board
        private readonly TileFactory _factory;
        private LockGrid _locks; // null => level has no locks

        public int Width { get; }
        public int Height { get; }

        /// <summary>
        /// Creates a board filled with random tiles, guaranteed to contain no
        /// pre-existing matches (so the player always starts on a stable board).
        /// </summary>
        public Board(int width, int height, TileFactory factory)
            : this(width, height, factory, null, fill: true)
        {
        }

        /// <summary>
        /// A shaped board: the same no-starting-match fill, with <paramref name="holes"/>
        /// cut out of the rectangle. Holes outside the rectangle are ignored; null or
        /// empty means a plain rectangle.
        /// </summary>
        public Board(int width, int height, TileFactory factory, IEnumerable<GridPosition> holes)
            : this(width, height, factory, holes, fill: true)
        {
        }

        private Board(int width, int height, TileFactory factory, IEnumerable<GridPosition> holes, bool fill)
        {
            if (width < MinMatchLength || height < MinMatchLength)
                throw new ArgumentOutOfRangeException(
                    $"Board must be at least {MinMatchLength}x{MinMatchLength}, got {width}x{height}.");

            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
            Width = width;
            Height = height;
            _tiles = new Tile?[width, height];
            _holes = BuildHoleMask(width, height, holes);

            if (fill)
            {
                if (factory.ColorCount < 3)
                    throw new ArgumentException("Need at least 3 colours to fill a board without matches.");
                FillWithoutMatches();
            }
        }

        /// <summary>
        /// Builds a board from an explicit colour layout — the workhorse of the unit tests.
        /// <paramref name="layout"/> is indexed [row, column] with row 0 at the TOP,
        /// so a test's array literal looks exactly like the board on screen.
        /// Use -1 for an empty cell. Pre-existing matches are allowed (cascade tests need them).
        /// </summary>
        public static Board FromLayout(int[,] layout, TileFactory factory)
        {
            int height = layout.GetLength(0);
            int width = layout.GetLength(1);

            var holes = new List<GridPosition>();
            for (int row = 0; row < height; row++)
                for (int col = 0; col < width; col++)
                    if (layout[row, col] == HoleCell)
                        holes.Add(new GridPosition(col, height - 1 - row));

            var board = new Board(width, height, factory, holes, fill: false);

            for (int row = 0; row < height; row++)
            {
                for (int col = 0; col < width; col++)
                {
                    int color = layout[row, col];
                    if (color >= 0)
                        board._tiles[col, height - 1 - row] = factory.Create(color); // flip: row 0 = top
                }
            }

            return board;
        }

        private static bool[,] BuildHoleMask(int width, int height, IEnumerable<GridPosition> holes)
        {
            if (holes == null)
                return null;

            bool[,] mask = null;
            foreach (GridPosition hole in holes)
            {
                if (hole.X < 0 || hole.X >= width || hole.Y < 0 || hole.Y >= height)
                    continue;
                mask ??= new bool[width, height];
                mask[hole.X, hole.Y] = true;
            }
            return mask;
        }

        /// <summary>Indexer — C#'s syntax for Java-style get(pos): board[pos] instead of board.getTile(pos).</summary>
        public Tile? this[GridPosition pos]
        {
            get
            {
                if (!IsInside(pos))
                    throw new ArgumentOutOfRangeException(nameof(pos), $"{pos} is outside the {Width}x{Height} board.");
                return _tiles[pos.X, pos.Y];
            }
        }

        public bool IsInside(GridPosition pos) =>
            pos.X >= 0 && pos.X < Width && pos.Y >= 0 && pos.Y < Height;

        /// <summary>True when the board has at least one hole (it is not a plain rectangle).</summary>
        public bool HasHoles => _holes != null;

        /// <summary>True for a cell cut out of the board. Off-board positions are not holes.</summary>
        public bool IsHole(GridPosition pos) => _holes != null && IsInside(pos) && _holes[pos.X, pos.Y];

        /// <summary>Inside the rectangle AND part of the board — where a candy can ever be.</summary>
        public bool IsPlayable(GridPosition pos) => IsInside(pos) && !IsHole(pos);

        /// <summary>
        /// The lowest playable row of a column — where ingredients leave the board.
        /// -1 for a column that is all holes.
        /// </summary>
        public int FloorY(int x)
        {
            for (int y = 0; y < Height; y++)
                if (!IsHole(new GridPosition(x, y)))
                    return y;
            return -1;
        }

        /// <summary>The highest playable row of a column (-1 when it is all holes).</summary>
        public int TopY(int x)
        {
            for (int y = Height - 1; y >= 0; y--)
                if (!IsHole(new GridPosition(x, y)))
                    return y;
            return -1;
        }

        /// <summary>True when the cell is its column's exit row (see <see cref="FloorY"/>).</summary>
        public bool IsFloor(GridPosition pos) => IsPlayable(pos) && pos.Y == FloorY(pos.X);

        /// <summary>
        /// Attaches the level's lock layer. The board consults it ONLY for mobility
        /// (gravity, shuffle, move search); BREAKING locks is the resolver's job —
        /// the same split JellyGrid uses.
        /// </summary>
        public void AttachLocks(LockGrid locks)
        {
            _locks = locks;
        }

        /// <summary>
        /// True when the cell can neither move nor be swapped: a locked candy, a
        /// planted blocker (chocolate, frosting, a fountain) or a hole. Immobile cells
        /// are pinned through shuffles and never offered as a move; blockers also act
        /// as floors for gravity — holes do NOT (<see cref="ApplyGravity"/> checks
        /// them first). Swirls are deliberately NOT here — they fall like candy.
        /// </summary>
        public bool IsImmobile(GridPosition pos)
        {
            if (IsHole(pos))
                return true;
            if (_locks != null && _locks.HasLock(pos))
                return true;
            return IsInside(pos) && _tiles[pos.X, pos.Y] is { } tile &&
                   (tile.Kind == TileKind.Chocolate || tile.Kind == TileKind.Frosting ||
                    tile.Kind == TileKind.ChocolateFountain);
        }

        /// <summary>
        /// Exchanges the contents of two cells. Purely mechanical — adjacency rules and
        /// "does this swap produce a match?" live with the caller (game layer / resolver),
        /// because the board shouldn't dictate game flow.
        /// </summary>
        public void Swap(GridPosition a, GridPosition b)
        {
            if (!IsInside(a) || !IsInside(b))
                throw new ArgumentOutOfRangeException($"Swap positions {a}/{b} must be on the board.");
            if (IsHole(a) || IsHole(b))
                throw new InvalidOperationException($"Cannot swap into a hole ({a}/{b}).");

            (_tiles[a.X, a.Y], _tiles[b.X, b.Y]) = (_tiles[b.X, b.Y], _tiles[a.X, a.Y]); // tuple swap, no temp
        }

        /// <summary>
        /// True when 2x2 squares count as matches for the move search
        /// (<see cref="WouldSwapMatch"/> / <see cref="FindPossibleMove"/>) and for
        /// <see cref="Shuffle"/>'s acceptance test. Set by the game layer when the
        /// board is paired with a FULL-mode resolver (factory + random), which
        /// clears squares and mints fish from them. Defaults to false: the classic
        /// resolver ignores squares, and the move search must never call a board
        /// "alive" for a shape its resolver ignores.
        /// </summary>
        public bool SquaresLive { get; private set; }

        public void SetSquaresLive(bool live) => SquaresLive = live;

        /// <summary>
        /// Tries the swap, checks for matches, then reverts. Lets the game layer
        /// validate a move without committing to it. With <see cref="SquaresLive"/>
        /// a square formed BY the swap counts too — matching the resolver's commit
        /// rule, so hints can point at fish moves and square-only boards aren't
        /// falsely shuffled.
        /// </summary>
        public bool WouldSwapMatch(GridPosition a, GridPosition b)
        {
            Swap(a, b);
            bool matches = FindMatches().Count > 0 || (SquaresLive && SwapFormedSquare(a, b));
            Swap(a, b);
            return matches;
        }

        /// <summary>
        /// True when a 2x2 square containing one of the swapped cells exists after
        /// the swap. Restricted to the swapped cells on purpose: a stale square
        /// elsewhere must not legalise an unrelated dud swap (post-shuffle boards
        /// are square-free by invariant, so this equals the resolver's rule).
        /// </summary>
        private bool SwapFormedSquare(GridPosition a, GridPosition b)
        {
            foreach (MatchSquare square in FindSquares())
                foreach (GridPosition pos in square.Positions)
                    if (pos.Equals(a) || pos.Equals(b))
                        return true;
            return false;
        }

        /// <summary>
        /// The first swap (as its two cells) that would create a match, or null if the
        /// board is dead. Powers both the idle hint and the no-moves shuffle. Testing
        /// each cell against only its right and upper neighbour covers every adjacent
        /// pair exactly once.
        /// </summary>
        public (GridPosition, GridPosition)? FindPossibleMove()
        {
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    var here = new GridPosition(x, y);

                    if (IsImmobile(here))
                        continue; // locked/chocolate cells can't be dragged — never suggest them

                    if (x + 1 < Width)
                    {
                        var right = new GridPosition(x + 1, y);
                        if (!IsImmobile(right) && (WouldSwapMatch(here, right) || IsActivationSwap(here, right)))
                            return (here, right);
                    }
                    if (y + 1 < Height)
                    {
                        var up = new GridPosition(x, y + 1);
                        if (!IsImmobile(up) && (WouldSwapMatch(here, up) || IsActivationSwap(here, up)))
                            return (here, up);
                    }
                }
            }
            return null;
        }

        /// <summary>True when at least one legal swap would create a match or fire a special combo.</summary>
        public bool HasPossibleMove() => FindPossibleMove().HasValue;

        /// <summary>
        /// True when swapping these two cells fires a special+special / bomb combo —
        /// always a legal move even with no colour match, so a board holding a colour
        /// bomb is never "dead".
        /// </summary>
        private bool IsActivationSwap(GridPosition a, GridPosition b) =>
            this[a] is { } tileA && this[b] is { } tileB && SwapRules.IsActivationSwap(tileA, tileB);

        /// <summary>
        /// Rearranges the EXISTING tiles (same colours, new cells) into a layout with no
        /// immediate matches and at least one possible move — the classic "no moves left,
        /// shuffle the board" recovery. Retries random permutations until both hold, with
        /// a safety cap for a degenerate colour mix. Randomness is injected so tests are
        /// deterministic.
        /// </summary>
        public void Shuffle(IRandom random)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));

            // Only MOBILE tiles take part — locked candies and chocolate stay planted,
            // and their cells are excluded from the redistribution entirely.
            var cells = new List<GridPosition>(Width * Height);
            var tiles = new List<Tile>(Width * Height);
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    var pos = new GridPosition(x, y);
                    if (IsImmobile(pos))
                        continue;
                    if (_tiles[x, y] is { } tile)
                    {
                        cells.Add(pos);
                        tiles.Add(tile);
                    }
                }
            }

            // Blind deals are cheap, but the acceptance test is strict and a crowded
            // palette makes a clean one rare: on the campaign's 8x8 board with four
            // colours (levels 1-3) only ~1 deal in 200 comes out settled. At 100 tries
            // that conceded a dirty board ~60% of the time — and a conceded board is
            // not cosmetic: the player's next move detonates a cascade they never made,
            // banking its points and objective credit. The loop still exits on the
            // first settled deal, so the common case costs exactly what it did before.
            const int maxAttempts = 2000;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                // Fisher–Yates, driven by the injected IRandom.
                for (int i = tiles.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
                }

                for (int i = 0; i < cells.Count; i++)
                    _tiles[cells[i].X, cells[i].Y] = tiles[i];

                if (IsSettledDeal())
                    return;
            }

            // Still stuck: repair rather than concede. Trading one offending tile for a
            // random other mobile tile converges where more blind deals would not — a
            // single bad run needs one cell moved, not a whole new permutation.
            const int maxRepairs = 400;
            for (int repair = 0; repair < maxRepairs && cells.Count > 1; repair++)
            {
                if (IsSettledDeal())
                    return;

                GridPosition source = FirstOffendingCell() ?? cells[random.Next(cells.Count)];
                GridPosition target = cells[random.Next(cells.Count)];
                if (target.Equals(source))
                    continue;
                (_tiles[source.X, source.Y], _tiles[target.X, target.Y]) =
                    (_tiles[target.X, target.Y], _tiles[source.X, source.Y]);
            }
            // Degenerate mix (e.g. two colours left on a wide board): accept the last
            // layout — the resolver clears whatever formed on the next settle.
        }

        /// <summary>
        /// The shuffle's acceptance test. A dealt board must have nothing already
        /// matched, no live 2x2 square (the <see cref="FillWithoutMatches"/> invariant —
        /// a pre-formed square would clear itself with no player input), no ingredient
        /// parked on the exit row (the resolver hands those in for free on the next
        /// move), and at least one move to make.
        /// </summary>
        private bool IsSettledDeal() =>
            FindMatches().Count == 0 &&
            (!SquaresLive || FindSquares().Count == 0) &&
            FirstFloorIngredient() == null &&
            HasPossibleMove();

        /// <summary>
        /// One movable cell that breaks the acceptance test, scanned in board order so
        /// the choice is platform-independent. Null when the only thing missing is a
        /// possible move — nothing specific to blame there, so the caller trades a
        /// random cell instead.
        /// </summary>
        private GridPosition? FirstOffendingCell()
        {
            if (FirstFloorIngredient() is { } floor)
                return floor;

            HashSet<GridPosition> matched = FindMatches();
            for (int x = 0; x < Width; x++)
            {
                for (int y = 0; y < Height; y++)
                {
                    var pos = new GridPosition(x, y);
                    if (!IsImmobile(pos) && matched.Contains(pos))
                        return pos;
                }
            }

            if (SquaresLive)
            {
                foreach (MatchSquare square in FindSquares())
                {
                    foreach (GridPosition pos in square.Positions)
                    {
                        if (!IsImmobile(pos))
                            return pos;
                    }
                }
            }

            return null;
        }

        /// <summary>A movable ingredient sitting on its column's exit row, if there is one.</summary>
        private GridPosition? FirstFloorIngredient()
        {
            for (int x = 0; x < Width; x++)
            {
                int floor = FloorY(x);
                if (floor < 0)
                    continue;
                var pos = new GridPosition(x, floor);
                if (_tiles[x, floor] is { } tile && tile.Kind == TileKind.Ingredient && !IsImmobile(pos))
                    return pos;
            }
            return null;
        }

        /// <summary>
        /// Finds every maximal straight run of 3+ same-coloured tiles, each reported
        /// separately with its length. An L / T shape is two overlapping runs (they
        /// share a cell). Knowing per-run lengths is what lets the game reward a
        /// "4-match" with bonus time, which a flattened position set can't express.
        /// </summary>
        public List<MatchRun> FindMatchRuns()
        {
            var runs = new List<MatchRun>();

            // Horizontal runs: walk each row, closing a run whenever the colour changes.
            for (int y = 0; y < Height; y++)
            {
                int runStart = 0;
                for (int x = 1; x <= Width; x++)
                {
                    bool continuesRun = x < Width && SameColor(x, y, x - 1, y);
                    if (continuesRun) continue;

                    if (x - runStart >= MinMatchLength && _tiles[runStart, y].HasValue)
                    {
                        var positions = new List<GridPosition>(x - runStart);
                        for (int i = runStart; i < x; i++)
                            positions.Add(new GridPosition(i, y));
                        runs.Add(new MatchRun(positions));
                    }
                    runStart = x;
                }
            }

            // Vertical runs: same scan, transposed.
            for (int x = 0; x < Width; x++)
            {
                int runStart = 0;
                for (int y = 1; y <= Height; y++)
                {
                    bool continuesRun = y < Height && SameColor(x, y, x, y - 1);
                    if (continuesRun) continue;

                    if (y - runStart >= MinMatchLength && _tiles[x, runStart].HasValue)
                    {
                        var positions = new List<GridPosition>(y - runStart);
                        for (int i = runStart; i < y; i++)
                            positions.Add(new GridPosition(x, i));
                        runs.Add(new MatchRun(positions));
                    }
                    runStart = y;
                }
            }

            return runs;
        }

        /// <summary>
        /// Every 2x2 block of same-coloured PLAIN candies (normals and timer bombs —
        /// clearing a bomb is defusing it) — the square shape that mints a jelly
        /// fish. Striped/wrapped/fish members disqualify a square: squares seed on
        /// every resolver wave, and a colour-only rule let incidental refill squares
        /// consume a just-earned special with no player input. Matching a special in
        /// a straight RUN remains the deliberate activation path. Reported in scan
        /// order (x, then y); overlapping blocks all appear and the analyzer's
        /// spent-cell rules pick the winners.
        /// </summary>
        public List<MatchSquare> FindSquares()
        {
            var squares = new List<MatchSquare>();
            for (int x = 0; x + 1 < Width; x++)
            {
                for (int y = 0; y + 1 < Height; y++)
                {
                    if (SameColor(x, y, x + 1, y) && SameColor(x, y, x, y + 1) &&
                        SameColor(x, y, x + 1, y + 1) &&
                        IsPlainAt(x, y) && IsPlainAt(x + 1, y) &&
                        IsPlainAt(x, y + 1) && IsPlainAt(x + 1, y + 1))
                    {
                        squares.Add(new MatchSquare(new[]
                        {
                            new GridPosition(x, y), new GridPosition(x + 1, y),
                            new GridPosition(x, y + 1), new GridPosition(x + 1, y + 1),
                        }));
                    }
                }
            }
            return squares;
        }

        private bool IsPlainAt(int x, int y) =>
            _tiles[x, y] is { } tile && tile.IsPlainCandy;

        /// <summary>
        /// Every cell that is part of a match, de-duplicated (an L / T shape's shared
        /// corner appears once). Built on <see cref="FindMatchRuns"/> so the two can
        /// never disagree.
        /// </summary>
        public HashSet<GridPosition> FindMatches()
        {
            var matched = new HashSet<GridPosition>();
            foreach (MatchRun run in FindMatchRuns())
                foreach (GridPosition pos in run.Positions)
                    matched.Add(pos);
            return matched;
        }

        /// <summary>
        /// Places a tile directly into a cell, replacing whatever was there. Used by
        /// the resolver to morph a matched tile into a freshly minted special candy.
        /// </summary>
        public void SetTile(GridPosition pos, Tile tile)
        {
            if (!IsInside(pos))
                throw new ArgumentOutOfRangeException(nameof(pos), $"{pos} is outside the {Width}x{Height} board.");
            if (IsHole(pos))
                throw new InvalidOperationException($"{pos} is a hole; nothing can be placed there.");
            _tiles[pos.X, pos.Y] = tile;
        }

        /// <summary>Removes the tiles at the given positions, leaving empty (null) cells.</summary>
        public void ClearTiles(IEnumerable<GridPosition> positions)
        {
            foreach (GridPosition pos in positions)
            {
                if (!IsInside(pos))
                    throw new ArgumentOutOfRangeException(nameof(positions), $"{pos} is outside the board.");
                _tiles[pos.X, pos.Y] = null;
            }
        }

        /// <summary>
        /// Lets every tile fall straight down into the empty cells below it.
        /// Returns one <see cref="TileFall"/> per tile that moved, so the view layer
        /// can animate exactly what happened instead of re-deriving it.
        /// </summary>
        public List<TileFall> ApplyGravity()
        {
            var falls = new List<TileFall>();

            for (int x = 0; x < Width; x++)
            {
                int writeY = NextSlot(x, 0); // lowest cell not yet settled in this column
                for (int y = 0; y < Height; y++)
                {
                    // Holes are neither source nor target: a candy above one falls
                    // straight through to the next playable cell below.
                    if (IsHole(new GridPosition(x, y)))
                        continue;

                    // Immobile cells (locked candy, chocolate) are FLOORS: they never
                    // move, and nothing above them may fall past — the column's
                    // compaction restarts just above them.
                    if (IsImmobile(new GridPosition(x, y)))
                    {
                        writeY = NextSlot(x, y + 1);
                        continue;
                    }

                    // Pattern matching: "is { } tile" reads as "is non-null; bind to tile".
                    if (_tiles[x, y] is { } tile)
                    {
                        if (y != writeY)
                        {
                            _tiles[x, writeY] = tile;
                            _tiles[x, y] = null;
                            falls.Add(new TileFall(tile, new GridPosition(x, y), new GridPosition(x, writeY)));
                        }
                        writeY = NextSlot(x, writeY + 1);
                    }
                }
            }

            return falls;
        }

        /// <summary>The first non-hole row at or above <paramref name="fromY"/> in column x (Height if none).</summary>
        private int NextSlot(int x, int fromY)
        {
            int y = fromY;
            while (y < Height && _holes != null && _holes[x, y])
                y++;
            return y;
        }

        /// <summary>
        /// Fills every remaining empty cell with a fresh tile from the factory.
        /// Call after <see cref="ApplyGravity"/>, so the gaps are all at the top of
        /// their columns. Each spawn records how many rows ABOVE the board it should
        /// visually start, letting the view drop new tiles in from off-screen.
        /// </summary>
        public List<TileSpawn> Refill() => Refill(neutral: false);

        /// <summary>
        /// Adaptive difficulty's refill strength, in thousandths (see
        /// <see cref="SpawnPolicy"/>). 0 — the default, and every test's — is the
        /// plain uniform roll, bit-identical to a board that never heard of it.
        /// </summary>
        public int SpawnAssist { get; private set; }

        public void SetSpawnAssist(int assistMilli) => SpawnAssist = SpawnPolicy.Clamp(assistMilli);

        /// <summary>
        /// <paramref name="neutral"/> forces the uniform roll whatever the assist —
        /// the Sugar Crush finale is a payout, and must not be skill-skewed.
        /// </summary>
        public List<TileSpawn> Refill(bool neutral)
        {
            var spawns = new List<TileSpawn>();
            bool weighted = !neutral && SpawnAssist != 0;

            for (int x = 0; x < Width; x++)
            {
                int spawnHeight = 1; // first new tile in a column starts 1 row above the top
                for (int y = 0; y < Height; y++)
                {
                    if (_tiles[x, y] == null && !(_holes != null && _holes[x, y]))
                    {
                        Tile tile = weighted
                            ? _factory.CreateWeighted(SpawnPolicy.Weights(this, new GridPosition(x, y),
                                                                          _factory.ColorCount, SpawnAssist))
                            : _factory.Create();
                        _tiles[x, y] = tile;
                        spawns.Add(new TileSpawn(tile, new GridPosition(x, y), spawnHeight++));
                    }
                }
            }

            return spawns;
        }

        private bool SameColor(int x1, int y1, int x2, int y2)
        {
            Tile? a = _tiles[x1, y1];
            Tile? b = _tiles[x2, y2];
            // ColorIndex >= 0 excludes colour bombs (NoColor): two adjacent bombs
            // must never count as a colour match.
            return a.HasValue && b.HasValue &&
                   a.Value.ColorIndex >= 0 && a.Value.ColorIndex == b.Value.ColorIndex;
        }

        /// <summary>
        /// Initial fill that never produces a starting match: filling left-to-right,
        /// bottom-to-top, a new tile can only complete a run with the two cells to its
        /// left / the two below, or a 2x2 SQUARE with its left + below-left + below
        /// neighbours — so we exclude those colours when they already align. The set
        /// still never exceeds 2 colours (the square exclusion only fires when its
        /// three cells agree, and any run exclusion then names the SAME colour),
        /// hence the unchanged 3-colour minimum.
        /// </summary>
        private void FillWithoutMatches()
        {
            var excluded = new HashSet<int>();

            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    if (_holes != null && _holes[x, y])
                        continue; // stays null forever — and null breaks every run below

                    excluded.Clear();

                    if (x >= 2 && SameColor(x - 1, y, x - 2, y))
                        excluded.Add(_tiles[x - 1, y].Value.ColorIndex);

                    if (y >= 2 && SameColor(x, y - 1, x, y - 2))
                        excluded.Add(_tiles[x, y - 1].Value.ColorIndex);

                    if (x >= 1 && y >= 1 && SameColor(x - 1, y, x - 1, y - 1) &&
                        SameColor(x - 1, y, x, y - 1))
                        excluded.Add(_tiles[x - 1, y].Value.ColorIndex);

                    _tiles[x, y] = excluded.Count == 0
                        ? _factory.Create()
                        : _factory.CreateExcluding(excluded);
                }
            }
        }
    }
}
