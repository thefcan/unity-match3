using System.Collections.Generic;
using System.Linq;
using Match3.Core;
using NUnit.Framework;

namespace Match3.Tests
{
    /// <summary>
    /// The genre's level-framing conventions: hard-level labels, goal wording for the
    /// intro card and the fail panel, and the "5 moves left" call-out.
    /// </summary>
    public sealed class LevelIntroTests
    {
        // ---- Difficulty labels ----------------------------------------------------------

        [Test]
        public void ChapterOne_IsWhereYouLearn_SoNothingInItIsHard()
        {
            for (int level = 1; level <= LevelCurve.ChapterLength; level++)
                Assert.That(LevelDifficultyRules.For(level), Is.EqualTo(LevelDifficulty.Normal), $"level {level}");
        }

        [Test]
        public void EveryLaterChapter_EndsHardThenSuperHard()
        {
            for (int chapter = 1; chapter < LevelCurve.LevelCount / LevelCurve.ChapterLength; chapter++)
            {
                int first = chapter * LevelCurve.ChapterLength;
                Assert.That(LevelDifficultyRules.For(first + 17), Is.EqualTo(LevelDifficulty.Normal));
                Assert.That(LevelDifficultyRules.For(first + 18), Is.EqualTo(LevelDifficulty.Hard));
                Assert.That(LevelDifficultyRules.For(first + 19), Is.EqualTo(LevelDifficulty.Hard));
                Assert.That(LevelDifficultyRules.For(first + 20), Is.EqualTo(LevelDifficulty.SuperHard));
            }
        }

        [Test]
        public void TheLabelsStayRare()
        {
            int labelled = 0;
            for (int level = 1; level <= LevelCurve.LevelCount; level++)
                if (LevelDifficultyRules.For(level) != LevelDifficulty.Normal)
                    labelled++;

            // A label on every other level means nothing. The genre keeps it to roughly
            // one level in eight.
            Assert.That(labelled, Is.LessThanOrEqualTo(LevelCurve.LevelCount / 6));
            Assert.That(labelled, Is.GreaterThan(0));
        }

        [Test]
        public void EveryLabel_SitsWhereTheCurveActuallySpikes()
        {
            // The label is a promise about the level, so it is checked against the
            // level's real demand: objective units per move, at or above the median of
            // its own chapter. If a curve edit flattens a spike, this fails — and the
            // label has to move with it.
            for (int chapter = 1; chapter < LevelCurve.LevelCount / LevelCurve.ChapterLength; chapter++)
            {
                var loads = new List<float>();
                for (int cl = 1; cl <= LevelCurve.ChapterLength; cl++)
                    loads.Add(LevelDifficultyRules.LoadPerMove(LevelCurve.For(chapter * LevelCurve.ChapterLength + cl)));
                float median = loads.OrderBy(x => x).ElementAt(loads.Count / 2);

                for (int cl = 1; cl <= LevelCurve.ChapterLength; cl++)
                {
                    int level = chapter * LevelCurve.ChapterLength + cl;
                    if (LevelDifficultyRules.For(level) == LevelDifficulty.Normal)
                        continue;
                    Assert.That(loads[cl - 1], Is.GreaterThanOrEqualTo(median),
                                $"level {level} is labelled {LevelDifficultyRules.For(level)} but asks less than its chapter's median");
                }

                // ...and the Super Hard finale asks the most of anything in its chapter.
                Assert.That(loads[LevelCurve.ChapterLength - 1], Is.EqualTo(loads.Max()),
                            $"chapter {chapter + 1}'s finale is not its hardest level");
            }
        }

        [Test]
        public void OutOfCampaignLevels_AreNormal_AndLevelZeroIsRejected()
        {
            Assert.That(LevelDifficultyRules.For(LevelCurve.LevelCount + 1), Is.EqualTo(LevelDifficulty.Normal));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => LevelDifficultyRules.For(0));
        }

