using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace TekkyuAR
{
    /// <summary>
    /// The time display and buttons, a small world-space panel that floats above the cube and
    /// turns to the head. The hand rays press its buttons through the XR UI input module.
    /// Text is light on a faint background: dark colours are invisible on see-through glasses.
    /// Every text is given in English and shown in the language chosen with the small button at
    /// the top right (<see cref="Loc"/>).
    /// </summary>
    public sealed class TekkyuHud : MonoBehaviour
    {
        const float PixelsToMetres = 0.0004f;
        const float Width = 720f; // wide enough for seven buttons of three Japanese characters
        const float Height = 250f;
        public const float HalfHeightMetres = Height * PixelsToMetres * 0.5f;
        const float FollowSpeed = 6f; // 1/s
        static readonly Color Background = new Color(0.1f, 0.2f, 0.3f, 0.35f);
        static readonly Color ButtonColor = new Color(0.25f, 0.55f, 0.85f, 0.75f);
        static readonly Color TextColor = new Color(1f, 1f, 1f, 1f);
        static readonly Color AccentColor = new Color(1f, 0.85f, 0.35f, 1f);
        static readonly Color HoverColor = new Color(0.45f, 0.75f, 1f, 0.9f);
        static readonly Color ActiveColor = new Color(1f, 0.6f, 0.15f, 0.95f);   // the mode now running
        static readonly Color PressedColor = new Color(1f, 1f, 1f, 1f);
        const float FlashSeconds = 0.35f;
        const float ButtonPadding = 4f; // px between a button's edge and its label

        Text timeText;
        Text bestText;
        Text statusText;
        Text[] buttonLabels;
        Image[] buttonImages;
        bool[] buttonActive;
        float[] flashUntil;
        Transform target;
        Transform head;
        float heightAboveTarget;
        bool hasPlaced;
        bool followHead;
        bool gliding;
        float headDistance;
        float headDrop;
        const float TagAlongAngle = 35f; // degrees off the view before the panel comes back
        int shownHundredths = -1;

        Font latinFont;
        Font japaneseFont; // a font of the system with the Japanese characters; null where there is none
        string statusSource = "";
        string[] labelSources;
        float? bestSeconds;
        Text languageLabel;
        Text[] allTexts;

        public static TekkyuHud Create(Font font, Camera head, (string label, UnityAction action)[] buttons)
        {
            var go = new GameObject("Tekkyu HUD", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = head;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            go.AddComponent<TrackedDeviceGraphicRaycaster>();
            var rect = (RectTransform)go.transform;
            rect.sizeDelta = new Vector2(Width, Height);
            rect.localScale = Vector3.one * PixelsToMetres;

            var hud = go.AddComponent<TekkyuHud>();
            hud.head = head.transform;
            hud.latinFont = font;
            hud.japaneseFont = FindJapaneseFont();
            var background = CreateRect("Background", rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            background.gameObject.AddComponent<Image>().color = Background;

            hud.timeText = CreateText(font, rect, "Time", 64, TextAnchor.MiddleLeft, TextColor,
                new Vector2(0f, 0.6f), new Vector2(0.55f, 1f));
            hud.bestText = CreateText(font, rect, "Best", 30, TextAnchor.MiddleRight, AccentColor,
                new Vector2(0.45f, 0.6f), new Vector2(0.8f, 1f));
            // The label names the language it switches to, so it is always in that language's script
            hud.languageLabel = CreateButton(font, rect, "", () => Loc.IsJapanese = !Loc.IsJapanese,
                new Vector2(0.8f, 0.64f), new Vector2(1f, 0.98f));
            hud.languageLabel.resizeTextMaxSize = 26;
            hud.statusText = CreateText(font, rect, "Status", 28, TextAnchor.MiddleLeft, TextColor,
                new Vector2(0f, 0.36f), new Vector2(1f, 0.6f));

            hud.buttonLabels = new Text[buttons.Length];
            hud.buttonImages = new Image[buttons.Length];
            hud.buttonActive = new bool[buttons.Length];
            hud.flashUntil = new float[buttons.Length];
            hud.labelSources = new string[buttons.Length];
            for (var i = 0; i < buttons.Length; i++)
            {
                var x0 = (float)i / buttons.Length;
                var x1 = (float)(i + 1) / buttons.Length;
                var index = i;
                var action = buttons[i].action;
                // Every press flashes its button, so the player sees it was taken
                hud.buttonLabels[i] = CreateButton(font, rect, buttons[i].label, () => { hud.Flash(index); action(); },
                    new Vector2(x0, 0f), new Vector2(x1, 0.34f));
                hud.buttonImages[i] = hud.buttonLabels[i].transform.parent.GetComponent<Image>();
                hud.labelSources[i] = buttons[i].label;
            }
            hud.allTexts = go.GetComponentsInChildren<Text>(true);
            Loc.Changed += hud.ShowLanguage;
            hud.ShowLanguage();
            return hud;
        }

        /// <summary>The panel floats this far above the target and stays upright, facing the head.</summary>
        public void Follow(Transform target, float heightAboveTarget)
        {
            this.target = target;
            this.heightAboveTarget = heightAboveTarget;
            followHead = false;
            hasPlaced = false;
        }

        /// <summary>
        /// The panel stays still in front of the eyes, a little below them, so the buttons do not move under
        /// the hand ray; it glides back only when the head turns well away from it.
        /// </summary>
        public void FollowHead(float distance, float drop)
        {
            target = null;
            headDistance = distance;
            headDrop = drop;
            followHead = true;
            hasPlaced = false;
        }

        /// <summary>Changes the text only when the shown value changes: every change rebuilds the text mesh.</summary>
        public void SetTime(float seconds)
        {
            var hundredths = Mathf.FloorToInt(Mathf.Max(0f, seconds) * 100f);
            if (hundredths == shownHundredths) return;
            shownHundredths = hundredths;
            timeText.text = FormatTime(seconds);
        }
        public void SetBest(float? seconds)
        {
            bestSeconds = seconds;
            bestText.text = $"{Loc.Text("BEST")} {(seconds.HasValue ? FormatTime(seconds.Value) : "--:--.--")}";
        }

        /// <summary>The message in English; it is shown in the chosen language.</summary>
        public void SetStatus(string text)
        {
            if (statusSource == text) return;
            statusSource = text;
            statusText.text = Loc.Text(text);
        }

        public void SetButtonLabel(int index, string text)
        {
            labelSources[index] = text;
            buttonLabels[index].text = Loc.Text(text);
        }

        /// <summary>Shows every text again in the language now chosen.</summary>
        void ShowLanguage()
        {
            var font = Loc.IsJapanese && japaneseFont != null ? japaneseFont : latinFont;
            foreach (var text in allTexts) text.font = font;
            statusText.text = Loc.Text(statusSource);
            for (var i = 0; i < labelSources.Length; i++) buttonLabels[i].text = Loc.Text(labelSources[i]);
            SetBest(bestSeconds);
            languageLabel.font = japaneseFont != null ? japaneseFont : latinFont;
            languageLabel.text = Loc.IsJapanese || japaneseFont != null ? Loc.OtherLanguageLabel : "JA";
        }

        void OnDestroy() => Loc.Changed -= ShowLanguage;

        static readonly string[] JapaneseFontNames =
        {
            "Noto Sans CJK JP", "Noto Sans JP", "Noto Sans CJK", "Yu Gothic UI", "Meiryo UI", "Meiryo", "MS Gothic",
        };

        /// <summary>
        /// The built-in font has no Japanese characters. AURA has Noto Sans CJK; the Editor on Windows
        /// has Yu Gothic or Meiryo. Null when the system has none of them.
        /// </summary>
        static Font FindJapaneseFont()
        {
            var installed = Font.GetOSInstalledFontNames();
            foreach (var wanted in JapaneseFontNames)
            foreach (var name in installed)
            {
                if (name.IndexOf(wanted, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                Debug.Log($"[TekkyuAR] Japanese font: {name}");
                return Font.CreateDynamicFontFromOSFont(name, 32);
            }
            Debug.LogWarning($"[TekkyuAR] No Japanese font among {installed.Length} system fonts: {string.Join(", ", installed)}");
            return null;
        }

        /// <summary>Lights a button while its mode runs (Learn while learning, Calib while calibrating).</summary>
        public void SetButtonActive(int index, bool active)
        {
            if (buttonActive[index] == active) return;
            buttonActive[index] = active;
            RefreshButton(index);
        }

        void Flash(int index)
        {
            flashUntil[index] = Time.unscaledTime + FlashSeconds;
            RefreshButton(index);
        }

        void RefreshButton(int index)
        {
            var flashing = Time.unscaledTime < flashUntil[index];
            var normal = flashing ? PressedColor : buttonActive[index] ? ActiveColor : ButtonColor;
            var button = buttonImages[index].GetComponent<PressButton>();
            var colors = button.colors;
            colors.normalColor = normal;
            colors.selectedColor = normal;
            colors.highlightedColor = flashing || buttonActive[index] ? normal : HoverColor;
            colors.pressedColor = PressedColor;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            // White under a dark label while flashing; light labels on the blue and orange buttons
            buttonLabels[index].color = flashing ? new Color(0.1f, 0.2f, 0.3f, 1f) : TextColor;
        }

        void Update()
        {
            if (flashUntil == null) return;
            for (var i = 0; i < flashUntil.Length; i++)
                if (flashUntil[i] > 0f && Time.unscaledTime >= flashUntil[i]) { flashUntil[i] = 0f; RefreshButton(i); }
        }

        public static string FormatTime(float seconds)
        {
            var clamped = Mathf.Max(0f, seconds);
            var minutes = (int)(clamped / 60f);
            return $"{minutes:00}:{clamped - minutes * 60f:00.00}";
        }

        void LateUpdate()
        {
            if (head == null) return;
            if (followHead) { StayInView(); return; }
            if (target == null) return;
            var goal = target.position + Vector3.up * heightAboveTarget;
            var t = hasPlaced ? 1f - Mathf.Exp(-FollowSpeed * Time.deltaTime) : 1f;
            transform.position = Vector3.Lerp(transform.position, goal, t);
            hasPlaced = true;

            var away = transform.position - head.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
        }

        void StayInView()
        {
            var forward = head.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-6f) return;
            forward.Normalize();
            var toPanel = transform.position - head.position;
            toPanel.y = 0f;
            var outOfView = !hasPlaced || Vector3.Angle(forward, toPanel) > TagAlongAngle
                || Mathf.Abs(toPanel.magnitude - headDistance) > 0.25f;
            if (outOfView) { gliding = true; hasPlaced = true; }
            if (!gliding) return;

            var goal = head.position + forward * headDistance + Vector3.down * headDrop;
            transform.position = Vector3.Lerp(transform.position, goal, 1f - Mathf.Exp(-FollowSpeed * Time.deltaTime));
            transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            if ((transform.position - goal).sqrMagnitude < 0.0001f) gliding = false;
        }

        static RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            return rect;
        }

        static Text CreateText(Font font, Transform parent, string name, int size, TextAnchor anchor, Color color, Vector2 anchorMin, Vector2 anchorMax)
        {
            var rect = CreateRect(name, parent, anchorMin, anchorMax, new Vector2(20f, 0f), new Vector2(-20f, 0f));
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.alignment = anchor;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        static Text CreateButton(Font font, Transform parent, string label, UnityAction action, Vector2 anchorMin, Vector2 anchorMax)
        {
            var rect = CreateRect($"{label} Button", parent, anchorMin, anchorMax, new Vector2(8f, 10f), new Vector2(-8f, -4f));
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white; // the button's tint colours give the real colour
            var button = rect.gameObject.AddComponent<PressButton>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = ButtonColor;
            colors.selectedColor = ButtonColor;
            colors.highlightedColor = HoverColor;
            colors.pressedColor = PressedColor;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.onClick.AddListener(action);
            var text = CreateText(font, rect, "Label", 30, TextAnchor.MiddleCenter, TextColor, Vector2.zero, Vector2.one);
            // A narrow button keeps its label inside it: the text shrinks to fit rather than running into the next
            text.rectTransform.offsetMin = new Vector2(ButtonPadding, 0f);
            text.rectTransform.offsetMax = new Vector2(-ButtonPadding, 0f);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 14;
            text.resizeTextMaxSize = 30;
            text.text = label;
            return text;
        }
    }
}
