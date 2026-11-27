using System.Collections.Generic;
using System.Linq;
using Match3.Core;
using NUnit.Framework;
using static Match3.Tests.TestColors;

namespace Match3.Tests
{
    /// <summary>
    /// Adaptive difficulty: the refill lever (SpawnPolicy) and the skill model
    /// (SkillRules). The lever must be bounded, never exclude a colour, vanish at
    /// assist 0, and leave the finale alone; the model must be slow to trust, quick
    /// to show mercy, and never push where a push would be unfair.
    /// </summary>
    public sealed class AdaptiveTests
    {
        // ---- The lever ------------------------------------------------------------------

        // Row 0 (the floor) reads A A _ — an A dropped into (2,0) completes a run.
        private static Board RunReady() => Board.FromLayout(new[,]
        {
            { B, C, _, D },
            { C, D, _, E },
            { A, A, _, B },
        }, TestFactories.Seeded());

        [Test]
        public void AtZero_EveryColourWeighsTheSame()
        {
            int[] weights = SpawnPolicy.Weights(RunReady(), new GridPosition(2, 0), 5, 0);

            Assert.That(weights.Distinct().Count(), Is.EqualTo(1));
            Assert.That(weights[0], Is.EqualTo(SpawnPolicy.BaseWeight));
        }

        [Test]
        public void Help_FavoursTheCompletingColour_PushDisfavoursIt()
        {
            Board board = RunReady();
            var cell = new GridPosition(2, 0);

            int[] help = SpawnPolicy.Weights(board, cell, 5, SpawnPolicy.MaxAssist);
            int[] push = SpawnPolicy.Weights(board, cell, 5, SpawnPolicy.MinAssist);

            Assert.That(SpawnPolicy.CompletesMatch(board, cell, A), Is.True);
            Assert.That(help[A], Is.GreaterThan(help[E]), "help: the run-completing colour drops more often");
            Assert.That(push[A], Is.LessThan(push[E]), "push: fewer free cascades");
            Assert.That(push[E], Is.EqualTo(SpawnPolicy.BaseWeight), "push never touches the other colours");
        }

        [Test]
        public void NoColour_EverFallsBelowTheFloor()
        {
            foreach (int assist in new[] { SpawnPolicy.MinAssist, -150, 0, 300, SpawnPolicy.MaxAssist, 5000, -5000 })
                foreach (int w in SpawnPolicy.Weights(RunReady(), new GridPosition(2, 0), 5, assist))
                    Assert.That(w, Is.GreaterThanOrEqualTo(SpawnPolicy.MinWeight), $"assist {assist}");
        }

        [Test]
        public void ASquare_CountsOnlyWhenSquaresAreLive()
        {
            Board board = Board.FromLayout(new[,]
            {
                { C, D, E },
                { A, _, D },
                { A, A, E },
            }, TestFactories.Seeded());
            var cell = new GridPosition(1, 1);

            Assert.That(SpawnPolicy.CompletesMatch(board, cell, A), Is.False, "no run, squares off");
            board.SetSquaresLive(true);
            Assert.That(SpawnPolicy.CompletesMatch(board, cell, A), Is.True, "the 2x2 counts once squares are live");
        }

        [Test]
        public void AHole_BreaksTheRunItWouldComplete()
        {
            Board board = Board.FromLayout(new[,]
            {
                { B, C, D, E },
                { C, D, E, B },
                { A, X, _, B },
            }, TestFactories.Seeded());

            Assert.That(SpawnPolicy.CompletesMatch(board, new GridPosition(2, 0), A), Is.False);
        }

        [Test]
        public void AWeightedSpawn_UsesExactlyOneDraw_InProportion()
        {
            // weights 1,0,3: total 4; draw 0 -> colour 0, draws 1..3 -> colour 2.
            var factory = new TileFactory(3, new SequenceRandom(0, 1, 3));
            Assert.That(factory.CreateWeighted(new[] { 1, 0, 3 }).ColorIndex, Is.EqualTo(0));
            Assert.That(factory.CreateWeighted(new[] { 1, 0, 3 }).ColorIndex, Is.EqualTo(2));
            Assert.That(factory.CreateWeighted(new[] { 1, 0, 3 }).ColorIndex, Is.EqualTo(2));
        }

