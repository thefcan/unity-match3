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

        // ---- Pre-level boosters (Coins.cs) -------------------------------------------
        private static readonly PreLevelBooster[] BoosterSlots =
            { PreLevelBooster.ExtraMoves, PreLevelBooster.StripedWrapped, PreLevelBooster.ColorBomb };
        private readonly Image[] _boosterTiles = new Image[3];
        private readonly Image[] _boosterRings = new Image[3];
        private readonly TMP_Text[] _boosterLabels = new TMP_Text[3];
        private readonly Image[] _boosterCoins = new Image[3];
        private readonly System.Collections.Generic.HashSet<PreLevelBooster> _selected =
            new System.Collections.Generic.HashSet<PreLevelBooster>();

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

            _selected.Clear();
            RefreshBoosters();

            int stars = ProgressService.Current.StarsFor(level);
            for (int i = 0; i < _stars.Length; i++)
                _stars[i].color = i < stars ? UiTheme.Gold : UiTheme.StarDim;

            UiTween.OpenPanel(this, _root, _card.transform);
        }

        private void Hide() => UiTween.ClosePanel(this, _root);

        private void OnClose()
        {
            AudioManager.Play(Sfx.Button);
            _selected.Clear(); // nothing is charged for a level never started
            Hide();
        }

        private void OnPlay()
        {
            System.Action play = _onPlay;
            _onPlay = null;
            // Hand the picks to the board build; stock is only taken there, and only
            // for the boosters that actually land (GameManager.ApplyPreLevelBoosters).
            GameSession.PreLevelBoosters.Clear();
            foreach (PreLevelBooster kind in BoosterSlots)
                if (_selected.Contains(kind))
                    GameSession.PreLevelBoosters.Add(kind);
            _selected.Clear();
            Hide();
            play?.Invoke(); // StartLevel plays its own button sound and fades the scene
        }

        // ---- Pre-level booster row ---------------------------------------------------------

        /// <summary>
        /// One tap does the obvious thing: a picked booster is unpicked; one in stock
        /// is picked; an empty one is BOUGHT with coins and picked in the same tap
        /// (the price is on the tile, so the tap is the confirmation); and a tile the
        /// balance can't cover just shakes its head.
        /// </summary>
        private void OnBoosterTapped(int index)
        {
            PreLevelBooster kind = BoosterSlots[index];
            if (kind == PreLevelBooster.ExtraMoves && Prefs.RelaxedOn)
                return; // unlimited moves already — the tile is shown disabled

            if (_selected.Remove(kind))
            {
                AudioManager.Play(Sfx.Button);
            }
            else if (MetaService.PreLevelBoosterCount(kind) > 0 || MetaService.TryBuyPreLevelBooster(kind))
            {
                _selected.Add(kind);
                AudioManager.Play(Sfx.Button);
                Haptics.Light();
                if (!Prefs.ReducedMotionOn)
                    StartCoroutine(UiTween.ScalePop(_boosterTiles[index].transform, 0.22f));
            }
            else
            {
                AudioManager.Play(Sfx.Button, 0.5f);
                if (!Prefs.ReducedMotionOn)
                    StartCoroutine(Shake(_boosterTiles[index].transform));
            }
            RefreshBoosters();
        }

        private void RefreshBoosters()
        {
            for (int i = 0; i < BoosterSlots.Length; i++)
            {
                if (_boosterTiles[i] == null)
                    continue;
                PreLevelBooster kind = BoosterSlots[i];
                bool disabled = kind == PreLevelBooster.ExtraMoves && Prefs.RelaxedOn;
                bool picked = _selected.Contains(kind);
                int count = MetaService.PreLevelBoosterCount(kind);

                Color tile = picked ? UiTheme.Cta : UiTheme.ThemeSlot;
                tile.a = disabled ? 0.35f : 1f;
                _boosterTiles[i].color = tile;
                _boosterRings[i].enabled = picked;

                // In stock: "x2" (a picked one shows what will be left after PLAY is
                // still the same stock — it is only taken when it lands). Empty: the price.
                bool showPrice = count <= 0 && !picked;
                _boosterCoins[i].gameObject.SetActive(showPrice && !disabled);
                _boosterLabels[i].text = disabled ? "RELAXED"
                    : showPrice ? CoinRules.PriceOf(kind).ToString()
                    : picked ? "ON" : $"x{count}";
                _boosterLabels[i].color = showPrice && !CoinShop.CanAfford(MetaService.Current, CoinRules.PriceOf(kind))
                    ? new Color(1f, 0.55f, 0.55f)
                    : Color.white;
            }
        }

        private static System.Collections.IEnumerator Shake(Transform target)
        {
            Vector3 home = target.localPosition;
            for (float t = 0f; t < 0.3f; t += Time.unscaledDeltaTime)
            {
                target.localPosition = home + new Vector3(Mathf.Sin(t * 60f) * 10f * (1f - t / 0.3f), 0f, 0f);
                yield return null;
            }
            target.localPosition = home;
        }

        // ---- Construction ---------------------------------------------------------------

        private void Build()
        {
            _root = CreateRect("Overlay", transform, Vector2.zero, Vector2.one, Vector2.zero);
            _root.AddComponent<Image>().color = OverlayColor;
            var dismiss = _root.AddComponent<Button>(); // tap the dim to go back
            dismiss.transition = Selectable.Transition.None;
            dismiss.onClick.AddListener(OnClose);

            GameObject cardGo = CreateRect("Card", _root.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(860f, 1240f));
            _card = cardGo.AddComponent<Image>(); // its raycast keeps taps on the card from closing it
            UiTheme.ApplySprite(_card, UiTheme.Round, UiTheme.ThemeCard);
            Transform content = cardGo.transform;

            _title = CreateText("Title", content, new Vector2(0f, 510f), 76f, FontStyles.Bold);

            // The balance sits on the card where it is spent.
            UiWidgets.CoinPill(content, new Vector2(0.5f, 0.5f), new Vector2(300f, 545f));
            UiTheme.ApplyFont(_title, UiTheme.TitleFont);

            GameObject tagGo = CreateRect("Difficulty", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(300f, 60f));
            tagGo.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, 420f);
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
                starGo.GetComponent<RectTransform>().anchoredPosition = new Vector2((i - 1) * 96f, 315f);
                _stars[i] = starGo.AddComponent<Image>();
                _stars[i].sprite = UiTheme.StarSprite;
                _stars[i].raycastTarget = false;
            }

            TMP_Text goalsTitle = CreateText("GoalsTitle", content, new Vector2(0f, 210f), 30f, FontStyles.Bold);
            UiTheme.ApplyFont(goalsTitle, UiTheme.BodyFont);
            goalsTitle.color = UiTheme.Gold;
            goalsTitle.characterSpacing = 8f;
            goalsTitle.text = "GOALS";

            for (int i = 0; i < MaxGoalLines; i++)
            {
                // Icon in a 60px column at the left, text after it: the pair spans the
                // same 680px the bulleted line used to.
                float y = 140f - i * 66f;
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

            _moves = CreateText("Moves", content, new Vector2(0f, -130f), 34f, FontStyles.Bold);
            UiTheme.ApplyFont(_moves, UiTheme.BodyFont);
            _moves.color = UiTheme.TextDim;
            _moves.characterSpacing = 4f;

            GameObject playGo = CreateRect("PlayButton", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(560f, 120f));
            playGo.GetComponent<RectTransform>().anchoredPosition = new Vector2(0f, -440f);

            BuildBoosterRow(content);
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

            UiWidgets.ClosePill(content, new Vector2(0f, -560f), OnClose);
        }

        private void BuildBoosterRow(Transform content)
        {
            for (int i = 0; i < BoosterSlots.Length; i++)
            {
                int index = i;
                GameObject tileGo = CreateRect($"PreBoost{i}", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                                               new Vector2(170f, 150f));
                tileGo.GetComponent<RectTransform>().anchoredPosition = new Vector2((i - 1) * 200f, -270f);
                _boosterTiles[i] = tileGo.AddComponent<Image>();
                UiTheme.ApplySprite(_boosterTiles[i], UiTheme.Round, UiTheme.ThemeSlot);
                var button = tileGo.AddComponent<Button>();
                tileGo.AddComponent<PressableButton>();
                button.targetGraphic = _boosterTiles[i];
                button.onClick.AddListener(() => OnBoosterTapped(index));

                GameObject ringGo = CreateRect("Ring", tileGo.transform, Vector2.zero, Vector2.one, Vector2.zero);
                _boosterRings[i] = ringGo.AddComponent<Image>();
                UiTheme.ApplySprite(_boosterRings[i], UiTheme.RoundOutline, UiTheme.Gold);
                _boosterRings[i].raycastTarget = false;

                BuildBoosterIcon(BoosterSlots[i], tileGo.transform);

                _boosterLabels[i] = CreateText("Label", tileGo.transform, new Vector2(10f, -48f), 30f, FontStyles.Bold);
                UiTheme.ApplyFont(_boosterLabels[i], UiTheme.ButtonFont);
                _boosterLabels[i].rectTransform.sizeDelta = new Vector2(130f, 40f);

                GameObject coinGo = CreateRect("Coin", tileGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                                               new Vector2(32f, 32f));
                coinGo.GetComponent<RectTransform>().anchoredPosition = new Vector2(-42f, -48f);
                _boosterCoins[i] = coinGo.AddComponent<Image>();
                UiTheme.ApplySprite(_boosterCoins[i], UiTheme.CoinSprite, UiTheme.Gold);
                _boosterCoins[i].raycastTarget = false;
            }
        }

        /// <summary>The tile art: "+3" for moves, the planted candies for the others.</summary>
        private static void BuildBoosterIcon(PreLevelBooster kind, Transform tile)
        {
            if (kind == PreLevelBooster.ExtraMoves)
            {
                TMP_Text plus = CreateText("Icon", tile, new Vector2(0f, 18f), 56f, FontStyles.Bold);
                UiTheme.ApplyFont(plus, UiTheme.TitleFont);
                plus.color = UiTheme.Gold;
                plus.text = $"+{CoinRules.ExtraMovesAmount}";
                plus.rectTransform.sizeDelta = new Vector2(150f, 80f);
                return;
            }

            var library = Resources.Load<CandySpriteLibrary>("CandySpriteLibrary");
            if (kind == PreLevelBooster.StripedWrapped)
            {
                AddCandy(tile, library != null ? library.For(0, TileKind.StripedH) : null, new Vector2(-20f, 26f), 64f);
                AddCandy(tile, library != null ? library.For(2, TileKind.Wrapped) : null, new Vector2(22f, 10f), 64f);
            }
            else
            {
                AddCandy(tile, library != null ? library.For(0, TileKind.ColorBomb) : null, new Vector2(0f, 18f), 76f);
            }
        }

        private static void AddCandy(Transform tile, Sprite sprite, Vector2 position, float size)
        {
            GameObject go = CreateRect("Icon", tile, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(size, size));
            go.GetComponent<RectTransform>().anchoredPosition = position;
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            if (sprite == null)
                UiTheme.ApplySprite(image, UiTheme.StarSprite, UiTheme.Gold);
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
