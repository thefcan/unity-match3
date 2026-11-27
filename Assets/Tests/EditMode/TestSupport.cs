using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Core;

namespace Match3.Tests
{
    /// <summary>
    /// Readable colour names for board layouts in tests.
    /// Used via "using static Match3.Tests.TestColors;" — C#'s version of Java's static import —
    /// so layout literals read like a picture of the board.
    /// </summary>
    public static class TestColors
    {
        public const int A = 0;
        public const int B = 1;
        public const int C = 2;
        public const int D = 3;
        public const int E = 4;
        public const int _ = -1; // empty cell
        public const int X = Board.HoleCell; // a cell cut out of the board
    }

    /// <summary>
    /// A fully scripted IRandom: returns a fixed sequence of values, then throws.
    /// Makes refill colours during cascades 100% deterministic — no flaky tests.
    /// </summary>
    public sealed class SequenceRandom : IRandom
    {
        private readonly int[] _values;
        private int _index;

        public SequenceRandom(params int[] values)
        {
            _values = values ?? throw new ArgumentNullException(nameof(values));
        }

        public int Next(int maxExclusive)
        {
            if (_index >= _values.Length)
                throw new InvalidOperationException(
                    $"SequenceRandom exhausted after {_values.Length} draws — the test consumed more randomness than scripted.");

            int value = _values[_index++];
            if (value < 0 || value >= maxExclusive)
                throw new InvalidOperationException(
                    $"Scripted value {value} is out of range [0, {maxExclusive}).");

            return value;
        }
    }

    public static class TestFactories
    {
        /// <summary>Factory with seeded pseudo-randomness — reproducible but realistic.</summary>
        public static TileFactory Seeded(int colorCount = 5, int seed = 0) =>
            new TileFactory(colorCount, new SystemRandom(seed));

        /// <summary>Factory whose random draws are fully scripted.</summary>
        public static TileFactory Scripted(int colorCount = 5, params int[] draws) =>
            new TileFactory(colorCount, new SequenceRandom(draws));
    }

    /// <summary>
    /// The measurement bot behind the explicit report tests: it takes the swap
    /// whose runs (or, failing that, a 2x2) are longest. Far weaker than a person —
    /// it ignores jelly, specials and planning — so read its numbers RELATIVELY.
    /// </summary>
    public static class GreedyBot
    {
        public static (GridPosition, GridPosition)? Pick(Board board)
        {
            (GridPosition, GridPosition)? best = null;
            int bestLength = 0;
            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    var here = new GridPosition(x, y);
                    if (board.IsImmobile(here)) continue;
                    foreach (GridPosition there in new[] { new GridPosition(x + 1, y), new GridPosition(x, y + 1) })
                    {
                        if (!board.IsInside(there) || board.IsImmobile(there)) continue;
                        board.Swap(here, there);
                        int length = 0;
                        foreach (MatchRun run in board.FindMatchRuns())
                            if (run.Positions.Contains(here) || run.Positions.Contains(there))
                                length += run.Positions.Count;
                        if (length == 0 && board.FindSquares().Any(s => s.Positions.Contains(here) || s.Positions.Contains(there)))
                            length = 1;
                        board.Swap(here, there);
                        if (length > bestLength) { bestLength = length; best = (here, there); }
                    }
                }
            }
            return best;
        }

        public struct Result
        {
            public bool Won;
            public int MovesLeft;
            public int Shuffles;
            public int Stars;
        }

        /// <summary>One game of a campaign level, with its shape and jelly, at a refill assist.</summary>
        public static Result Play(LevelParameters p, int seed, int assist = 0, bool shaped = true)
        {
            IReadOnlyList<GridPosition> holes = shaped ? p.HoleCells : Array.Empty<GridPosition>();
            var random = new SystemRandom(seed * 7919 + 1);
            var factory = new TileFactory(p.ColorCount, random);
            var board = new Board(p.Width, p.Height, factory, holes);
            board.SetSquaresLive(true);
            board.SetSpawnAssist(assist);
            var resolver = new CascadeResolver(new ScoreConfig(10, 1), factory, random);
            JellyGrid jelly = p.JellyRows > 0 ? JellyGrid.BottomRows(p.Width, p.Height, p.JellyRows, p.JellyLayers, holes) : null;
            resolver.AttachJelly(jelly);
            Objective[] goals = p.Objectives
                .Select(o => o.Type == ObjectiveType.ClearJelly && jelly != null ? new Objective(o.Type, 0, jelly.TotalRemaining) : o)
                .ToArray();
            var tracker = new ObjectiveTracker(goals);

            var result = new Result();
            int move = 0;
            for (; move < p.MovesLimit && !tracker.AllComplete; move++)
            {
                (GridPosition, GridPosition)? pick = Pick(board);
                if (pick == null)
                {
                    board.Shuffle(random);
                    result.Shuffles++;
                    pick = Pick(board);
                    if (pick == null) break;
                }
                (GridPosition from, GridPosition to) = pick.Value;
                board.Swap(from, to);
                ResolutionResult resolved = resolver.ResolveSwap(board, from, to);
                if (!resolved.HadMatches) board.Swap(from, to);
                foreach (CascadeStep step in resolved.Steps) tracker.Consume(step);
            }
            result.Won = tracker.AllComplete;
            result.MovesLeft = result.Won ? p.MovesLimit - move : 0;
            result.Stars = result.Won ? StarCalculator.Calculate(tracker.Score, p.StarScores.ToArray()) : 0;
            return result;
        }
    }
}
