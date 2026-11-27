using System.Collections.Generic;
using System.Linq;
using Match3.Core;
using NUnit.Framework;
using static Match3.Tests.TestColors;

namespace Match3.Tests
{
    /// <summary>
    /// The coin economy: earned only by winning, weighted to NEW progress, spent
    /// only on boosters — and a paid pre-level booster is charged only if it landed.
    /// </summary>
    public sealed class CoinTests
    {
        // ---- Earning ------------------------------------------------------------------

        [Test]
        public void AFirstClear_PaysTheBasePlusEveryStar()
        {
            Assert.That(CoinRules.WinReward(0, 1, relaxed: false), Is.EqualTo(30));
            Assert.That(CoinRules.WinReward(0, 2, relaxed: false), Is.EqualTo(40));
            Assert.That(CoinRules.WinReward(0, 3, relaxed: false), Is.EqualTo(50));
        }

        [Test]
        public void AReplay_PaysATokenPlusOnlyTheStarsItAdds()
        {
            Assert.That(CoinRules.WinReward(3, 3, relaxed: false), Is.EqualTo(5), "farming a cleared level is slow");
            Assert.That(CoinRules.WinReward(3, 1, relaxed: false), Is.EqualTo(5), "a worse replay costs nothing");
            Assert.That(CoinRules.WinReward(1, 3, relaxed: false), Is.EqualTo(25));
        }

        [Test]
        public void ARelaxedRun_PaysNothing()
        {
            // Unlimited moves would turn the easiest level into a coin farm.
            Assert.That(CoinRules.WinReward(0, 1, relaxed: true), Is.Zero);
        }

        [Test]
        public void TheEconomy_IsGenerousEnoughToMatter()
        {
            int cheapest = new[]
            {
                CoinRules.PriceOf(BoosterKind.Hammer), CoinRules.PriceOf(BoosterKind.FreeSwap),
                CoinRules.PriceOf(BoosterKind.Shuffle), CoinRules.PriceOf(PreLevelBooster.ExtraMoves),
                CoinRules.PriceOf(PreLevelBooster.StripedWrapped), CoinRules.PriceOf(PreLevelBooster.ColorBomb),
            }.Min();
            int dearest = CoinRules.PriceOf(PreLevelBooster.ColorBomb);

            Assert.That(CoinRules.WinReward(0, 2, false), Is.GreaterThanOrEqualTo(cheapest),
                        "one honest 2-star first clear buys something");
            Assert.That(20 * CoinRules.WinReward(0, 2, false) / dearest, Is.GreaterThanOrEqualTo(5),
                        "a chapter of 2-star first clears buys a handful of the dearest booster");
        }

        // ---- Spending -----------------------------------------------------------------

        [Test]
        public void Buying_SpendsThePrice_AndAddsOne()
        {
            var state = new MetaState { Coins = 200, Hammers = 0, PreColorBombs = 0 };

            Assert.That(CoinShop.TryBuy(state, BoosterKind.Hammer), Is.True);
            Assert.That(CoinShop.TryBuy(state, PreLevelBooster.ColorBomb), Is.True);

            Assert.That(state.Coins, Is.EqualTo(200 - CoinRules.PriceOf(BoosterKind.Hammer)
                                                    - CoinRules.PriceOf(PreLevelBooster.ColorBomb)));
            Assert.That(state.Hammers, Is.EqualTo(1));
            Assert.That(state.PreColorBombs, Is.EqualTo(1));
        }

        [Test]
        public void BuyingShort_ChangesNothing()
        {
            var state = new MetaState { Coins = CoinRules.PriceOf(PreLevelBooster.ColorBomb) - 1, PreColorBombs = 0 };

            Assert.That(CoinShop.TryBuy(state, PreLevelBooster.ColorBomb), Is.False);
            Assert.That(state.Coins, Is.EqualTo(CoinRules.PriceOf(PreLevelBooster.ColorBomb) - 1));
            Assert.That(state.PreColorBombs, Is.Zero);
        }