        [Test]
        public void Captions_ExistOnlyForLabelledLevels()
        {
            Assert.That(LevelDifficultyRules.Caption(LevelDifficulty.Normal), Is.Null);
            Assert.That(LevelDifficultyRules.Caption(LevelDifficulty.Hard), Is.EqualTo("HARD"));
            Assert.That(LevelDifficultyRules.Caption(LevelDifficulty.SuperHard), Is.EqualTo("SUPER HARD"));
        }

        // ---- Goal wording ---------------------------------------------------------------

        [Test]
        public void Goals_ReadAsInstructions()
        {
            Assert.That(ObjectiveText.Goal(new Objective(ObjectiveType.CollectColor, 0, 22)), Is.EqualTo("Collect 22 red candies"));
            Assert.That(ObjectiveText.Goal(new Objective(ObjectiveType.Score, 0, 3900)), Is.EqualTo("Score 3,900 points"));
            Assert.That(ObjectiveText.Goal(new Objective(ObjectiveType.HatchEggs, 0, 1)), Is.EqualTo("Hatch 1 mystery egg"));
            Assert.That(ObjectiveText.Goal(new Objective(ObjectiveType.ClearJelly, 0, 16)), Is.EqualTo("Clear 16 jelly"));
        }

        [Test]
        public void EveryCampaignGoal_HasRealWording()
        {
            // A missing case would fall through to "HatchEggs 6"-style debug text, on
            // the one screen a player reads before every level.
            for (int level = 1; level <= LevelCurve.LevelCount; level++)
            {
                foreach (Objective objective in LevelCurve.For(level).Objectives)
                {
                    string goal = ObjectiveText.Goal(objective);
                    Assert.That(goal, Is.Not.EqualTo($"{objective.Type} {objective.TargetAmount}"), $"level {level}");
                }
            }
        }

        [Test]
        public void Remaining_CountsDown_AndVanishesWhenMet()
        {
            var jelly = new Objective(ObjectiveType.ClearJelly, 0, 16);
            Assert.That(ObjectiveText.Remaining(jelly, 4), Is.EqualTo("12 jelly"));
            Assert.That(ObjectiveText.Remaining(jelly, 16), Is.Null);
            Assert.That(ObjectiveText.Remaining(jelly, 40), Is.Null, "over-delivery is still met");

            var red = new Objective(ObjectiveType.CollectColor, 0, 22);
            Assert.That(ObjectiveText.Remaining(red, 21), Is.EqualTo("1 red candy"));
            Assert.That(ObjectiveText.Remaining(new Objective(ObjectiveType.Score, 0, 3900), 2660), Is.EqualTo("1,240 points"));
        }

        [Test]
        public void Missing_ListsOnlyTheUnmetGoals()
        {
            var tracker = new ObjectiveTracker(new[]
            {
                new Objective(ObjectiveType.ClearJelly, 0, 16),
                new Objective(ObjectiveType.CollectColor, 2, 10),
                new Objective(ObjectiveType.HatchEggs, 0, 6),
            });

            Assert.That(ObjectiveText.Missing(tracker), Is.EqualTo("16 jelly  ·  10 blue candies  ·  6 eggs"));
        }

        // ---- "5 moves left" -------------------------------------------------------------

        [Test]
        public void TheWarning_FiresOnlyOnTheMoveThatCrossesFive()
        {
            Assert.That(MovesWarning.ShouldWarn(6, 5), Is.True);
            Assert.That(MovesWarning.ShouldWarn(5, 4), Is.False, "already past it");
            Assert.That(MovesWarning.ShouldWarn(7, 6), Is.False, "not there yet");
            Assert.That(MovesWarning.ShouldWarn(0, 5), Is.False, "a rescue topping 0 up to 5 is not news");
            Assert.That(MovesWarning.ShouldWarn(5, 5), Is.False, "a level that starts at five");
        }
    }
}
