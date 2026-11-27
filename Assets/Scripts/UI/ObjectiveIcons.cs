using Match3.Core;
using Match3.Game;
using UnityEngine;

namespace Match3.UI
{
    /// <summary>
    /// The one place that decides what a goal LOOKS like: the HUD's objective chips
    /// and the level intro card both draw from here, so a goal can never wear one icon
    /// on the card and another in play.
    /// </summary>
    public static class ObjectiveIcons
    {
        private static CandySpriteLibrary _candies;

        private static CandySpriteLibrary Candies =>
            _candies != null ? _candies : _candies = Resources.Load<CandySpriteLibrary>("CandySpriteLibrary");

        /// <param name="specialColor">See <see cref="ObjectiveTracker.SpecialIconColor"/>.</param>
        public static (Sprite sprite, Color tint) For(Objective objective, int specialColor)
        {
            CandySpriteLibrary candies = Candies;
            switch (objective.Type)
            {
                case ObjectiveType.Score:
                    return (UiTheme.StarSprite, UiTheme.Gold);
                case ObjectiveType.ClearJelly:
                    return (UiTheme.Round, new Color(0.98f, 0.55f, 0.75f));
                case ObjectiveType.ClearChocolate:
                    return Tile(candies, 0, TileKind.Chocolate, UiTheme.Round, new Color(0.36f, 0.22f, 0.12f));
                case ObjectiveType.CollectIngredients:
                    return Tile(candies, 0, TileKind.Ingredient, UiTheme.CircleSprite, new Color(0.92f, 0.30f, 0.28f));
                case ObjectiveType.ClearFrosting:
                    return Tile(candies, 0, TileKind.Frosting, UiTheme.Round, new Color(0.85f, 0.9f, 1f));
                case ObjectiveType.HatchEggs:
                    return Tile(candies, 0, TileKind.MysteryEgg, UiTheme.CircleSprite, new Color(0.94f, 0.9f, 0.8f));
                case ObjectiveType.MakeStriped:
                    return Tile(candies, specialColor, TileKind.StripedH, UiTheme.StarSprite, UiTheme.Gold);
                case ObjectiveType.MakeWrapped:
                    return Tile(candies, specialColor, TileKind.Wrapped, UiTheme.StarSprite, UiTheme.Gold);
                case ObjectiveType.MakeColorBomb:
                    return Tile(candies, 0, TileKind.ColorBomb, UiTheme.StarSprite, UiTheme.Gold);
                default:
                {
                    int color = Mathf.Clamp(objective.ColorIndex, 0, UiTheme.CandyColors.Length - 1);
                    return Tile(candies, objective.ColorIndex, TileKind.Normal, UiTheme.CircleSprite, UiTheme.CandyColors[color]);
                }
            }
        }

        private static (Sprite, Color) Tile(CandySpriteLibrary candies, int color, TileKind kind,
                                            Sprite fallback, Color fallbackTint)
        {
            Sprite sprite = candies != null ? candies.For(color, kind) : null;
            return sprite != null ? (sprite, Color.white) : (fallback, fallbackTint);
        }
    }
}