        [Test]
        public void ASaveFromBeforeCoins_OpensWithTheStarterPack()
        {
            MetaState state = MetaSerializer.Deserialize("hammers=2\nstreak=4\n");

            Assert.That(state.Coins, Is.EqualTo(CoinRules.StarterCoins));
            Assert.That(state.PreExtraMoves, Is.EqualTo(1));
            Assert.That(state.PreStripedWrapped, Is.EqualTo(1));
            Assert.That(state.PreColorBombs, Is.EqualTo(1));
            Assert.That(state.Hammers, Is.EqualTo(2), "the rest of the save is untouched");
        }

        // ---- Pre-level boosters on the board -------------------------------------------

        private static int Count(Board board, System.Func<Tile, bool> match)
        {
            int count = 0;
            for (int x = 0; x < board.Width; x++)
                for (int y = 0; y < board.Height; y++)
                    if (board[new GridPosition(x, y)] is { } tile && match(tile))
                        count++;
            return count;
        }

        [Test]
        public void EveryBooster_LandsOnce_AndTheBoardStaysClean([Range(0, 9)] int seed)
        {
            var random = new SystemRandom(seed);
            var factory = new TileFactory(5, random);
            var board = new Board(8, 8, factory, BoardShapes.Parse(BoardShapes.Heart));

            List<PreLevelBooster> applied = PreLevelBoosterRules.Apply(board, factory, random,
                new[] { PreLevelBooster.ExtraMoves, PreLevelBooster.StripedWrapped, PreLevelBooster.ColorBomb },
                relaxed: false, out int extraMoves);

            Assert.That(applied.Count, Is.EqualTo(3));
            Assert.That(extraMoves, Is.EqualTo(CoinRules.ExtraMovesAmount));
            Assert.That(Count(board, t => t.Kind == TileKind.StripedH || t.Kind == TileKind.StripedV), Is.EqualTo(1));
            Assert.That(Count(board, t => t.Kind == TileKind.Wrapped), Is.EqualTo(1));
            Assert.That(Count(board, t => t.Kind == TileKind.ColorBomb), Is.EqualTo(1));
            Assert.That(board.FindMatches(), Is.Empty, "planting never sets off the opening board");
            foreach (GridPosition hole in BoardShapes.Parse(BoardShapes.Heart))
                Assert.That(board[hole].HasValue, Is.False);
        }

        [Test]
        public void PickingTheSameBoosterTwice_AppliesItOnce()
        {
            var random = new SystemRandom(1);
            var factory = new TileFactory(5, random);
            var board = new Board(8, 8, factory);

            List<PreLevelBooster> applied = PreLevelBoosterRules.Apply(board, factory, random,
                new[] { PreLevelBooster.ColorBomb, PreLevelBooster.ColorBomb }, relaxed: false, out int _ignored);

            Assert.That(applied.Count, Is.EqualTo(1));
            Assert.That(Count(board, t => t.Kind == TileKind.ColorBomb), Is.EqualTo(1));
        }

        [Test]
        public void ExtraMoves_InARelaxedRun_IsNotApplied_SoNotCharged()
        {
            var random = new SystemRandom(1);
            var factory = new TileFactory(5, random);
            var board = new Board(8, 8, factory);

            List<PreLevelBooster> applied = PreLevelBoosterRules.Apply(board, factory, random,
                new[] { PreLevelBooster.ExtraMoves }, relaxed: true, out int extraMoves);

            Assert.That(applied, Is.Empty);
            Assert.That(extraMoves, Is.Zero);
        }

        [Test]
        public void ABoardWithNoPlainCandy_TakesNoPlantedBooster()
        {
            // Every cell chocolate: nowhere to plant, so nothing is reported applied —
            // and the caller charges for what is reported, never for what was asked.
            TileFactory factory = TestFactories.Seeded();
            Board board = Board.FromLayout(new[,] { { A, B, C }, { B, C, A }, { C, A, B } }, factory);
            for (int x = 0; x < 3; x++)
                for (int y = 0; y < 3; y++)
                    board.SetTile(new GridPosition(x, y), factory.CreateChocolate());

            List<PreLevelBooster> applied = PreLevelBoosterRules.Apply(board, factory, new SystemRandom(2),
                new[] { PreLevelBooster.StripedWrapped, PreLevelBooster.ColorBomb }, relaxed: false, out int _ignored);

            Assert.That(applied, Is.Empty);
        }
    }
}
