using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Core;
using NUnit.Framework;
namespace Match3.Tests
{
    /// <summary>
    /// The measurement behind the shaped-board tuning (LevelCurve's move cuts and
    /// level 50's shape): every level 21-60 played by a longest-run-greedy bot on 40
    /// seeded boards, once with its shape and once as a plain rectangle, printing
    /// win rate and moves to spare. EXPLICIT — about 30 s, so it never slows the
    /// suite; run it by name:
    ///   dotnet test tests/Match3.Core.Tests --filter ShapeDifficultyReport
    ///     --logger "console;verbosity=detailed"
    /// The bot is far weaker than a person (it ignores jelly and specials), so read
    /// the numbers RELATIVELY: shaped vs its own rectangle, early act vs late act.
    /// </summary>
    public sealed class ShapeDifficultyReport
    {
        static (GridPosition, GridPosition)? Greedy(Board board)
        {
            (GridPosition, GridPosition)? best = null; int bestLen = 0;
            for (int x = 0; x < board.Width; x++) for (int y = 0; y < board.Height; y++)
            {
                var h = new GridPosition(x, y); if (board.IsImmobile(h)) continue;
                foreach (var t in new[] { new GridPosition(x + 1, y), new GridPosition(x, y + 1) })
                {
                    if (!board.IsInside(t) || board.IsImmobile(t)) continue;
                    board.Swap(h, t);
                    int len = 0;
                    foreach (var r in board.FindMatchRuns()) if (r.Positions.Contains(h) || r.Positions.Contains(t)) len += r.Positions.Count;
                    if (len == 0 && board.FindSquares().Any(sq => sq.Positions.Contains(h) || sq.Positions.Contains(t))) len = 1;
                    board.Swap(h, t);
                    if (len > bestLen) { bestLen = len; best = (h, t); }
                }
            }
            return best;
        }
        static (double win, double movesLeft) Play(LevelParameters p, bool shaped, int boards)
        {
            int wins = 0; int left = 0;
            for (int seed = 0; seed < boards; seed++)
            {
                var holes = shaped ? p.HoleCells : Array.Empty<GridPosition>();
                var random = new SystemRandom(seed * 7919 + 1);
                var factory = new TileFactory(p.ColorCount, random);
                var board = new Board(8, 8, factory, holes);
                board.SetSquaresLive(true);
                var resolver = new CascadeResolver(new ScoreConfig(10, 1), factory, random);
                JellyGrid jelly = p.JellyRows > 0 ? JellyGrid.BottomRows(8, 8, p.JellyRows, p.JellyLayers, holes) : null;
                resolver.AttachJelly(jelly);
                var objs = p.Objectives.Select(o => o.Type == ObjectiveType.ClearJelly && jelly != null ? new Objective(o.Type, 0, jelly.TotalRemaining) : o).ToArray();
                var tracker = new ObjectiveTracker(objs);
                int move = 0;
                for (; move < p.MovesLimit && !tracker.AllComplete; move++)
                {
                    var pick = Greedy(board);
                    if (pick == null) { board.Shuffle(random); pick = Greedy(board); if (pick == null) break; }
                    var (f, t) = pick.Value;
                    board.Swap(f, t);
                    var res = resolver.ResolveSwap(board, f, t);
                    if (!res.HadMatches) board.Swap(f, t);
                    foreach (var st in res.Steps) tracker.Consume(st);
                }
                if (tracker.AllComplete) { wins++; left += p.MovesLimit - move; }
            }
            return (wins * 100.0 / boards, wins > 0 ? left / (double)wins : 0);
        }
        [Test, Explicit("measurement, ~30 s")]
        public void Measure()
        {
            for (int level = 21; level <= 60; level++)
            {
                var p = LevelCurve.For(level);
                var rect = Play(p, false, 40);
                string shapedTxt = "";
                if (p.HoleCells.Count > 0) { var sh = Play(p, true, 40); shapedTxt = $"shaped {sh.win,5:F0}% (left {sh.movesLeft:F1})  holes={p.HoleCells.Count}"; }
                TestContext.Progress.WriteLine($"L{level} moves={p.MovesLimit} rect {rect.win,5:F0}% (left {rect.movesLeft:F1})  {shapedTxt}  {LevelDifficultyRules.For(level)}");
            }
        }
    }
}
