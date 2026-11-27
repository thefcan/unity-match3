using System;
using System.Collections;
using Match3.Core;

namespace Match3.Game
{
    /// <summary>
    /// Moves mode victory: bank the unused moves as bonus points BEFORE the star
    /// rating is computed (a fast clear should shine), sweep the tiles away, then
    /// announce the result — the result panel takes it from there.
    /// </summary>
    public sealed class LevelWonState : GameState
    {
        public LevelWonState(GameManager game) : base(game)
        {
        }

        public override GamePhase Phase => GamePhase.LevelWon;

        public override void Enter()
        {
            // The skill model reads the win BEFORE the finale spends the moves left.
            if (Game.BuildAttemptReport(won: true) is { } report)
                MetaService.RecordAttempt(report);
            Game.RunCoroutine(Celebrate());
        }

        private IEnumerator Celebrate()
        {
            // Sugar Crush: unused moves become striped candies and everything on the
            // board fires. The finale's own scoring REPLACES the old flat
            // moves-remaining bonus — the spectacle IS the bonus now.
            ResolutionResult finale = Game.Resolver.ResolveFinale(Game.Board, Game.FinaleMoveBudget);
            if (finale.Steps.Count > 0)
            {
                Game.RaiseFinaleStarted();
                foreach (CascadeStep step in finale.Steps)
                {
                    yield return Game.BoardView.PlayStep(step);
                    Game.AddScore(step.Points);
                    MissionService.ConsumeStep(step); // finale fireworks count too
                    EventService.ConsumeStep(step);
                }
            }

            int stars = StarCalculator.Cap(
                StarCalculator.Calculate(Game.Score, Game.LevelDefinition.starScores),
                Game.RelaxedThisRun);
            // Star events must count what this win ADDED: progress stores the
            // per-level maximum, so replaying a 3-star level used to feed the
            // StarSprint three more stars every time (the Race branch beside it
            // already guards with distinct levels).
            int starsBefore = ProgressService.Current.StarsFor(Game.Level);
            int starsEarned = Math.Max(0, stars - starsBefore);

            // Coins weigh NEW progress (CoinRules): computed from the stars held
            // BEFORE this win is recorded.
            Game.LastCoinsEarned = CoinRules.WinReward(starsBefore, stars, Game.RelaxedThisRun);
            MetaService.AddCoins(Game.LastCoinsEarned);

            ProgressService.RecordWin(Game.Level, stars);
            MetaService.RegisterLevelOutcome(won: true);
            // Event progress writes no file of its own: MissionService.RegisterWin's
            // save (next line) flushes the shared MetaState — keep this line above it.
            EventService.RegisterWin(Game.Level, starsEarned);
            MissionService.RegisterWin();

            yield return Game.BoardView.AnimateHideTiles();
            Game.RaiseLevelWon(stars);
        }
    }
}