        private static List<int> PlayedColours(int assist, int seed)
        {
            var random = new SystemRandom(seed);
            var factory = new TileFactory(5, random);
            var board = new Board(8, 8, factory);
            board.SetSquaresLive(true);
            board.SetSpawnAssist(assist);
            var resolver = new CascadeResolver(new ScoreConfig(10, 1), factory, random);
            var colours = new List<int>();
            for (int move = 0; move < 15; move++)
            {
                (GridPosition from, GridPosition to)? pick = board.FindPossibleMove();
                if (pick == null) { board.Shuffle(random); continue; }
                board.Swap(pick.Value.from, pick.Value.to);
                ResolutionResult result = resolver.ResolveSwap(board, pick.Value.from, pick.Value.to);
                if (!result.HadMatches) board.Swap(pick.Value.from, pick.Value.to);
                foreach (CascadeStep step in result.Steps)
                    colours.AddRange(step.Spawns.Select(s => s.Tile.ColorIndex));
            }
            return colours;
        }

        [Test]
        public void AssistZero_IsTheSameGame_AsNoAdaptationAtAll()
        {
            for (int seed = 0; seed < 5; seed++)
            {
                var random = new SystemRandom(seed);
                var factory = new TileFactory(5, random);
                var plain = new Board(8, 8, factory);
                plain.SetSquaresLive(true);
                var resolver = new CascadeResolver(new ScoreConfig(10, 1), factory, random);
                var colours = new List<int>();
                for (int move = 0; move < 15; move++)
                {
                    (GridPosition from, GridPosition to)? pick = plain.FindPossibleMove();
                    if (pick == null) { plain.Shuffle(random); continue; }
                    plain.Swap(pick.Value.from, pick.Value.to);
                    ResolutionResult result = resolver.ResolveSwap(plain, pick.Value.from, pick.Value.to);
                    if (!result.HadMatches) plain.Swap(pick.Value.from, pick.Value.to);
                    foreach (CascadeStep step in result.Steps)
                        colours.AddRange(step.Spawns.Select(s => s.Tile.ColorIndex));
                }

                Assert.That(PlayedColours(0, seed), Is.EqualTo(colours), $"seed {seed}");
            }
        }

        [Test]
        public void TheSameSeedAndAssist_DropTheSameCandies()
        {
            Assert.That(PlayedColours(450, 7), Is.EqualTo(PlayedColours(450, 7)));
        }

        /// <summary>Share of single refills (one random run of three cleared) that land a match.</summary>
        private static int ImmediateMatchPercent(int assist)
        {
            int hits = 0;
            const int trials = 600;
            for (int seed = 0; seed < trials; seed++)
            {
                var random = new SystemRandom(seed);
                var factory = new TileFactory(5, random);
                var board = new Board(8, 8, factory);
                board.SetSpawnAssist(assist);
                int x = random.Next(6), y = random.Next(8);
                board.ClearTiles(new[] { new GridPosition(x, y), new GridPosition(x + 1, y), new GridPosition(x + 2, y) });
                board.ApplyGravity();
                board.Refill();
                if (board.FindMatches().Count > 0)
                    hits++;
            }
            return hits * 100 / trials;
        }

        [Test]
        public void TheLever_MovesFreeCascadesInTheRightDirection()
        {
            int push = ImmediateMatchPercent(SpawnPolicy.MinAssist);
            int neutral = ImmediateMatchPercent(0);
            int help = ImmediateMatchPercent(SpawnPolicy.MaxAssist);

            Assert.That(push, Is.LessThan(neutral), $"push {push}% vs neutral {neutral}%");
            Assert.That(help, Is.GreaterThan(neutral), $"help {help}% vs neutral {neutral}%");
        }

        [Test]
        public void TheFinale_IsNeverSkewed()
        {
            List<int> Finale(int assist)
            {
                var random = new SystemRandom(11);
                var factory = new TileFactory(5, random);
                var board = new Board(8, 8, factory);
                board.SetSquaresLive(true);
                board.SetSpawnAssist(assist);
                var resolver = new CascadeResolver(new ScoreConfig(10, 1), factory, random);
                return resolver.ResolveFinale(board, 10).Steps
                    .SelectMany(s => s.Spawns).Select(s => s.Tile.ColorIndex).ToList();
            }

            Assert.That(Finale(SpawnPolicy.MaxAssist), Is.EqualTo(Finale(0)));
        }

        // ---- The skill model ------------------------------------------------------------

        private static AttemptReport Win(int level, int left, int budget = 20, bool replay = false,
                                         bool rescue = false, int boosters = 0) =>
            new AttemptReport(level, true, budget, left, 1f, rescue, boosters, replay);

        private static AttemptReport Fail(int level, float progress = 0.6f, bool replay = false, int budget = 20) =>
            new AttemptReport(level, false, budget, 0, progress, false, 0, replay);

        [Test]
        public void AFreshPlayer_GetsNoAdaptationUntilTheModelHasSeenEnough()
        {
            var state = new MetaState();
            for (int i = 0; i < SkillRules.ColdStartSamples - 1; i++)
                SkillRules.Record(state, Win(30, 12));

            Assert.That(SkillRules.AssistFor(state, 30), Is.Zero);
        }

