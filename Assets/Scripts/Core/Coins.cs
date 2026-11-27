using System;
using System.Collections.Generic;

namespace Match3.Core
{
    /// <summary>
    /// The boosters picked on the level intro card, BEFORE the board exists — the
    /// genre's pre-game boosters. Serialized as ints in meta.sav: APPEND only.
    /// </summary>
    public enum PreLevelBooster
    {
        /// <summary>+<see cref="CoinRules.ExtraMovesAmount"/> moves on the budget.</summary>
        ExtraMoves,
        /// <summary>One striped and one wrapped candy planted on the opening board.</summary>
        StripedWrapped,
        /// <summary>One colour bomb planted on the opening board.</summary>
        ColorBomb,
    }

    /// <summary>
    /// The coin economy, engine-free. Coins are EARNED in play — winning levels —
    /// and only ever spent on boosters; there is no way to buy them, so the game's
    /// "nothing is bought with money" line holds. Earning favours NEW progress:
    /// a first clear pays a base plus every star, a replay pays a token base plus
    /// only the stars it adds, and relaxed (unlimited-move) runs pay nothing —
    /// otherwise the easiest level on relaxed would be the best coin farm.
    /// </summary>
    public static class CoinRules
    {
        /// <summary>A new save's opening balance (also what pre-coin saves load with).</summary>
        public const int StarterCoins = 100;

        public const int FirstClearBase = 20;
        public const int ReplayBase = 5;
        public const int PerNewStar = 10;

        public const int ExtraMovesAmount = 3;

        public static int WinReward(int starsBefore, int starsNow, bool relaxed)
        {
            if (relaxed)
                return 0;
            int before = Clamp(starsBefore);
            int now = Clamp(starsNow);
            int newStars = Math.Max(0, now - before);
            return (before == 0 ? FirstClearBase : ReplayBase) + newStars * PerNewStar;
        }

        public static int PriceOf(BoosterKind kind)
        {
            switch (kind)
            {
                case BoosterKind.Hammer: return 50;
                case BoosterKind.FreeSwap: return 40;
                default: return 30; // shuffle
            }
        }

        public static int PriceOf(PreLevelBooster kind)
        {
            switch (kind)
            {
                case PreLevelBooster.ExtraMoves: return 60;
                case PreLevelBooster.StripedWrapped: return 80;
                default: return 120; // colour bomb
            }
        }

        private static int Clamp(int stars) => Math.Max(0, Math.Min(3, stars));
    }

    /// <summary>Coins → booster stock. Pure on <see cref="MetaState"/>; the Game layer persists.</summary>
    public static class CoinShop
    {
        public static bool CanAfford(MetaState state, int price) => state != null && state.Coins >= price;

        /// <summary>Spends the price and adds one to the stock; false (and nothing changes) when short.</summary>
        public static bool TryBuy(MetaState state, BoosterKind kind)
        {
            int price = CoinRules.PriceOf(kind);
            if (!CanAfford(state, price))
                return false;
            state.Coins -= price;
            state.AddBoosters(kind, 1);
            return true;
        }

        public static bool TryBuy(MetaState state, PreLevelBooster kind)
        {
            int price = CoinRules.PriceOf(kind);
            if (!CanAfford(state, price))
                return false;
            state.Coins -= price;
            state.AddPreLevelBoosters(kind, 1);
            return true;
        }
    }

    /// <summary>
    /// Puts chosen pre-level boosters onto a freshly built board. Placement draws
    /// from an ENUMERATED list of plain, unlocked candies (never retry-until-lucky),
    /// and reports exactly what landed — the caller charges for that and nothing
    /// else, so a crowded board can never eat a booster the player paid for.
    /// </summary>
    public static class PreLevelBoosterRules
    {
        public static List<PreLevelBooster> Apply(Board board, TileFactory factory, IRandom random,
                                                  IEnumerable<PreLevelBooster> chosen, bool relaxed,
                                                  out int extraMoves)
        {
            if (board == null) throw new ArgumentNullException(nameof(board));
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            if (random == null) throw new ArgumentNullException(nameof(random));

            extraMoves = 0;
            var applied = new List<PreLevelBooster>();
            if (chosen == null)
                return applied;

            var seen = new HashSet<PreLevelBooster>();
            foreach (PreLevelBooster kind in chosen)
            {
                if (!seen.Add(kind))
                    continue; // one of each per level

                switch (kind)
                {
                    case PreLevelBooster.ExtraMoves:
                        if (relaxed)
                            continue; // unlimited moves already: +3 would be a free charge
                        extraMoves += CoinRules.ExtraMovesAmount;
                        applied.Add(kind);
                        break;

                    case PreLevelBooster.StripedWrapped:
                    {
                        List<GridPosition> cells = PlainCells(board);
                        if (cells.Count < 2)
                            continue;
                        GridPosition striped = Take(cells, random);
                        GridPosition wrapped = Take(cells, random);
                        int stripedColor = board[striped].Value.ColorIndex;
                        board.SetTile(striped, factory.CreateSpecial(stripedColor,
                            random.Next(2) == 0 ? TileKind.StripedH : TileKind.StripedV));
                        board.SetTile(wrapped, factory.CreateSpecial(board[wrapped].Value.ColorIndex, TileKind.Wrapped));
                        applied.Add(kind);
                        break;
                    }

                    case PreLevelBooster.ColorBomb:
                    {
                        List<GridPosition> cells = PlainCells(board);
                        if (cells.Count == 0)
                            continue;
                        board.SetTile(Take(cells, random), factory.CreateColorBomb());
                        applied.Add(kind);
                        break;
                    }
                }
            }
            return applied;
        }

        /// <summary>
        /// Cells holding a NORMAL candy that can move. Same-colour replacement keeps
        /// the board match-free, and a colour bomb has no colour to match with.
        /// </summary>
        private static List<GridPosition> PlainCells(Board board)
        {
            var cells = new List<GridPosition>();
            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    var pos = new GridPosition(x, y);
                    if (!board.IsImmobile(pos) && board[pos] is { } tile && tile.Kind == TileKind.Normal)
                        cells.Add(pos);
                }
            }
            return cells;
        }

        private static GridPosition Take(List<GridPosition> cells, IRandom random)
        {
            int index = random.Next(cells.Count);
            GridPosition pos = cells[index];
            cells.RemoveAt(index);
            return pos;
        }
    }
}
