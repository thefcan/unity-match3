using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Match3.UI
{
    /// <summary>
    /// Shared runtime widgets — the pieces every panel builds identically. They
    /// live here so a style decision is made ONCE: seven panels used to repeat
    /// the same dozen lines for their Close pill, and two of them had already
    /// drifted (a bigger, bolder, pink one).
    /// </summary>
    public static class UiWidgets
    {
        /// <summary>
        /// The coin balance: a slot pill with the coin and a live number. It keeps
        /// itself current through <see cref="Match3.Game.MetaService.CoinsChanged"/>
        /// (a tiny component unsubscribes on destroy), so no screen has to remember to
        /// refresh it after a purchase.
        /// </summary>
        public static RectTransform CoinPill(Transform parent, Vector2 anchor, Vector2 anchoredPosition)
        {
            var go = new GameObject("CoinPill", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.sizeDelta = new Vector2(210f, 72f);
            rect.anchoredPosition = anchoredPosition;
            var pill = go.GetComponent<Image>();
            UiTheme.ApplySprite(pill, UiTheme.Pill, UiTheme.Slot);
            pill.raycastTarget = false;

            var iconGo = new GameObject("Coin", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(go.transform, false);
            var iconRect = (RectTransform)iconGo.transform;
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.sizeDelta = new Vector2(54f, 54f);
            iconRect.anchoredPosition = new Vector2(40f, 0f);
            var icon = iconGo.GetComponent<Image>();
            UiTheme.ApplySprite(icon, UiTheme.CoinSprite, UiTheme.Gold);
            if (icon.sprite == null)
                UiTheme.ApplySprite(icon, UiTheme.CircleSprite, UiTheme.Gold);
            icon.raycastTarget = false;

            var text = new GameObject("Value", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.transform.SetParent(go.transform, false);
            var textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(76f, 0f);
            textRect.offsetMax = new Vector2(-18f, 0f);
            text.fontSize = 36f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.enableWordWrapping = false;
            text.raycastTarget = false;
            UiTheme.ApplyFont(text, UiTheme.ButtonFont);

            go.AddComponent<CoinPillBinding>().Bind(text);
            return rect;
        }

        /// <summary>The house dismiss button: a wide slot-coloured pill with a dim, unshouty label.</summary>
        public static Button ClosePill(Transform parent, Vector2 anchoredPosition, UnityAction onClick,
                                       string label = "Close")
        {
            var go = new GameObject("CloseButton", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(600f, 110f);
            rect.anchoredPosition = anchoredPosition;

            var image = go.GetComponent<Image>();
            UiTheme.ApplySprite(image, UiTheme.Pill, UiTheme.Slot);

            var button = go.GetComponent<Button>();
            go.AddComponent<PressableButton>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);

            var textGo = new GameObject("Label", typeof(RectTransform));
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.fontSize = 42f;
            text.fontStyle = FontStyles.Normal;
            text.alignment = TextAlignmentOptions.Center;
            text.color = UiTheme.TextDim;
            text.raycastTarget = false;
            text.text = label;
            UiTheme.ApplyFont(text, UiTheme.ButtonFont);
            var textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            return button;
        }
    }

    /// <summary>Keeps a coin pill's number in step with the balance.</summary>
    public sealed class CoinPillBinding : MonoBehaviour
    {
        private TMP_Text _text;

        public void Bind(TMP_Text text)
        {
            _text = text;
            Refresh();
        }

        private void OnEnable()
        {
            Match3.Game.MetaService.CoinsChanged += Refresh;
            Refresh();
        }

        private void OnDisable() => Match3.Game.MetaService.CoinsChanged -= Refresh;

        private void Refresh()
        {
            if (_text != null)
                _text.text = Match3.Game.MetaService.Coins.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
