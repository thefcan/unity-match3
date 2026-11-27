using System;

namespace Match3.Core
{
    /// <summary>
    /// The refill lever of adaptive difficulty: how likely each colour is to drop
    /// into a cell, given the board around it and a bounded ASSIST strength in
    /// thousandths (+600 = most help, -300 = most push, 0 = today's uniform roll).
    ///
    /// Pure over the board state, integer-only, one random draw per spawn — so a
    /// seeded game stays reproducible, and assist 0 never even reaches this code
    /// (Board.Refill takes the untouched uniform path). Two signals per colour:
    ///   M = 1 when dropping it here completes a run of 3+ (or a live 2x2) with the
    ///       candies already in place — an immediate free cascade;
    ///   N = same-colour neighbours among the 8 around the cell (capped at 3) —
    ///       material for the player's next move.
    /// Help raises both; push only lowers M (fewer free cascades) and never touches
    /// N, so pushing never starves the board of moves. Every colour keeps a weight
    /// of at least <see cref="MinWeight"/>: nothing is ever made impossible.
    /// </summary>
    public static class SpawnPolicy
    {
        public const int MaxAssist = 600;
        public const int MinAssist = -300;
        public const int BaseWeight = 100;
        public const int MinWeight = 40;

        // Tuned with the explicit SpawnBiasReport (see AdaptiveTests).
        public const int HelpMatchWeight = 60;
        public const int HelpNeighbourWeight = 15;
        public const int PushMatchWeight = 120;

        public static int Clamp(int assistMilli) => Math.Max(MinAssist, Math.Min(MaxAssist, assistMilli));

        /// <summary>One weight per colour for a spawn at <paramref name="cell"/>.</summary>
        public static int[] Weights(Board board, GridPosition cell, int colorCount, int assistMilli)
        {
            if (board == null) throw new ArgumentNullException(nameof(board));
            int assist = Clamp(assistMilli);
            var weights = new int[colorCount];
            for (int color = 0; color < colorCount; color++)
            {
                int m = CompletesMatch(board, cell, color) ? 1 : 0;
                int n = Math.Min(3, SameNeighbours(board, cell, color));
                int w = assist >= 0
                    ? BaseWeight + assist * (HelpMatchWeight * m + HelpNeighbourWeight * n) / 1000
                    : BaseWeight + assist * (PushMatchWeight * m) / 1000;
                weights[color] = Math.Max(MinWeight, w);
            }
            return weights;
        }

        /// <summary>True when <paramref name="color"/> at <paramref name="cell"/> completes a run of 3+ or a live square.</summary>
        public static bool CompletesMatch(Board board, GridPosition cell, int color)
        {
            int Run(int dx, int dy)
            {
                int length = 0;
                var p = new GridPosition(cell.X + dx, cell.Y + dy);
                while (Is(board, p, color))
                {
                    length++;
                    p = new GridPosition(p.X + dx, p.Y + dy);
                }
                return length;
            }

            if (Run(-1, 0) + Run(1, 0) >= 2 || Run(0, -1) + Run(0, 1) >= 2)
                return true;

            if (!board.SquaresLive)
                return false;
            for (int sx = -1; sx <= 0; sx++)
            {
                for (int sy = -1; sy <= 0; sy++)
                {
                    bool square = true;
                    for (int ox = 0; ox <= 1 && square; ox++)
                    {
                        for (int oy = 0; oy <= 1 && square; oy++)
                        {
                            var p = new GridPosition(cell.X + sx + ox, cell.Y + sy + oy);
                            if (p.Equals(cell))
                                continue;
                            square = Is(board, p, color) && board[p].Value.IsPlainCandy;
                        }
                    }
                    if (square)
                        return true;
                }
            }
            return false;
        }

        private static int SameNeighbours(Board board, GridPosition cell, int color)
        {
            int count = 0;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if ((dx != 0 || dy != 0) && Is(board, new GridPosition(cell.X + dx, cell.Y + dy), color))
                        count++;
            return count;
        }

        private static bool Is(Board board, GridPosition pos, int color) =>
            board.IsInside(pos) && board[pos] is { } tile && tile.ColorIndex >= 0 && tile.ColorIndex == color;
    }

