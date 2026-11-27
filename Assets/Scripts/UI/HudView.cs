using Match3.Game;
using TMPro;
using UnityEngine;

namespace Match3.UI
{
    /// <summary>
    /// Heads-up display: score, level, target and the countdown clock. A pure OBSERVER —
    /// it reacts to GameManager's events (and polls the clock) and never calls into game
    /// logic. Delete this object from the scene and the game still runs; that's the
    /// decoupling test.
    ///
    /// The score counts up with a small tween (rewarding on cascades). The clock is read
    /// every frame in <see cref="Update"/> rather than via an event, and turns red when
    /// low and flashes when a big match adds bonus seconds.
    /// </summary>
    public sealed class HudView : MonoBehaviour
    {
        [SerializeField] private GameManager gameManager;
        [SerializeField] private TMP_Text scoreText;
        [SerializeField] private TMP_Text timeText;
        [SerializeField] private TMP_Text targetText;
        [SerializeField] private TMP_Text levelText;
        [Tooltip("Optional big centre banner for 'Level Complete!'. Leave empty to skip.")]
        [SerializeField] private TMP_Text messageText;

        [Header("Score tween")]
        [SerializeField] private float scoreTweenDuration = 0.4f;

        [Header("Clock colours")]
        [SerializeField] private Color normalTimeColor = Color.white;
        [SerializeField] private Color lowTimeColor = new Color(0.95f, 0.30f, 0.25f);
        [SerializeField] private Color bonusFlashColor = new Color(0.30f, 0.85f, 0.40f);
        [SerializeField] private float lowTimeThreshold = 10f;
        [SerializeField] private float bonusFlashDuration = 0.5f;

        private static readonly string[] ColorNames = { "Red", "Green", "Blue", "Yellow", "Purple" };

        private int _displayedScore;
        private Coroutine _scoreTween;
        private float _bonusFlashUntil;
        private int _shownTenths = int.MinValue;

        private void Awake()
        {
            // Apply the Figma design language (UiTheme fonts) to the scene-authored
            // labels — a code-side restyle, so the scene needs no re-wiring.
            UiTheme.ApplyFont(scoreText, UiTheme.ButtonFont);
            UiTheme.ApplyFont(timeText, UiTheme.ButtonFont);
            UiTheme.ApplyFont(targetText, UiTheme.BodyFont);
            UiTheme.ApplyFont(levelText, UiTheme.BodyFont);
            UiTheme.ApplyFont(messageText, UiTheme.TitleFont);
            if (levelText != null)
                levelText.color = UiTheme.TextDim;

            // The scene ships a placeholder string in the banner label. It used to
            // be invisible (Playing cleared it on frame one), but the board intro
            // now holds the Init phase for ~0.6s — long enough to read it.
            SetBanner(string.Empty);

            // The score and clock change many times a second; a nested Canvas confines
            // their mesh rebuilds to a tiny canvas instead of dirtying the whole HUD.
            IsolateFrequentText(scoreText);
            IsolateFrequentText(timeText);
        }

        private static void IsolateFrequentText(TMP_Text text)
        {
            if (text != null && text.GetComponent<Canvas>() == null)
                text.gameObject.AddComponent<Canvas>();
        }

        private void OnEnable()
        {
            gameManager.ScoreChanged += HandleScoreChanged;
            gameManager.LevelChanged += HandleLevelChanged;
            gameManager.TimeBonusAwarded += HandleTimeBonus;
            gameManager.LevelCompleted += HandleLevelCompleted;
            gameManager.ShuffleStarted += HandleShuffleStarted;
            gameManager.PhaseChanged += HandlePhaseChanged;
            gameManager.MovesChanged += HandleMovesChanged;
            gameManager.ObjectivesChanged += HandleObjectivesChanged;
            gameManager.FinaleStarted += HandleFinaleStarted;
        }

        private void OnDisable()
        {
            gameManager.ScoreChanged -= HandleScoreChanged;
            gameManager.LevelChanged -= HandleLevelChanged;
            gameManager.TimeBonusAwarded -= HandleTimeBonus;
            gameManager.LevelCompleted -= HandleLevelCompleted;
            gameManager.ShuffleStarted -= HandleShuffleStarted;
            gameManager.PhaseChanged -= HandlePhaseChanged;
            gameManager.MovesChanged -= HandleMovesChanged;
            gameManager.ObjectivesChanged -= HandleObjectivesChanged;
            gameManager.FinaleStarted -= HandleFinaleStarted;
        }

        /// <summary>The Sugar Crush moment — flash the classic banner over the board.</summary>
        private void HandleFinaleStarted()
        {
            SetBanner("SWEET!");
        }

