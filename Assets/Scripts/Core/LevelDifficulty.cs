using System;
using System.Collections.Generic;

namespace Match3.Core
{
    /// <summary>How hard a level is billed — a LABEL, never a rule: nothing plays differently.</summary>
    public enum LevelDifficulty
    {
        Normal,
        Hard,
        SuperHard,
    }

    /// <summary>
    /// The genre's "Hard level" / "Super Hard level" markers. Predecessors flag their
    /// spikes so a run of failures reads as "this one is hard" rather than "I got
    /// worse"; without the label a player meets the wall unannounced.
    ///
    /// The rule is structural — chapter 1 is exempt (it is where people learn the
    /// game), the last two levels before a chapter finale are Hard, the finale itself
    /// is Super Hard — but it is not arbitrary: it is where <see cref="LevelCurve"/>
    /// actually spikes. Objective load per move climbs through every late chapter and
    /// peaks at its 20th level (the 120-level campaign has 15 such levels, 12.5%).
    /// <see cref="LoadPerMove"/> makes that measurable, and a test pins every labelled
    /// level at or above its chapter's median, so a curve edit that flattens a spike
    /// also has to drop its label.
    /// </summary>
    public static class LevelDifficultyRules
    {
        public static LevelDifficulty For(int level)
        {
            if (level < 1) throw new ArgumentOutOfRangeException(nameof(level), "Levels are 1-based.");

            int chapter = (level - 1) / LevelCurve.ChapterLength;
            int cl = (level - 1) % LevelCurve.ChapterLength + 1;
            if (chapter == 0 || level > LevelCurve.LevelCount)
                return LevelDifficulty.Normal;
            if (cl == LevelCurve.ChapterLength)
                return LevelDifficulty.SuperHard;
            return cl >= LevelCurve.ChapterLength - 2 ? LevelDifficulty.Hard : LevelDifficulty.Normal;
        }

        /// <summary>
        /// Non-score objective units the level asks for, per move it gives. Score goals
        /// are left out: points scale with cascades, units do not.
        /// </summary>
        public static float LoadPerMove(LevelParameters parameters)
        {
            int load = 0;
            foreach (Objective objective in parameters.Objectives)
                if (objective.Type != ObjectiveType.Score)
                    load += objective.TargetAmount;
            return parameters.MovesLimit <= 0 ? 0f : (float)load / parameters.MovesLimit;
        }

        /// <summary>The caption shown on the map and in the HUD; null for normal levels.</summary>
        public static string Caption(LevelDifficulty difficulty)
        {
            switch (difficulty)
            {
                case LevelDifficulty.Hard: return "HARD";
                case LevelDifficulty.SuperHard: return "SUPER HARD";
                default: return null;
            }
        }
    }

    /// <summary>
    /// Objective wording, shared by every screen that names a goal: the level intro
    /// card ("Clear 16 jelly"), the fail panel ("still needed: 12 jelly") and the
    /// HUD's text fallback. One table, so the three can never describe the same goal
    /// three different ways.
    /// </summary>
    public static class ObjectiveText
    {
        private static readonly string[] ColorNames = { "red", "green", "blue", "yellow", "purple" };

        private static string ColorName(int index) =>
            ColorNames[Math.Max(0, Math.Min(index, ColorNames.Length - 1))];

        /// <summary>The goal as an instruction: "Collect 22 red candies".</summary>
        public static string Goal(Objective objective)
        {
            int n = objective.TargetAmount;
            switch (objective.Type)
            {
                case ObjectiveType.Score: return $"Score {Thousands(n)} points";
                case ObjectiveType.CollectColor: return $"Collect {n} {ColorName(objective.ColorIndex)} candies";
                case ObjectiveType.ClearJelly: return $"Clear {n} jelly";
                case ObjectiveType.ClearChocolate: return $"Crush {n} chocolate";
                case ObjectiveType.CollectIngredients: return $"Bring down {n} {Plural(n, "ingredient")}";
                case ObjectiveType.ClearFrosting: return $"Peel {n} frosting {Plural(n, "layer")}";
                case ObjectiveType.HatchEggs: return $"Hatch {n} mystery {Plural(n, "egg")}";
                case ObjectiveType.MakeStriped: return $"Make {n} striped {Plural(n, "candy", "candies")}";
                case ObjectiveType.MakeWrapped: return $"Make {n} wrapped {Plural(n, "candy", "candies")}";
                case ObjectiveType.MakeColorBomb: return $"Make {n} colour {Plural(n, "bomb")}";
                default: return $"{objective.Type} {n}";
            }
        }

        /// <summary>
        /// What is left of the goal, as a noun phrase: "12 jelly", "3 red candies",
        /// "1,240 points". Null when the goal is met — a finished goal is not news.
        /// </summary>
        public static string Remaining(Objective objective, int progress)
        {
            int left = objective.TargetAmount - Math.Max(0, progress);
            if (left <= 0)
                return null;

            switch (objective.Type)
            {
                case ObjectiveType.Score: return $"{Thousands(left)} points";
                case ObjectiveType.CollectColor: return $"{left} {ColorName(objective.ColorIndex)} {Plural(left, "candy", "candies")}";
                case ObjectiveType.ClearJelly: return $"{left} jelly";
                case ObjectiveType.ClearChocolate: return $"{left} chocolate";
                case ObjectiveType.CollectIngredients: return $"{left} {Plural(left, "ingredient")}";
                case ObjectiveType.ClearFrosting: return $"{left} frosting {Plural(left, "layer")}";
                case ObjectiveType.HatchEggs: return $"{left} {Plural(left, "egg")}";
                case ObjectiveType.MakeStriped: return $"{left} striped";
                case ObjectiveType.MakeWrapped: return $"{left} wrapped";
                case ObjectiveType.MakeColorBomb: return $"{left} colour {Plural(left, "bomb")}";
                default: return $"{left} {objective.Type}";
            }
        }

        /// <summary>Every unmet goal joined for one line: "12 jelly · 3 eggs". Empty when all are met.</summary>
        public static string Missing(ObjectiveTracker tracker)
        {
            var parts = new List<string>();
            for (int i = 0; i < tracker.Count; i++)
            {
                string left = Remaining(tracker.At(i), tracker.Progress(i));
                if (left != null)
                    parts.Add(left);
            }
            return string.Join("  ·  ", parts);
        }

        private static string Plural(int n, string one, string many = null) => n == 1 ? one : many ?? one + "s";

        // Invariant on purpose: the UI copy is English, and a Turkish-locale device
        // would otherwise print "3.900 points".
        private static string Thousands(int n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The "5 moves left!" call-out. It fires on the move that CROSSES the threshold —
    /// never on a level that starts at or below it, never again after a rescue tops
    /// the counter back up from zero, and never in relaxed mode's bottomless budget.
    /// </summary>
    public static class MovesWarning
    {
        public const int Threshold = 5;

        public static bool ShouldWarn(int movesBefore, int movesAfter) =>
            movesBefore > Threshold && movesAfter == Threshold;
    }
}