    /// <summary>What one concluded moves-mode attempt tells the skill model.</summary>
    public readonly struct AttemptReport
    {
        public int Level { get; }
        public bool Won { get; }
        public int MovesBudget { get; }
        public int MovesLeft { get; }
        /// <summary>0..1: how much of the goals the attempt got done (1 on a win).</summary>
        public float ObjectiveFraction { get; }
        public bool RescueUsed { get; }
        /// <summary>In-level boosters spent plus pre-level boosters that landed.</summary>
        public int BoostersUsed { get; }
        /// <summary>The level already had stars before this attempt.</summary>
        public bool IsReplay { get; }

        public AttemptReport(int level, bool won, int movesBudget, int movesLeft, float objectiveFraction,
                             bool rescueUsed, int boostersUsed, bool isReplay)
        {
            Level = level;
            Won = won;
            MovesBudget = Math.Max(1, movesBudget);
            MovesLeft = Math.Max(0, movesLeft);
            ObjectiveFraction = Math.Max(0f, Math.Min(1f, objectiveFraction));
            RescueUsed = rescueUsed;
            BoostersUsed = Math.Max(0, boostersUsed);
            IsReplay = isReplay;
        }
    }

    /// <summary>
    /// The skill model behind adaptive difficulty — deliberately invisible to the
    /// player. A rating 0..1000 (500 = average) moves toward each attempt's result
    /// against what the level's label says to expect, like an Elo/EMA: recent play
    /// counts most. A separate STRUGGLE counter tracks consecutive fails on one
    /// level and buys mercy that resets on the first win. Pure on MetaState.
    /// </summary>
    public static class SkillRules
    {
        public const int NeutralRating = 500;
        /// <summary>Samples before the rating is trusted to steer at all.</summary>
        public const int ColdStartSamples = 5;
        /// <summary>Levels the adaptation never pushes: the first ten teach the game.</summary>
        public const int GentleLevels = 10;

        /// <summary>Folds a concluded attempt into the rating and the struggle counter.</summary>
        public static void Record(MetaState state, AttemptReport report)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            int movesUsed = report.MovesBudget - report.MovesLeft;
            // An early bail-out (a bomb at move 3, a fail barely begun) says nothing
            // about skill — and ignoring it means failing on purpose buys nothing.
            if (!report.Won && movesUsed * 2 < report.MovesBudget)
                return;

            int outcome = Outcome(report);
            int expected = Expected(report.Level);
            int k = state.SkillSamples < 10 ? 150 : 80;
            if (report.IsReplay)
                k /= 2; // replays count half: an old level says less about today's skill
            state.SkillRating = Math.Max(0, Math.Min(1000, state.SkillRating + k * (outcome - expected) / 1000));
            state.SkillSamples++;

            if (report.Won)
            {
                state.StruggleFails = 0;
                state.StruggleLevel = 0;
            }
            else if (!report.IsReplay)
            {
                if (state.StruggleLevel != report.Level)
                {
                    state.StruggleLevel = report.Level;
                    state.StruggleFails = 0;
                }
                state.StruggleFails++;
            }
        }

        /// <summary>
        /// The attempt's result in thousandths: a win is 600-1000 by moves to spare
        /// (30% of the budget left is a full 1000); a win that needed a rescue or
        /// boosters is marked down toward 450; a fail is 0-250 by how far it got.
        /// </summary>
        public static int Outcome(AttemptReport report)
        {
            if (!report.Won)
                return (int)(250f * report.ObjectiveFraction);
            if (report.RescueUsed)
                return 450;
            int spare = Math.Min(1000, report.MovesLeft * 1000 * 10 / (3 * report.MovesBudget));
            int outcome = 600 + 400 * spare / 1000;
            return Math.Max(450, outcome - 50 * report.BoostersUsed);
        }

        /// <summary>What the level's own label leads us to expect of an average player.</summary>
        public static int Expected(int level)
        {
            switch (LevelDifficultyRules.For(level))
            {
                case LevelDifficulty.SuperHard: return 400;
                case LevelDifficulty.Hard: return 500;
                default: return 600;
            }
        }

        /// <summary>
        /// The assist (thousandths, see <see cref="SpawnPolicy"/>) for an attempt at
        /// <paramref name="level"/>, frozen at level start. Positive = help.
        /// </summary>
        public static int AssistFor(MetaState state, int level)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));

            int skill = 0;
            if (state.SkillSamples >= ColdStartSamples && Math.Abs(state.SkillRating - NeutralRating) >= 100)
                skill = (NeutralRating - state.SkillRating) * 4 / 5; // -400 .. +400

            int mercy = state.StruggleLevel == level ? Math.Min(450, 150 * Math.Max(0, state.StruggleFails - 1)) : 0;

            int assist = SpawnPolicy.Clamp(skill + mercy);
            if (mercy > 0)
                assist = Math.Max(assist, mercy);

            // Never push where a push would be unfair: the tutorial stretch, and the
            // labelled levels (their HARD tag already promises measured difficulty).
            if (level <= GentleLevels || LevelDifficultyRules.For(level) != LevelDifficulty.Normal)
                assist = Math.Max(0, assist);
            return assist;
        }
    }
}