        private void Update()
        {
            // The clock label doubles as the MOVES counter in moves mode (no scene
            // change needed) — moves update via events, so Update leaves it alone.
            if (gameManager.Mode == GameMode.Moves)
                return;

            // The clock changes every frame, so the HUD polls it instead of making the
            // GameManager fire 60 events a second. Discrete values come via events.
            // Rebuild the label only when the displayed tenth changes — 10 string
            // allocs + canvas dirties per second instead of one per frame.
            float seconds = Mathf.Max(0f, gameManager.TimeLeft);
            int tenths = Mathf.FloorToInt(seconds * 10f);
            if (tenths != _shownTenths)
            {
                _shownTenths = tenths;
                timeText.text = $"{tenths * 0.1f:0.0}s";
            }

            if (Time.time < _bonusFlashUntil)
                timeText.color = bonusFlashColor;
            else
                timeText.color = seconds <= lowTimeThreshold ? lowTimeColor : normalTimeColor;
        }

        private void HandleMovesChanged(int movesLeft)
        {
            if (gameManager.Mode != GameMode.Moves)
                return;

            _shownTenths = int.MinValue; // the clock label was repurposed — drop its cache
            // Relaxed mode: the budget is effectively infinite — show it as such
            // (falls back to the number until the ∞ glyph is baked into the font).
            if (Prefs.RelaxedOn && movesLeft >= 900)
            {
                bool hasGlyph = timeText.font != null && timeText.font.HasCharacter('∞');
                timeText.text = hasGlyph ? "∞" : movesLeft.ToString();
                timeText.color = normalTimeColor;
                return;
            }
            // Bare number: the top bar draws a small "MOVES" caption above this label.
            timeText.text = movesLeft.ToString();
            timeText.color = movesLeft <= 3 ? lowTimeColor : normalTimeColor;

            // The genre's "5 moves left!" call-out — only on the move that crosses it
            // (Core's MovesWarning owns that rule; relaxed mode returned above).
            if (Match3.Core.MovesWarning.ShouldWarn(_lastMoves, movesLeft))
            {
                ShowTransientBanner($"{movesLeft} Moves Left!", 1.6f);
                AudioManager.Play(Sfx.Button, 0.7f);
                Haptics.Light();
            }
            _lastMoves = movesLeft;
        }

        private int _lastMoves = int.MinValue;
        private float _transientBannerUntil;
        private Coroutine _transientClear;

        /// <summary>
        /// A banner that clears itself after <paramref name="seconds"/> instead of on
        /// the next return to Playing — the move warning is raised mid-move, and the
        /// usual clear would wipe it the instant a one-wave move settles.
        /// </summary>
        private void ShowTransientBanner(string text, float seconds)
        {
            SetBanner(text);
            _transientBannerUntil = Time.unscaledTime + seconds;
            if (_transientClear != null)
                StopCoroutine(_transientClear);
            if (isActiveAndEnabled)
                _transientClear = StartCoroutine(ClearTransientBanner(text, seconds));
        }

        private System.Collections.IEnumerator ClearTransientBanner(string text, float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (messageText != null && messageText.text == text)
                SetBanner(string.Empty);
            _transientClear = null;
        }

        private void HandleObjectivesChanged()
        {
            if (gameManager.Mode != GameMode.Moves || gameManager.Objectives == null)
                return;

            // The icon chips (ObjectiveBarView) supersede the text summary when present.
            // Presence-based rather than a static flag: the bar attaches AFTER this view
            // subscribes, so a flag would lag one event behind (text + chips both visible).
            targetText.text = ObjectiveBarPresent ? string.Empty : ObjectiveSummary(gameManager.Objectives);
        }

        private ObjectiveBarView _objectiveBar;

        private bool ObjectiveBarPresent
        {
            get
            {
                if (_objectiveBar == null)
                    _objectiveBar = FindObjectOfType<ObjectiveBarView>();
                return _objectiveBar != null;
            }
        }

        /// <summary>"Score 450/600 | Red 12/30" — one entry per objective (fallback when no icon bar).</summary>
        private static string ObjectiveSummary(Match3.Core.ObjectiveTracker tracker)
        {
            var parts = new System.Text.StringBuilder();
            for (int i = 0; i < tracker.Count; i++)
            {
                if (i > 0) parts.Append("  |  ");

                Match3.Core.Objective objective = tracker.At(i);
                string label = objective.Type switch
                {
                    Match3.Core.ObjectiveType.Score => "Score",
                    Match3.Core.ObjectiveType.ClearJelly => "Jelly",
                    Match3.Core.ObjectiveType.ClearChocolate => "Chocolate",
                    Match3.Core.ObjectiveType.CollectIngredients => "Ingredients",
                    Match3.Core.ObjectiveType.ClearFrosting => "Frosting",
                    Match3.Core.ObjectiveType.HatchEggs => "Eggs",
                    Match3.Core.ObjectiveType.MakeStriped => "Striped",
                    Match3.Core.ObjectiveType.MakeWrapped => "Wrapped",
                    Match3.Core.ObjectiveType.MakeColorBomb => "Colour bombs",
                    _ => ColorNames[Mathf.Clamp(objective.ColorIndex, 0, ColorNames.Length - 1)],
                };

                parts.Append($"{label} {tracker.Progress(i)}/{objective.TargetAmount}");
            }
            return parts.ToString();
        }

