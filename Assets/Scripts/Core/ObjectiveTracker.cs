using System;
using System.Collections.Generic;
using System.Linq;

namespace Match3.Core
{
    /// <summary>
    /// Accumulates level-goal progress from the cascade recording: feed it every
    /// <see cref="CascadeStep"/> the resolver produced and ask <see cref="AllComplete"/>.
    /// Pure C# — the win condition of moves mode is unit-testable without Unity.
    /// Colour counts come from <see cref="CascadeStep.Cleared"/> (tiles carry their
    /// ColorIndex); score comes from <see cref="CascadeStep.Points"/>.
    /// </summary>
    public sealed class ObjectiveTracker
    {
        private readonly Objective[] _objectives;
        private readonly int[] _progress;

        /// <summary>Points accumulated across every consumed step.</summary>
        public int Score { get; private set; }

        public ObjectiveTracker(IEnumerable<Objective> objectives)
        {
            if (objectives == null) throw new ArgumentNullException(nameof(objectives));

            _objectives = objectives.ToArray();
            if (_objectives.Length == 0)
                throw new ArgumentException("A level needs at least one objective.", nameof(objectives));

            _progress = new int[_objectives.Length];
        }

        public int Count => _objectives.Length;

        public Objective At(int index) => _objectives[index];

        /// <summary>Progress towards an objective, clamped to its target (for display).</summary>
        public int Progress(int index) => Math.Min(_progress[index], _objectives[index].TargetAmount);

        public bool IsComplete(int index) => _progress[index] >= _objectives[index].TargetAmount;

        public bool AllComplete
        {
            get
            {
                for (int i = 0; i < _objectives.Length; i++)
                    if (!IsComplete(i))
                        return false;
                return true;
            }
        }

        /// <summary>
        /// The palette colour to DRAW a "make N specials" goal's striped/wrapped icon
        /// in: the first colour no collect goal of the same level uses. Such a goal
        /// counts any colour, and a purple stripe beside "collect purple" would read
        /// as "purple stripes only". Shared by the HUD chips and the intro card.
        /// </summary>
        public static int SpecialIconColor(IEnumerable<Objective> levelObjectives, int colorCount)
        {
            var taken = new HashSet<int>();
            foreach (Objective objective in levelObjectives ?? Array.Empty<Objective>())
                if (objective.Type == ObjectiveType.CollectColor)
                    taken.Add(objective.ColorIndex);
            for (int color = 0; color < colorCount; color++)
                if (!taken.Contains(color))
                    return color;
            return 0;
        }

        /// <summary>True when minting <paramref name="kind"/> advances a goal of <paramref name="type"/>.</summary>
        public static bool MakesFor(ObjectiveType type, TileKind kind)
        {
            switch (type)
            {
                case ObjectiveType.MakeStriped: return kind == TileKind.StripedH || kind == TileKind.StripedV;
                case ObjectiveType.MakeWrapped: return kind == TileKind.Wrapped;
                case ObjectiveType.MakeColorBomb: return kind == TileKind.ColorBomb;
                default: return false;
            }
        }

        /// <summary>Folds one cascade wave into every objective's progress.</summary>
        public void Consume(CascadeStep step)
        {
            if (step == null) throw new ArgumentNullException(nameof(step));

            Score += step.Points;

            foreach (ClearedTile cleared in step.Cleared)
            {
                for (int i = 0; i < _objectives.Length; i++)
                {
                    if (_objectives[i].Type == ObjectiveType.CollectColor &&
                        cleared.Tile.ColorIndex == _objectives[i].ColorIndex)
                        _progress[i]++;
                    else if (_objectives[i].Type == ObjectiveType.ClearChocolate &&
                             cleared.Tile.Kind == TileKind.Chocolate)
                        _progress[i]++;
                }
            }

            // The creation cell was matched too — it morphed instead of clearing, so
            // it is missing from Cleared (mirrors the resolver's jelly compensation).
            // Conversions consumed in their own wave (bomb+striped) already counted
            // via Cleared: their Position appears there, so they are skipped.
            foreach (SpecialCreation creation in step.Creations)
            {
                bool consumedSameWave = false;
                foreach (ClearedTile cleared in step.Cleared)
                {
                    if (cleared.Position.Equals(creation.Position))
                    {
                        consumedSameWave = true;
                        break;
                    }
                }
                if (consumedSameWave)
                    continue;

                for (int i = 0; i < _objectives.Length; i++)
                {
                    if (_objectives[i].Type == ObjectiveType.CollectColor &&
                        creation.Replaced.ColorIndex == _objectives[i].ColorIndex)
                        _progress[i]++;
                    // "Make N specials" counts only candies the player's shapes MINTED
                    // and that landed on the board: a bomb+striped conversion clears in
                    // its own wave (skipped above), and the Sugar Crush finale's free
                    // stripes are a payout, not play.
                    else if (!step.IsFinale && MakesFor(_objectives[i].Type, creation.Created.Kind))
                        _progress[i]++;
                }
            }

            for (int i = 0; i < _objectives.Length; i++)
            {
                if (_objectives[i].Type == ObjectiveType.Score)
                    _progress[i] = Score;
                else if (_objectives[i].Type == ObjectiveType.ClearJelly)
                    _progress[i] += step.JellyHits.Count;
                else if (_objectives[i].Type == ObjectiveType.CollectIngredients)
                    _progress[i] += step.IngredientExits.Count;
                else if (_objectives[i].Type == ObjectiveType.ClearFrosting)
                    _progress[i] += step.FrostingHits.Count;
                else if (_objectives[i].Type == ObjectiveType.HatchEggs)
                    _progress[i] += step.EggHatches.Count;
            }
        }
    }
}
