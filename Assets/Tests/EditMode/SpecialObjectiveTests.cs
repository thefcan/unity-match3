using System;
using System.Collections.Generic;
using System.Linq;
using Match3.Core;
using NUnit.Framework;
using static Match3.Tests.TestColors;

namespace Match3.Tests
{
    /// <summary>
    /// "Make N specials" goals: they count the candies the player's SHAPES mint and
    /// that land on the board — not combo conversions that clear in the same wave,
    /// and not the Sugar Crush finale's free stripes.
    /// </summary>
    public sealed class SpecialObjectiveTests
    {
        private static readonly IReadOnlyList<ClearedTile> NoClears = Array.Empty<ClearedTile>();

        private static CascadeStep StepWith(IReadOnlyList<SpecialCreation> creations,
                                            IReadOnlyList<ClearedTile> cleared = null, bool finale = false) =>
            new CascadeStep(0, cleared ?? NoClears, Array.Empty<TileFall>(), Array.Empty<TileSpawn>(), 0,
                            Array.Empty<int>(), creations: creations, isFinale: finale);

        private static SpecialCreation Minted(TileFactory factory, TileKind kind, int x) =>
            new SpecialCreation(kind == TileKind.ColorBomb ? factory.CreateColorBomb() : factory.CreateSpecial(A, kind),
                                factory.Create(A), new GridPosition(x, 0), Array.Empty<GridPosition>());

        private static ObjectiveTracker Tracker(params ObjectiveType[] types) =>
            new ObjectiveTracker(types.Select(t => new Objective(t, 0, 5)));

        [Test]
        public void EachGoal_CountsOnlyItsOwnKind()
        {
            TileFactory factory = TestFactories.Seeded();
            ObjectiveTracker tracker = Tracker(ObjectiveType.MakeStriped, ObjectiveType.MakeWrapped,
                                               ObjectiveType.MakeColorBomb);

            tracker.Consume(StepWith(new[]
            {
                Minted(factory, TileKind.StripedH, 0),
                Minted(factory, TileKind.StripedV, 1),
                Minted(factory, TileKind.Wrapped, 2),
                Minted(factory, TileKind.ColorBomb, 3),
                Minted(factory, TileKind.Fish, 4),
            }));

            Assert.That(tracker.Progress(0), Is.EqualTo(2), "both stripe orientations count");
            Assert.That(tracker.Progress(1), Is.EqualTo(1));
            Assert.That(tracker.Progress(2), Is.EqualTo(1));
        }

        [Test]
        public void TheFinalesFreeStripes_DoNotCount()
        {
            TileFactory factory = TestFactories.Seeded();
            ObjectiveTracker tracker = Tracker(ObjectiveType.MakeStriped);

            tracker.Consume(StepWith(new[] { Minted(factory, TileKind.StripedH, 0) }, finale: true));

            Assert.That(tracker.Progress(0), Is.Zero);
        }

        [Test]
        public void AComboConversion_ThatClearsInItsOwnWave_DoesNotCount()
        {
            // Bomb + striped turns every candy of the colour striped and fires them
            // all in the same wave — the player made ONE combo, not a row of stripes.
            TileFactory factory = TestFactories.Seeded();
            ObjectiveTracker tracker = Tracker(ObjectiveType.MakeStriped);
            SpecialCreation conversion = Minted(factory, TileKind.StripedH, 2);

            tracker.Consume(StepWith(new[] { conversion },
                                     cleared: new[] { new ClearedTile(conversion.Created, conversion.Position) }));

            Assert.That(tracker.Progress(0), Is.Zero);
        }

        [Test]
        public void ARealFourRun_CompletesAOneStripeGoal()
        {
            // End to end through the full resolver: a horizontal 4-run mints a stripe.
            TileFactory factory = TestFactories.Seeded(5, 5);
            Board board = Board.FromLayout(new[,]
            {
                { A, A, A, A },
                { B, D, C, B },
                { B, C, D, C },
            }, factory);
            var resolver = new CascadeResolver(new ScoreConfig(10, 1), factory, new SystemRandom(5));
            var tracker = new ObjectiveTracker(new[] { new Objective(ObjectiveType.MakeStriped, 0, 1) });

            foreach (CascadeStep step in resolver.Resolve(board).Steps)
                tracker.Consume(step);

            Assert.That(tracker.AllComplete, Is.True);
        }

        [Test]
        public void TheSpecialIcon_AvoidsEveryColourTheLevelCollects()
        {
            var goals = new[]
            {
                new Objective(ObjectiveType.CollectColor, 0, 10),
                new Objective(ObjectiveType.CollectColor, 1, 10),
                new Objective(ObjectiveType.MakeStriped, 0, 4), // colour 0 here is not a collect goal
            };

            Assert.That(ObjectiveTracker.SpecialIconColor(goals, 5), Is.EqualTo(2));
            Assert.That(ObjectiveTracker.SpecialIconColor(new[] { new Objective(ObjectiveType.MakeWrapped, 0, 1) }, 5),
                        Is.EqualTo(0));
            Assert.That(ObjectiveTracker.SpecialIconColor(
                            Enumerable.Range(0, 3).Select(c => new Objective(ObjectiveType.CollectColor, c, 5)), 3),
                        Is.EqualTo(0), "every colour taken: fall back to the first");
        }