        private void HandleLevelChanged(int level)
        {
            levelText.text = $"LEVEL {level}"; // small caps caption over the score (top bar)
            if (gameManager.Mode == GameMode.Moves)
            {
                string tag = Match3.Core.LevelDifficultyRules.Caption(Match3.Core.LevelDifficultyRules.For(level));
                if (tag != null)
                    levelText.text += $"  ·  <color=#{(tag == "HARD" ? "B38BFF" : "FF6B7D")}>{tag}</color>";
            }
            if (gameManager.Mode == GameMode.Moves && gameManager.Objectives != null)
                targetText.text = ObjectiveBarPresent ? string.Empty : ObjectiveSummary(gameManager.Objectives);
            else
                targetText.text = $"Target {gameManager.CurrentTarget}";
        }

        private void HandleLevelCompleted()
        {
            // Fires while the clock is paused, before the level number advances —
            // so gameManager.Level is still the level the player just cleared.
            SetBanner($"Level {gameManager.Level} Complete!");
        }

        private void HandleShuffleStarted()
        {
            SetBanner("No Moves!\nShuffling...");
        }

        private void HandlePhaseChanged(Match3.Game.GamePhase phase)
        {
            // Banners belong to the paused states; clear them the moment play
            // resumes — INIT included, because "Next" restarts into Init without
            // reloading the scene, and the finale's SWEET! used to hang over the
            // next level's intro (LevelResultPanel already hides on Init too).
            if (phase == Match3.Game.GamePhase.Init)
            {
                _lastMoves = int.MinValue; // a new attempt: its first count is a baseline, not a crossing
                _transientBannerUntil = 0f;
                SetBanner(string.Empty);
            }
            else if (phase == Match3.Game.GamePhase.Playing && Time.unscaledTime >= _transientBannerUntil)
            {
                SetBanner(string.Empty);
            }
        }

        private Coroutine _bannerPop;

        /// <summary>
        /// The centre banner ("No Moves! Shuffling…", the finale's SWEET!). Words
        /// that used to appear and vanish instantly now pop in on the house curve
        /// — unscaled, because shuffles and the finale run while the board is
        /// paused. Clearing it is still instant: play resumes, the word goes.
        /// </summary>
        private void SetBanner(string text)
        {
            if (messageText == null)
                return;

            if (_bannerPop != null)
            {
                StopCoroutine(_bannerPop);
                _bannerPop = null;
            }

            messageText.text = text;
            if (string.IsNullOrEmpty(text))
            {
                messageText.transform.localScale = Vector3.one;
                return;
            }
            if (Prefs.ReducedMotionOn || !isActiveAndEnabled)
            {
                messageText.transform.localScale = Vector3.one;
                return;
            }
            _bannerPop = StartCoroutine(PopBanner());
        }

        private System.Collections.IEnumerator PopBanner()
        {
            yield return UiTween.ScalePop(messageText.transform, 0.25f);
            _bannerPop = null;
        }

        private void HandleTimeBonus(float seconds)
        {
            _bonusFlashUntil = Time.time + bonusFlashDuration;
        }

        private void HandleScoreChanged(int score)
        {
            if (score == 0) // fresh level/game — snap, don't tween downwards
            {
                StopTween();
                _displayedScore = 0;
                scoreText.text = "0";
                return;
            }

            StopTween();
            _scoreTween = StartCoroutine(TweenScoreTo(score));
        }

        private System.Collections.IEnumerator TweenScoreTo(int target)
        {
            int from = _displayedScore;
            for (float t = 0f; t < 1f; t += Time.deltaTime / scoreTweenDuration)
            {
                _displayedScore = Mathf.RoundToInt(Mathf.Lerp(from, target, t));
                scoreText.text = _displayedScore.ToString();
                yield return null;
            }

            _displayedScore = target;
            scoreText.text = target.ToString();
        }

        private void StopTween()
        {
            if (_scoreTween != null)
            {
                StopCoroutine(_scoreTween);
                _scoreTween = null;
            }
        }
    }
}
