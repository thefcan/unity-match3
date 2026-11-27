using System.Linq;
using Match3.Core;
using NUnit.Framework;

namespace Match3.Tests
{
    /// <summary>
    /// The measurement behind adaptive difficulty's caps: twelve campaign levels
    /// from chapters 1-3, played by <see cref="GreedyBot"/> on 100 seeded boards at
    /// five refill assists, printing win rate, moves to spare, shuffles and stars.
    /// EXPLICIT (about a minute) — run it by name:
    ///   dotnet test tests/Match3.Core.Tests --filter SpawnBiasReport
    ///     --logger "console;verbosity=detailed"
    /// It also asserts the shape a tuning must keep: wins never FALL as help rises
    /// (beyond noise), push costs at most 15 points of win rate, full help adds at
    /// most 25, and push never makes the board shuffle much more.
    /// </summary>
    public sealed class SpawnBiasReport
    {
        // Chapters 1-3 only: GreedyBot does not plant blockers, so chocolate, cherries,
        // frosting and eggs goals (chapters 4-6) would read 0% at every assist.
        private static readonly int[] Levels = { 8, 12, 15, 18, 25, 28, 33, 37, 45, 48, 55, 58 };
        private static readonly int[] Assists = { -300, -150, 0, 300, 600 };
        private const int Boards = 100;

        [Test, Explicit("measurement, ~60 s")]
        public void Measure()
        {
            var win = new double[Assists.Length];
            var shuffles = new double[Assists.Length];
            foreach (int level in Levels)
            {
                LevelParameters p = LevelCurve.For(level);
                var line = new System.Text.StringBuilder($"L{level,-4}");
                for (int a = 0; a < Assists.Length; a++)
                {
                    GreedyBot.Result[] games = Enumerable.Range(0, Boards).Select(s => GreedyBot.Play(p, s, Assists[a])).ToArray();
                    double w = games.Count(g => g.Won) * 100.0 / Boards;
                    double left = games.Where(g => g.Won).Select(g => (double)g.MovesLeft).DefaultIfEmpty(0).Average();
                    double three = games.Count(g => g.Stars == 3) * 100.0 / Boards;
                    win[a] += w / Levels.Length;
                    shuffles[a] += games.Average(g => g.Shuffles) / Levels.Length;
                    line.Append($" | a={Assists[a],4}: {w,3:F0}% left {left,4:F1} 3*{three,3:F0}%");
                }
                TestContext.Progress.WriteLine(line.ToString());
            }

            TestContext.Progress.WriteLine("MEAN " + string.Join(" | ",
                Assists.Select((a, i) => $"a={a}: win {win[i]:F1}% shuffles {shuffles[i]:F2}")));

            int zero = System.Array.IndexOf(Assists, 0);
            for (int i = 1; i < Assists.Length; i++)
                Assert.That(win[i], Is.GreaterThanOrEqualTo(win[i - 1] - 2.0), "wins must not fall as help rises");
            Assert.That(win[0], Is.GreaterThanOrEqualTo(win[zero] - 15.0), "push is capped");
            Assert.That(win[Assists.Length - 1], Is.LessThanOrEqualTo(win[zero] + 25.0), "help is capped");
            Assert.That(shuffles[0], Is.LessThanOrEqualTo(shuffles[zero] * 1.25 + 0.05), "push never starves the board");
        }
    }
}
