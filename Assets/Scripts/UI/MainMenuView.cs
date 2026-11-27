using Match3.Core;
using Match3.Game;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Match3.UI
{
    /// <summary>
    /// The main menu + scrollable level map, built entirely at runtime (the MainMenu
    /// scene holds only a camera and this component). Implements the Figma design
    /// ("Candy Match — Game UI"): gradient background, Baloo 2 display type, rounded
    /// level cards with candy chips + star pips, a pink gradient Continue CTA and a
    /// quiet Time Attack secondary button. Levels come from Resources/LevelCatalog,
    /// stars and locks from <see cref="ProgressService"/>.
    /// </summary>
    public sealed class MainMenuView : MonoBehaviour
    {
        private const float RowHeight = 150f;
        private const float RowSpacing = 24f;
        private const float RowPitch = RowHeight + RowSpacing;
        private const float ListPadding = 8f;
        // Rows are VIRTUALIZED: a fixed pool rebinds while scrolling, so an 80-level
        // catalog costs ~12 rows of UI objects instead of building every row eagerly.
        private const int RowPoolSize = 12;

        private LevelCatalog _catalog;
        private RectTransform _listContent;
        private RectTransform _listViewport;
        private readonly System.Collections.Generic.List<LevelRow> _rows = new System.Collections.Generic.List<LevelRow>();
        private int _firstRowIndex = -1;
        private TMP_Text _continueLabel;
        private System.Func<string> _continueLabelFor;

        private void OnEnable()
        {
            CloudBridge.ProgressRefreshed += HandleProgressRefreshed;
        }

        private void OnDisable()
        {
            CloudBridge.ProgressRefreshed -= HandleProgressRefreshed;
        }

        /// <summary>
        /// A cloud merge changed the save — rebind the visible rows, re-label the
        /// Continue CTA and jump the map to the (possibly much further) level the
        /// merge unlocked.
        /// </summary>
        private void HandleProgressRefreshed()
        {
            _firstRowIndex = -1;
            RefreshVisibleRows();
            if (_continueLabel != null && _continueLabelFor != null)
                _continueLabel.text = _continueLabelFor();
            if (_listContent != null && _listViewport != null)
                ApplyCurrentLevelScroll(_listViewport);
        }

        private void Start()
        {
            // The menu wears the theme of wherever the player currently is in the
            // campaign — and hums its chapter's music.
            UiTheme.SetThemeForLevel(ProgressService.Current.HighestUnlocked);
            MusicManager.PlayForLevel(ProgressService.Current.HighestUnlocked);
            if (Camera.main != null)
                Camera.main.backgroundColor = UiTheme.ThemeBgBottom;

            EnsureEventSystem();
            Canvas canvas = BuildCanvas();
            BuildMenu(canvas.transform);
        }

        private static void EnsureEventSystem()
        {
            if (FindObjectOfType<EventSystem>() != null)
                return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        private static Canvas BuildCanvas()
        {
            var go = new GameObject("MenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            UiTheme.ApplyUiScale(scaler); // accessibility "Big text"
            return canvas;
        }

        private void BuildMenu(Transform canvas)
        {
            // The gradient sprite is NEUTRAL (white->gray) — the theme tint gives it
            // its hue, so the same sprite serves every chapter's ambience. It stays on
            // the canvas root so it bleeds under notches; everything else moves into
            // the safe-area host below.
            Image background = NewImage("Background", canvas, UiTheme.ThemeBgTop);
            UiTheme.ApplySprite(background, UiTheme.BgGradient, UiTheme.ThemeBgTop);
            if (background.sprite == null)
                background.color = UiTheme.ThemeBgBottom;
            Stretch(background.rectTransform, Vector2.zero, Vector2.one);
            background.raycastTarget = false;

            // Faint candy silhouettes between the gradient and the UI (Stitch decor).
            BuildFloatingCandies(canvas);

            Transform content = BuildSafeAreaHost(canvas);

            // 92pt in a 620-wide box: clears the corner opener pills on both sides
            // (the 112pt/980 version collided with DAILY and CHEST on device).
            TMP_Text title = NewText("Title", content, "Candy Match", 92f, FontStyles.Bold, UiTheme.TitleFont);
            Anchor(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -130f), new Vector2(620f, 130f));
            title.enableWordWrapping = false;
            title.outlineWidth = 0.08f; // soft gold halo, straight from the Stitch logo
            title.outlineColor = new Color32(255, 199, 61, 140);

            // the five candy dots under the logo
            var dots = NewRect("CandyDots", content);
            Anchor(dots, new Vector2(0.5f, 1f), new Vector2(0f, -235f), new Vector2(300f, 36f));
            for (int i = 0; i < UiTheme.CandyColors.Length; i++)
            {
                Image dot = NewImage($"Dot{i}", dots.transform, UiTheme.CandyColors[i]);
                UiTheme.ApplySprite(dot, UiTheme.CircleSprite, UiTheme.CandyColors[i]);
                var dotRect = dot.rectTransform;
                dotRect.anchorMin = dotRect.anchorMax = new Vector2(0.5f, 0.5f);
                dotRect.sizeDelta = new Vector2(30f, 30f);
                dotRect.anchoredPosition = new Vector2((i - 2) * 56f, 0f);
                dot.raycastTarget = false;
            }

            var catalogForCount = Resources.Load<LevelCatalog>("LevelCatalog");
            int levelCount = catalogForCount != null && catalogForCount.Count > 0 ? catalogForCount.Count : 60;
            TMP_Text subtitle = NewText("Subtitle", content, $"A SWEET {levelCount}-LEVEL CAMPAIGN", 32f, FontStyles.Bold, UiTheme.BodyFont);
            subtitle.color = new Color(UiTheme.Gold.r, UiTheme.Gold.g, UiTheme.Gold.b, 0.85f);
            subtitle.characterSpacing = 4f;
            // 560 wide (was 900): with four opener pills per corner column, the
            // wide box's centered glyphs drifted into the columns under Big-text's
            // 10% squeeze — same collision class the 620-wide title fix solved.
            Anchor(subtitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -300f), new Vector2(560f, 60f));

            TMP_Text mapLabel = NewText("MapLabel", content, "L E V E L   M A P", 30f, FontStyles.Bold, UiTheme.BodyFont);
            mapLabel.color = UiTheme.TextDim;
            Anchor(mapLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -370f), new Vector2(900f, 44f));

            // The coin balance is the fourth slot of the RIGHT opener column (under
            // EVENT), mirroring ALBUM on the left: the centre row under the subtitle
            // collided with the wrapped subtitle and the list top on a phone.
            UiWidgets.CoinPill(content, new Vector2(1f, 1f), new Vector2(-24f - 105f, -288f - 38f));

            BuildLevelList(content);
            BuildButtons(content);

            SettingsPanel.Attach(canvas.GetComponent<Canvas>(), content, null);
            StreakPanel.Attach(canvas.GetComponent<Canvas>(), content);
            // Day-2 economy: tasks + town stack under DAILY on the left, the chest
            // docks under the settings/RANKS cluster on the right.
            TasksPanel.Attach(canvas.GetComponent<Canvas>(), content);
            TownPanel.Attach(canvas.GetComponent<Canvas>(), content);
            ChestPanel.Attach(canvas.GetComponent<Canvas>(), content);
            EventsPanel.Attach(canvas.GetComponent<Canvas>(), content);
            AlbumPanel.Attach(canvas.GetComponent<Canvas>(), content);
            // Last, so it draws above every other panel: it can open from the map.
            _intro = LevelIntroPanel.Attach(canvas.GetComponent<Canvas>());
        }

        private static Transform BuildSafeAreaHost(Transform canvas)
        {
            var go = new GameObject("SafeArea", typeof(RectTransform));
            go.transform.SetParent(canvas, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            go.AddComponent<SafeAreaFitter>();
            return go.transform;
        }

        private void BuildLevelList(Transform canvas)
        {
            var scrollGo = new GameObject("LevelScroll", typeof(RectTransform), typeof(ScrollRect));
            scrollGo.transform.SetParent(canvas, false);
            var scrollRect = (RectTransform)scrollGo.transform;
            scrollRect.anchorMin = new Vector2(0.05f, 0.2f);
            scrollRect.anchorMax = new Vector2(0.95f, 0.78f);
            scrollRect.sizeDelta = Vector2.zero;

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var viewport = (RectTransform)viewportGo.transform;
            Stretch(viewport, Vector2.zero, Vector2.one);
            viewportGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);

            // Plain RectTransform content — no layout group / size fitter: rows are
            // positioned by hand from their catalog index, which is what makes the
            // pooled virtualization possible (and kills per-frame layout rebuilds).
            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewportGo.transform, false);
            var content = (RectTransform)contentGo.transform;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            _catalog = Resources.Load<LevelCatalog>("LevelCatalog");
            if (_catalog == null || _catalog.Count == 0)
            {
                TMP_Text missing = NewText("NoLevels", content, "No levels found.\nRun Match3 > Generate > Level Definitions.", 36f, FontStyles.Normal, UiTheme.BodyFont);
                missing.rectTransform.sizeDelta = new Vector2(0f, 160f);
                return;
            }

            _listContent = content;
            content.sizeDelta = new Vector2(0f, ListPadding * 2f + _catalog.Count * RowHeight + (_catalog.Count - 1) * RowSpacing);

            int poolSize = Mathf.Min(RowPoolSize, _catalog.Count);
            for (int i = 0; i < poolSize; i++)
                _rows.Add(new LevelRow(content, ShowIntro));

            scroll.onValueChanged.AddListener(_ => RefreshVisibleRows());
            RefreshVisibleRows();
            _listViewport = viewport;
            ScrollToCurrentLevel(viewport);
        }

        /// <summary>
        /// Opens the map centred on the row the player will actually play next —
        /// landing on level 1 every visit costs a late player ~15 screens of
        /// scrolling on the 120-level campaign. Applied twice: once immediately
        /// (no top-of-list flash) and again a frame later, because the viewport
        /// rect only settles after the CanvasScaler's first layout pass.
        /// </summary>
        private void ScrollToCurrentLevel(RectTransform viewport)
        {
            ApplyCurrentLevelScroll(viewport);
            StartCoroutine(ReapplyScrollAfterLayout(viewport));
        }

        private System.Collections.IEnumerator ReapplyScrollAfterLayout(RectTransform viewport)
        {
            yield return null;
            ApplyCurrentLevelScroll(viewport);
        }

        private void ApplyCurrentLevelScroll(RectTransform viewport)
        {
            // Centre on the campaign's GOAL, not just the frontier: once every level is
            // beaten that is the earliest one still short of three stars.
            int index = Mathf.Clamp(ProgressService.Current.NextGoal(_catalog.Count).Level, 1, _catalog.Count) - 1;
            Canvas.ForceUpdateCanvases();
            float rowCentre = ListPadding + index * RowPitch + RowHeight * 0.5f;
            float viewportHeight = viewport.rect.height;
            float maxScroll = Mathf.Max(0f, _listContent.sizeDelta.y - viewportHeight);
            float target = Mathf.Clamp(rowCentre - viewportHeight * 0.5f, 0f, maxScroll);
            _listContent.anchoredPosition = new Vector2(_listContent.anchoredPosition.x, target);
            RefreshVisibleRows();
        }

        /// <summary>Rebinds the row pool to the catalog window under the viewport. No-op until the window moves.</summary>
        private void RefreshVisibleRows()
        {
            if (_listContent == null || _rows.Count == 0)
                return;

            float scrolled = Mathf.Max(0f, _listContent.anchoredPosition.y);
            int first = Mathf.Clamp(Mathf.FloorToInt((scrolled - ListPadding) / RowPitch),
                                    0, Mathf.Max(0, _catalog.Count - _rows.Count));
            if (first == _firstRowIndex)
                return;
            _firstRowIndex = first;

            // Once the campaign is beaten the row the CTA points at is a finished level
            // like any other — the map centres on it, and then gives the eye nothing to
            // land on. Resolved once per pass, not once per row.
            CampaignGoal goal = ProgressService.Current.NextGoal(_catalog.Count);
            int improveLevel = goal.Kind == CampaignGoalKind.Improve ? goal.Level : 0;

            for (int i = 0; i < _rows.Count; i++)
            {
                int number = first + i + 1;
                if (number <= _catalog.Count)
                    _rows[i].Bind(number, _catalog.Get(number), ListPadding + (number - 1) * RowPitch,
                                  number == improveLevel);
                else
                    _rows[i].Hide();
            }
        }

        /// <summary>
        /// One pooled level-map row. Every child element exists from construction and
        /// <see cref="Bind"/> only restyles/toggles them, so scrolling re-uses objects
        /// instead of instantiating — the virtualization's other half.
        /// </summary>
        private sealed class LevelRow
        {
            private static readonly Color BadgeDone = new Color(0.16f, 0.55f, 0.35f);

            // Shown on the row that OPENS each chapter (levels 21/41/61) — names
            // follow the ThemeCurve anchors the chapters drift between.
            private static readonly string[] ChapterCaptions =
            {
                "CHAPTER 1 — PURPLE NIGHT",
                "CHAPTER 2 — OCEAN TEAL",
                "CHAPTER 3 — DUSK PLUM",
                "CHAPTER 4 — EMBER DAWN",
                "CHAPTER 5 — CANDY GARDEN",
                "CHAPTER 6 — BERRY TWILIGHT",
            };

            private readonly GameObject _go;
            private readonly RectTransform _rect;
            private readonly CanvasGroup _group;
            private readonly Button _button;
            private readonly Image _outline;
            private readonly Image _chip;
            private readonly TMP_Text _number;
            private readonly TMP_Text _label;
            private readonly TMP_Text _chapter;
            private readonly Image[] _pips = new Image[3];
            private readonly Image _badge;
            private readonly TMP_Text _badgeLabel;
            private readonly Image _lock;

            private LevelDefinition _definition;
            private int _levelNumber;

            public LevelRow(Transform content, System.Action<LevelDefinition, int> onClick)
            {
                _go = new GameObject("LevelRow", typeof(RectTransform), typeof(Image), typeof(Button), typeof(CanvasGroup));
                _go.transform.SetParent(content, false);
                _rect = (RectTransform)_go.transform;
                _rect.anchorMin = new Vector2(0f, 1f);
                _rect.anchorMax = new Vector2(1f, 1f);
                _rect.pivot = new Vector2(0.5f, 1f);
                _rect.sizeDelta = new Vector2(-2f * ListPadding, RowHeight);
                _group = _go.GetComponent<CanvasGroup>();

                var card = _go.GetComponent<Image>();
                UiTheme.ApplySprite(card, UiTheme.Round, UiTheme.ThemeCard);

                _button = _go.GetComponent<Button>();
                _go.AddComponent<PressableButton>();
                _button.targetGraphic = card;
                _button.onClick.AddListener(() => onClick(_definition, _levelNumber));

                _outline = NewImage("Outline", _go.transform, UiTheme.Cta);
                UiTheme.ApplySprite(_outline, UiTheme.RoundOutline, UiTheme.Cta);
                Stretch(_outline.rectTransform, Vector2.zero, Vector2.one);
                _outline.raycastTarget = false;

                // candy chip with the level number — the chip colour cycles the candy palette
                _chip = NewImage("Chip", _go.transform, Color.white);
                UiTheme.ApplySprite(_chip, UiTheme.CircleSprite, Color.white);
                var chipRect = _chip.rectTransform;
                chipRect.anchorMin = chipRect.anchorMax = new Vector2(0f, 0.5f);
                chipRect.sizeDelta = new Vector2(96f, 96f);
                chipRect.anchoredPosition = new Vector2(76f, 0f);
                _chip.raycastTarget = false;

                _number = NewText("Number", _chip.transform, string.Empty, 44f, FontStyles.Bold, UiTheme.ButtonFont);
                Stretch(_number.rectTransform, Vector2.zero, Vector2.one);

                // Stitch card layout: title upper-left, star pips UNDER the title,
                // status badge / lock on the right edge.
                _label = NewText("Label", _go.transform, string.Empty, 44f, FontStyles.Bold, UiTheme.BodyFont);
                _label.alignment = TextAlignmentOptions.MidlineLeft;
                var labelRect = _label.rectTransform;
                labelRect.anchorMin = labelRect.anchorMax = new Vector2(0f, 0.5f);
                labelRect.pivot = new Vector2(0f, 0.5f);
                labelRect.anchoredPosition = new Vector2(150f, 16f);
                labelRect.sizeDelta = new Vector2(430f, 52f);

                _chapter = NewText("Chapter", _go.transform, string.Empty, 22f, FontStyles.Bold, UiTheme.BodyFont);
                _chapter.alignment = TextAlignmentOptions.MidlineLeft;
                _chapter.color = UiTheme.Gold;
                _chapter.characterSpacing = 3f;
                var chapterRect = _chapter.rectTransform;
                chapterRect.anchorMin = chapterRect.anchorMax = new Vector2(0f, 0.5f);
                chapterRect.pivot = new Vector2(0f, 0.5f);
                chapterRect.anchoredPosition = new Vector2(150f, 54f);
                chapterRect.sizeDelta = new Vector2(430f, 28f);
                _chapter.gameObject.SetActive(false);

                for (int i = 0; i < 3; i++)
                {
                    Image pip = NewImage($"Star{i}", _go.transform, UiTheme.StarDim);
                    UiTheme.ApplySprite(pip, UiTheme.StarSprite, UiTheme.StarDim);
                    var pipRect = pip.rectTransform;
                    pipRect.anchorMin = pipRect.anchorMax = new Vector2(0f, 0.5f);
                    pipRect.sizeDelta = new Vector2(44f, 44f);
                    pipRect.anchoredPosition = new Vector2(172f + i * 50f, -32f);
                    if (pip.sprite == null) // fallback: rotated square reads as a diamond pip
                        pip.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    pip.raycastTarget = false;
                    _pips[i] = pip;
                }

                // Status badge (Stitch design): green DONE on completed rows, pink PLAY
                // on the current one — a quick read of where you are in the campaign.
                _badge = NewImage("Badge", _go.transform, UiTheme.Cta);
                UiTheme.ApplySprite(_badge, UiTheme.Pill, UiTheme.Cta);
                var badgeRect = _badge.rectTransform;
                badgeRect.anchorMin = badgeRect.anchorMax = new Vector2(1f, 0.5f);
                badgeRect.sizeDelta = new Vector2(150f, 56f);
                badgeRect.anchoredPosition = new Vector2(-110f, 0f); // right edge, Stitch-style
                _badge.raycastTarget = false;

                _badgeLabel = NewText("Label", _badge.transform, string.Empty, 26f, FontStyles.Bold, UiTheme.BodyFont);
                _badgeLabel.characterSpacing = 3f;
                Stretch(_badgeLabel.rectTransform, Vector2.zero, Vector2.one);

                _lock = NewImage("Lock", _go.transform, UiTheme.TextDim);
                UiTheme.ApplySprite(_lock, UiTheme.LockSprite, UiTheme.TextDim);
                var lockRect = _lock.rectTransform;
                lockRect.anchorMin = lockRect.anchorMax = new Vector2(1f, 0.5f);
                lockRect.sizeDelta = new Vector2(52f, 52f);
                lockRect.anchoredPosition = new Vector2(-70f, 0f);
                _lock.raycastTarget = false;
            }

            public void Bind(int number, LevelDefinition definition, float top, bool isImproveGoal = false)
            {
                _levelNumber = number;
                _definition = definition;
                _go.SetActive(true);
                _rect.anchoredPosition = new Vector2(0f, -top);

                bool unlocked = ProgressService.Current.IsUnlocked(number);
                bool completed = ProgressService.Current.IsCompleted(number);
                bool isCurrent = unlocked && !completed;
                int stars = ProgressService.Current.StarsFor(number);

                _group.alpha = unlocked ? 1f : 0.55f;
                _button.interactable = unlocked;
                // The pink ring means "this is the one to play": the frontier during the
                // campaign, the earliest level short of three stars after it.
                _outline.gameObject.SetActive(isCurrent || isImproveGoal);

                _chip.color = unlocked ? UiTheme.CandyColors[(number - 1) % UiTheme.CandyColors.Length] : UiTheme.ThemeSlot;
                _number.text = number.ToString();
                _number.color = unlocked ? UiTheme.TextPrimary : UiTheme.TextDim;

                // The genre's hard-level marker, inline after the number so the row
                // layout is untouched. Locked rows keep it too: knowing a wall is
                // coming is the point.
                string tag = Match3.Core.LevelDifficultyRules.Caption(Match3.Core.LevelDifficultyRules.For(number));
                _label.text = tag == null
                    ? $"Level {number}"
                    : $"Level {number}  <size=55%><color=#{(tag == "HARD" ? "9E6BFF" : "FF5468")}>{tag}</color></size>";
                _label.color = unlocked ? UiTheme.TextPrimary : UiTheme.TextDim;

                // Level 1 wears its chapter caption too — "CHAPTER 1 — PURPLE
                // NIGHT" was authored but never shown.
                bool chapterStart = (number - 1) % Match3.Core.ThemeCurve.ChapterLength == 0;
                _chapter.gameObject.SetActive(chapterStart);
                if (chapterStart)
                {
                    int chapter = (number - 1) / Match3.Core.ThemeCurve.ChapterLength;
                    _chapter.text = ChapterCaptions[Mathf.Clamp(chapter, 0, ChapterCaptions.Length - 1)];
                }

                for (int i = 0; i < _pips.Length; i++)
                {
                    _pips[i].gameObject.SetActive(unlocked);
                    _pips[i].color = i < stars ? UiTheme.Gold : UiTheme.StarDim;
                }

                bool showBadge = unlocked && (completed || isCurrent);
                _badge.gameObject.SetActive(showBadge);
                if (showBadge)
                {
                    bool callToPlay = isCurrent || isImproveGoal;
                    _badge.color = callToPlay ? UiTheme.Cta : BadgeDone;
                    _badgeLabel.text = isCurrent ? "PLAY" : isImproveGoal ? "3-STAR" : "DONE";
                }

                _lock.gameObject.SetActive(!unlocked);
            }

            public void Hide() => _go.SetActive(false);
        }

        private void BuildButtons(Transform canvas)
        {
            var catalog = Resources.Load<LevelCatalog>("LevelCatalog");

            // The CTA reads progress at CLICK time, not at build time: a cloud
            // merge landing while the menu is open used to leave the button
            // pointing at the old level (its label is refreshed alongside).
            // ...and it follows the campaign's GOAL (PlayerProgress.NextGoal): the next
            // unbeaten level, then — once all are beaten — the earliest one short of
            // three stars, so finishing the game changes what the button says instead
            // of leaving it on "Continue – Level 120" for good.
            CampaignGoal Goal() =>
                ProgressService.Current.NextGoal(catalog != null && catalog.Count > 0 ? catalog.Count : 1);

            string GoalLabel()
            {
                CampaignGoal goal = Goal();
                switch (goal.Kind)
                {
                    case CampaignGoalKind.Improve: return $"3-Star  –  Level {goal.Level}  >";
                    case CampaignGoalKind.Perfect: return "All Stars!  –  Replay  >";
                    default: return $"Continue  –  Level {goal.Level}  >";
                }
            }

            Button cta = NewButton("ContinueButton", canvas, GoalLabel(), UiTheme.PillPink, Color.white,
                UiTheme.TextPrimary, () =>
                {
                    int level = Goal().Level;
                    ShowIntro(catalog != null ? catalog.Get(level) : null, level);
                });
            Anchor((RectTransform)cta.transform, new Vector2(0.5f, 0f), new Vector2(0f, 260f), new Vector2(720f, 132f));
            _continueLabel = cta.GetComponentInChildren<TMP_Text>();
            _continueLabelFor = GoalLabel;

            Button timeAttack = NewButton("TimeAttackButton", canvas, "Time Attack", UiTheme.Pill, UiTheme.Card,
                UiTheme.TextDim, StartTimeAttack);
            Anchor((RectTransform)timeAttack.transform, new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(720f, 110f));
            Image taOutline = NewImage("Outline", timeAttack.transform, UiTheme.OutlineDim);
            UiTheme.ApplySprite(taOutline, UiTheme.PillOutline, UiTheme.OutlineDim);
            Stretch(taOutline.rectTransform, Vector2.zero, Vector2.one);
            taOutline.raycastTarget = false;
        }

        private LevelIntroPanel _intro;

        /// <summary>
        /// Every way into a level goes through its intro card first (the genre's
        /// level-start popup); Play on the card is what actually starts it.
        /// </summary>
        private void ShowIntro(LevelDefinition definition, int number)
        {
            if (_intro == null)
            {
                StartLevel(definition, number);
                return;
            }
            AudioManager.Play(Sfx.Button);
            _intro.Show(number, definition, () => StartLevel(definition, number));
        }

        private void StartLevel(LevelDefinition definition, int number)
        {
            AudioManager.Play(Sfx.Button);
            GameSession.Mode = GameMode.Moves;
            GameSession.SelectedLevel = definition;
            GameSession.SelectedLevelIndex = number;
            ScreenFader.LoadScene("Game");
        }

        private void StartTimeAttack()
        {
            AudioManager.Play(Sfx.Button);
            GameSession.Mode = GameMode.TimeAttack;
            GameSession.SelectedLevel = null;
            GameSession.SelectedLevelIndex = 1;
            ScreenFader.LoadScene("Game");
        }

        /// <summary>
        /// Five faint, statically-placed candy silhouettes between the gradient and
        /// the UI — the Stitch backdrop decor. No animation, so zero per-frame cost.
        /// </summary>
        private static void BuildFloatingCandies(Transform canvas)
        {
            var library = Resources.Load<CandySpriteLibrary>("CandySpriteLibrary");
            if (library == null)
                return;

            (Vector2 pos, float size, float angle, int color)[] spots =
            {
                (new Vector2(-380f, 620f), 240f, -18f, 0),
                (new Vector2(420f, 380f), 190f, 24f, 2),
                (new Vector2(-430f, -240f), 210f, 12f, 3),
                (new Vector2(400f, -520f), 260f, -28f, 4),
                (new Vector2(-120f, -760f), 170f, 40f, 1),
            };
            foreach ((Vector2 pos, float size, float angle, int color) spot in spots)
            {
                Sprite sprite = library.For(spot.color, Match3.Core.TileKind.Normal);
                if (sprite == null)
                    continue;
                Image decor = NewImage($"Decor{spot.color}", canvas, new Color(1f, 1f, 1f, 0.05f));
                decor.sprite = sprite;
                decor.raycastTarget = false;
                var rect = decor.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = Vector2.one * spot.size;
                rect.anchoredPosition = spot.pos;
                rect.localRotation = Quaternion.Euler(0f, 0f, spot.angle);
            }
        }

        // ---- Small UI builders --------------------------------------------------------

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        private static Image NewImage(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            return image;
        }

        private static TMP_Text NewText(string name, Transform parent, string text, float size, FontStyles style, TMP_FontAsset font)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            UiTheme.ApplyFont(tmp, font);
            return tmp;
        }

        private Button NewButton(string name, Transform parent, string label, Sprite sprite, Color spriteColor,
                                 Color labelColor, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            UiTheme.ApplySprite(image, sprite, spriteColor);
            if (sprite == null)
                image.color = spriteColor == Color.white ? UiTheme.Cta : spriteColor;
            var button = go.GetComponent<Button>();
            go.AddComponent<PressableButton>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);

            TMP_Text text = NewText("Label", go.transform, label, 48f, FontStyles.Bold, UiTheme.ButtonFont);
            text.color = labelColor;
            Stretch(text.rectTransform, Vector2.zero, Vector2.one);
            return button;
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void Anchor(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
