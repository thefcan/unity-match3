using Match3.Core;
using Match3.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Match3.UI
{
    /// <summary>
    /// The genre's level-start card: tap a level and see what it asks before you
    /// commit to it — the goals, the move budget, the stars you already hold, and a
    /// HARD / SUPER HARD tag where the curve spikes. Play starts the level; Close or
    /// a tap on the dim goes back to the map.
    ///
    /// It also stops a misplaced tap from costing anything: starting a level marks it
    /// in progress, and abandoning an in-progress level breaks the win streak.
    ///
    /// Goals are read from the level's own definition — the same data the game will
    /// build the board from — and worded by Core's <see cref="ObjectiveText"/>.
    /// </summary>
    public sealed class LevelIntroPanel : MonoBehaviour
    {
        private static readonly Color OverlayColor = new Color(0f, 0f, 0f, 0.78f);
        private static readonly Color HardColor = new Color(0.62f, 0.42f, 1f);
        private static readonly Color SuperHardColor = new Color(1f, 0.33f, 0.42f);
        private const int MaxGoalLines = 4;

        private GameObject _root;
        private Image _card;
        private TMP_Text _title;
        private Image _tagPill;
        private TMP_Text _tagLabel;
        private readonly TMP_Text[] _goalLines = new TMP_Text[MaxGoalLines];
        private readonly Image[] _goalIcons = new Image[MaxGoalLines];
        private TMP_Text _moves;
        private readonly Image[] _stars = new Image[3];
        private System.Action _onPlay;

        public static LevelIntroPanel Attach(Canvas canvas)
        {
            var host = new GameObject(nameof(LevelIntroPanel), typeof(RectTransform));
            host.transform.SetParent(canvas.transform, false);
            var rect = (RectTransform)host.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;

            host.SetActive(false);
            var panel = host.AddComponent<LevelIntroPanel>();
            panel.Build();
            panel._root.SetActive(false);
            host.SetActive(true);
            return panel;
        }

        /// <summary>Shows the card for <paramref name="level"/>; Play calls <paramref name="onPlay"/>.</summary>
        public void Show(int level, LevelDefinition definition, System.Action onPlay)
        {
            _onPlay = onPlay;
            _card.color = UiTheme.ThemeCard;
            _title.text = $"LEVEL {level}";

            LevelDifficulty difficulty = LevelDifficultyRules.For(level);
            string caption = LevelDifficultyRules.Caption(difficulty);
            _tagPill.gameObject.SetActive(caption != null);
            if (caption != null)
            {
                _tagLabel.text = caption;
                _tagPill.color = difficulty == LevelDifficulty.SuperHard ? SuperHardColor : HardColor;
            }

            // Each goal wears the icon its HUD chip will wear in play (ObjectiveIcons),
            // so the card teaches the player what to look for on the board.
            int lines = 0;
            if (definition != null)
            {
                Objective[] objectives = definition.ToObjectives();
                int specialColor = ObjectiveTracker.SpecialIconColor(objectives, UiTheme.CandyColors.Length);
                foreach (Objective objective in objectives)
                {
                    if (lines == MaxGoalLines) break;
                    _goalLines[lines].text = ObjectiveText.Goal(objective);
                    _goalLines[lines].gameObject.SetActive(true);
                    (Sprite sprite, Color tint) = ObjectiveIcons.For(objective, specialColor);
                    _goalIcons[lines].sprite = sprite;
                    _goalIcons[lines].color = tint;
                    _goalIcons[lines].gameObject.SetActive(sprite != null);
                    lines++;
                }
            }
            for (int i = lines; i < MaxGoalLines; i++)
            {
                _goalLines[i].gameObject.SetActive(false);
                _goalIcons[i].gameObject.SetActive(false);
            }

            _moves.text = definition == null
                ? string.Empty
                : Prefs.RelaxedOn ? "RELAXED  ·  NO MOVE LIMIT" : $"{definition.movesLimit} MOVES";

            int stars = ProgressService.Current.StarsFor(level);
            for (int i = 0; i < _stars.Length; i++)
                _stars[i].color = i < stars ? UiTheme.Gold : UiTheme.StarDim;

            UiTween.OpenPanel(this, _root, _card.transform);
        }

        private void Hide() => UiTween.ClosePanel(this, _root);

        private void OnClose()
        {
            AudioManager.Play(Sfx.Button);
            Hide();
        }

        private void OnPlay()
        {
            System.Action play = _onPlay;
            _onPlay = null;
            Hide();
            play?.Invoke(); // StartLevel plays its own button sound and fades the scene
        }

        // ---- Construction ---------------------------------------------------------------

        private void Build()
        {
            _root = CreateRect("Overlay", transform, Vector2.zero, Vector2.one, Vector2.zero);
            _root.AddComponent<Image>().color = OverlayColor;
            var dismiss = _root.AddComponent<Button>(); // tap the dim to go back
            dismiss.transition = Selectable.Transition.None;
            dismiss.onClick.AddListener(OnClose);

            GameObject cardGo = CreateRect("Card", _root.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(860f, 1060f));
            _card = cardGo.AddComponent<Image>(); // its raycast keeps taps on the card from closing it
            UiTheme.ApplySprite(_card, UiTheme.Round, UiTheme.ThemeCard);
            Transform content = cardGo.transform;

            _title = CreateText("Title", content, new Vector2(0f, 420f), 76f, FontStyles.Bold);
            UiTheme.ApplyFont(_title, UiTheme.TitleFont);

            GameObject tagGo = CreateRect("Difficulty", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(300f, 60f));
            tagGo.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 330f);
            _tagPill = tagGo.AddComponent<Image>();
            UiTheme.ApplySprite(_tagPill, UiTheme.Pill, HardColor);
            _tagPill.raycastTarget = false;
            _tagLabel = CreateText("Label", tagGo.transform, Vector2.zero, 30f, FontStyles.Bold);
            UiTheme.ApplyFont(_tagLabel, UiTheme.ButtonFont);
            _tagLabel.characterSpacing = 6f;
            Stretch(_tagLabel.rectTransform);

            for (int i = 0; i < _stars.Length; i++)
            {
                GameObject starGo = CreateRect($"Star{i}", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(76f, 76f));
                starGo.GetComponent<RectTransform>().anchoredPosition = new Vector2((i - 1) * 96f, 225f);
                _stars[i] = starGo.AddComponent<Image>();
                _stars[i].sprite = UiTheme.StarSprite;
                _stars[i].raycastTarget = false;
            }

            TMP_Text goalsTitle = CreateText("GoalsTitle", content, new Vector2(0f, 120f), 30f, FontStyles.Bold);
            UiTheme.ApplyFont(goalsTitle, UiTheme.BodyFont);
            goalsTitle.color = UiTheme.Gold;
            goalsTitle.characterSpacing = 8f;
            goalsTitle.text = "GOALS";

            for (int i = 0; i < MaxGoalLines; i++)
            {
                // Icon in a 60px column at the left, text after it: the pair spans the
                // same 680px the bulleted line used to.
                float y = 50f - i * 66f;
                GameObject iconGo = CreateRect($"GoalIcon{i}", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                                               new Vector2(56f, 56f));
                iconGo.GetComponent<RectTransform>().anchoredPosition = new Vector2(-312f, y);
                _goalIcons[i] = iconGo.AddComponent<Image>();
                _goalIcons[i].preserveAspect = true;
                _goalIcons[i].raycastTarget = false;

                _goalLines[i] = CreateText($"Goal{i}", content, new Vector2(36f, y), 38f, FontStyles.Bold);
                UiTheme.ApplyFont(_goalLines[i], UiTheme.BodyFont);
                _goalLines[i].alignment = TextAlignmentOptions.MidlineLeft;
                _goalLines[i].rectTransform.sizeDelta = new Vector2(608f, 60f);
                _goalLines[i].enableAutoSizing = true;
                _goalLines[i].fontSizeMin = 26f;
                _goalLines[i].fontSizeMax = 38f;
            }

            _moves = CreateText("Moves", content, new Vector2(0f, -230f), 34f, FontStyles.Bold);
            UiTheme.ApplyFont(_moves, UiTheme.BodyFont);
            _moves.color = UiTheme.TextDim;
            _moves.characterSpacing = 4f;

            GameObject playGo = CreateRect("PlayButton", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(560f, 120f));
            playGo.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -350f);
            var playImage = playGo.AddComponent<Image>();
            UiTheme.ApplySprite(playImage, UiTheme.PillPink, Color.white);
            if (playImage.sprite == null)
                playImage.color = UiTheme.Cta;
            var play = playGo.AddComponent<Button>();
            playGo.AddComponent<PressableButton>();
            play.targetGraphic = playImage;
            play.onClick.AddListener(OnPlay);
            TMP_Text playLabel = CreateText("Label", playGo.transform, Vector2.zero, 48f, FontStyles.Bold);
            UiTheme.ApplyFont(playLabel, UiTheme.ButtonFont);
            playLabel.text = "PLAY";
            Stretch(playLabel.rectTransform);

            UiWidgets.ClosePill(content, new Vector2(0f, -470f), OnClose);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static GameObject CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.sizeDelta = anchorMin == anchorMax ? size : Vector2.zero;
            return go;
        }

        private static TMP_Text CreateText(string name, Transform parent, Vector2 position, float fontSize, FontStyles style)
        {
            GameObject go = CreateRect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(780f, 90f));
            go.GetComponent<RectTransform>().anchoredPosition = position;
            var text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            return text;
        }
    }
}