        [Test]
        public void MakesFor_IsFalseForEveryOtherGoal()
        {
            foreach (ObjectiveType type in new[] { ObjectiveType.Score, ObjectiveType.CollectColor, ObjectiveType.ClearJelly })
                Assert.That(ObjectiveTracker.MakesFor(type, TileKind.StripedH), Is.False);
        }

        [Test]
        public void TheGoals_ReadLikeInstructions()
        {
            Assert.That(ObjectiveText.Goal(new Objective(ObjectiveType.MakeStriped, 0, 4)),
                        Is.EqualTo("Make 4 striped candies"));
            Assert.That(ObjectiveText.Goal(new Objective(ObjectiveType.MakeWrapped, 0, 1)),
                        Is.EqualTo("Make 1 wrapped candy"));
            Assert.That(ObjectiveText.Goal(new Objective(ObjectiveType.MakeColorBomb, 0, 1)),
                        Is.EqualTo("Make 1 colour bomb"));
            Assert.That(ObjectiveText.Remaining(new Objective(ObjectiveType.MakeWrapped, 0, 2), 1),
                        Is.EqualTo("1 wrapped"));
        }

        [Test]
        public void TheCampaign_AsksForShapes_InTheShapedChapters()
        {
            int[] striped = { 24, 44 };
            int[] wrapped = { 30, 50 };
            int[] bombs = { 31, 51 };

            for (int level = 1; level <= LevelCurve.LevelCount; level++)
            {
                List<Objective> goals = LevelCurve.For(level).Objectives.ToList();
                Assert.That(goals.Any(o => o.Type == ObjectiveType.MakeStriped), Is.EqualTo(striped.Contains(level)), $"level {level}");
                Assert.That(goals.Any(o => o.Type == ObjectiveType.MakeWrapped), Is.EqualTo(wrapped.Contains(level)), $"level {level}");
                Assert.That(goals.Any(o => o.Type == ObjectiveType.MakeColorBomb), Is.EqualTo(bombs.Contains(level)), $"level {level}");
                Assert.That(goals.Count, Is.LessThanOrEqualTo(4), $"level {level}: the objective bar holds four chips");
            }

            // The first of each is introduced by a one-line tutorial.
            Assert.That(LevelCurve.For(24).TutorialText, Does.Contain("STRIPED"));
            Assert.That(LevelCurve.For(30).TutorialText, Does.Contain("WRAPPED"));
            Assert.That(LevelCurve.For(31).TutorialText, Does.Contain("COLOUR BOMB"));
        }

        [Test]
        public void TheShapeGoals_AreWithinReachOfAPlayerWhoLooksForShapes([Values(24, 30, 31, 44, 50, 51)] int level)
        {
            // Pins the measurement behind the targets: a bot that just takes the
            // longest run it can see must reach the level's shape goal in at least
            // 40% of 60 seeded boards inside the level's move budget. A deliberate
            // player beats it; if a curve edit makes the goal harder than THIS, the
            // target was set by guesswork, not by play.
            LevelParameters p = LevelCurve.For(level);
            Objective goal = p.Objectives.First(o => ObjectiveTracker.MakesFor(o.Type, TileKind.StripedH) ||
                                                     ObjectiveTracker.MakesFor(o.Type, TileKind.Wrapped) ||
                                                     ObjectiveTracker.MakesFor(o.Type, TileKind.ColorBomb));
            int reached = 0;
            const int boards = 60;
            for (int seed = 0; seed < boards; seed++)
            {
                var random = new SystemRandom(seed);
                var factory = new TileFactory(p.ColorCount, random);
                var board = new Board(p.Width, p.Height, factory, p.HoleCells);
                board.SetSquaresLive(true);
                var resolver = new CascadeResolver(new ScoreConfig(10, 1), factory, random);
                var tracker = new ObjectiveTracker(new[] { goal });

                for (int move = 0; move < p.MovesLimit && !tracker.AllComplete; move++)
                {
                    (GridPosition, GridPosition)? pick = LongestRunMove(board);
                    if (pick == null)
                    {
                        board.Shuffle(random);
                        pick = LongestRunMove(board);
                        if (pick == null)
                            break;
                    }
                    (GridPosition from, GridPosition to) = pick.Value;
                    board.Swap(from, to);
                    ResolutionResult result = resolver.ResolveSwap(board, from, to);
                    if (!result.HadMatches)
                        board.Swap(from, to);
                    foreach (CascadeStep step in result.Steps)
                        tracker.Consume(step);
                }
                if (tracker.AllComplete)
                    reached++;
            }

            Assert.That(reached * 100 / boards, Is.GreaterThanOrEqualTo(40),
                        $"level {level}: {goal.Type} x{goal.TargetAmount} reached on {reached}/{boards} boards");
        }

        private static (GridPosition, GridPosition)? LongestRunMove(Board board)
        {
            (GridPosition, GridPosition)? best = null;
            int bestLength = 0;
            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    var here = new GridPosition(x, y);
                    if (board.IsImmobile(here))
                        continue;
                    foreach (GridPosition there in new[] { new GridPosition(x + 1, y), new GridPosition(x, y + 1) })
                    {
                        if (!board.IsInside(there) || board.IsImmobile(there))
                            continue;
                        board.Swap(here, there);
                        int length = 0;
                        foreach (MatchRun run in board.FindMatchRuns())
                            if (run.Positions.Contains(here) || run.Positions.Contains(there))
                                length += run.Positions.Count;
                        board.Swap(here, there);
                        if (length > bestLength)
                        {
                            bestLength = length;
                            best = (here, there);
                        }
                    }
                }
            }
            return best;
        }
    }
}