        [Test]
        public void AStrongPlayer_IsPushed_AWeakOneHelped()
        {
            var strong = new MetaState { SkillRating = 900, SkillSamples = 30 };
            var weak = new MetaState { SkillRating = 150, SkillSamples = 30 };

            Assert.That(SkillRules.AssistFor(strong, 30), Is.LessThan(0));
            Assert.That(SkillRules.AssistFor(strong, 30), Is.GreaterThanOrEqualTo(SpawnPolicy.MinAssist));
            Assert.That(SkillRules.AssistFor(weak, 30), Is.GreaterThan(0));
            Assert.That(SkillRules.AssistFor(new MetaState { SkillRating = 560, SkillSamples = 30 }, 30), Is.Zero,
                        "a dead band around average: ordinary variance moves nothing");
        }

        [Test]
        public void NoPush_OnTheTutorialStretch_OrOnALabelledLevel()
        {
            var strong = new MetaState { SkillRating = 1000, SkillSamples = 30 };

            Assert.That(SkillRules.AssistFor(strong, 5), Is.Zero, "levels 1-10 teach the game");
            Assert.That(LevelDifficultyRules.For(38), Is.EqualTo(LevelDifficulty.Hard));
            Assert.That(SkillRules.AssistFor(strong, 38), Is.Zero, "a HARD tag already promises its difficulty");
        }

        [Test]
        public void Mercy_ClimbsWithConsecutiveFails_AndResetsOnAWin()
        {
            var state = new MetaState { SkillSamples = 30 };
            int[] expected = { 0, 150, 300, 450, 450 };
            for (int i = 0; i < expected.Length; i++)
            {
                SkillRules.Record(state, Fail(33));
                state.SkillRating = SkillRules.NeutralRating; // isolate mercy from the rating
                Assert.That(SkillRules.AssistFor(state, 33), Is.EqualTo(expected[i]), $"after {i + 1} fails");
            }

            Assert.That(SkillRules.AssistFor(state, 34), Is.Zero, "mercy belongs to the level it was earned on");
            SkillRules.Record(state, Win(33, 2));
            state.SkillRating = SkillRules.NeutralRating;
            Assert.That(SkillRules.AssistFor(state, 33), Is.Zero, "a win resets it");
        }

        [Test]
        public void AnEarlyBailOut_TeachesTheModelNothing()
        {
            var state = new MetaState { SkillSamples = 30 };

            SkillRules.Record(state, new AttemptReport(33, false, 20, 14, 0.1f, false, 0, false));

            Assert.That(state.SkillRating, Is.EqualTo(SkillRules.NeutralRating));
            Assert.That(state.StruggleFails, Is.Zero, "failing on purpose buys no mercy");
        }

        [Test]
        public void AReplay_CountsHalf_AndNeverBuysMercy()
        {
            var fresh = new MetaState { SkillSamples = 30 };
            var replay = new MetaState { SkillSamples = 30 };

            SkillRules.Record(fresh, Win(30, 10));
            SkillRules.Record(replay, Win(30, 10, replay: true));
            int freshGain = fresh.SkillRating - SkillRules.NeutralRating;
            int replayGain = replay.SkillRating - SkillRules.NeutralRating;
            Assert.That(replayGain * 2, Is.EqualTo(freshGain));

            SkillRules.Record(replay, Fail(30, replay: true));
            Assert.That(replay.StruggleFails, Is.Zero);
        }

        [Test]
        public void HelpUsed_MarksAWinDown_ButNeverBelowARescuedWin()
        {
            Assert.That(SkillRules.Outcome(Win(30, 6)), Is.EqualTo(1000), "30% of the budget to spare is a full win");
            Assert.That(SkillRules.Outcome(Win(30, 0)), Is.EqualTo(600));
            Assert.That(SkillRules.Outcome(Win(30, 6, boosters: 2)), Is.EqualTo(900));
            Assert.That(SkillRules.Outcome(Win(30, 0, boosters: 5)), Is.EqualTo(450));
            Assert.That(SkillRules.Outcome(Win(30, 6, rescue: true)), Is.EqualTo(450));
            Assert.That(SkillRules.Outcome(Fail(30, 1f)), Is.EqualTo(250));
        }

        [Test]
        public void TheRating_StaysInItsRange()
        {
            var state = new MetaState();
            for (int i = 0; i < 200; i++)
                SkillRules.Record(state, Win(30, 20));
            Assert.That(state.SkillRating, Is.LessThanOrEqualTo(1000));
            for (int i = 0; i < 400; i++)
                SkillRules.Record(state, Fail(30, 0f));
            Assert.That(state.SkillRating, Is.GreaterThanOrEqualTo(0));
        }
    }
}
