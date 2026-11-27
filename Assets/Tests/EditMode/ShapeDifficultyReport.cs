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
        static (double win, double movesLeft) Play(LevelParameters p, bool shaped, int boards)
        {
            int wins = 0, left = 0;
            for (int seed = 0; seed < boards; seed++)
            {
                GreedyBot.Result r = GreedyBot.Play(p, seed, 0, shaped);
                if (r.Won) { wins++; left += r.MovesLeft; }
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
