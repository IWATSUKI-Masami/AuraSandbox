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
    /// </summary>
    public sealed class TekkyuHud : MonoBehaviour
    {
        const float PixelsToMetres = 0.0004f;
        const float Width = 640f;
        const float Height = 250f;
        public const float HalfHeightMetres = Height * PixelsToMetres * 0.5f;
        const float FollowSpeed = 6f; // 1/s
        static readonly Color Background = new Color(0.1f, 0.2f, 0.3f, 0.35f);
        static readonly Color ButtonColor = new Color(0.25f, 0.55f, 0.85f, 0.75f);
        static readonly Color TextColor = new Color(1f, 1f, 1f, 1f);
        static readonly Color AccentColor = new Color(1f, 0.85f, 0.35f, 1f);

        Text timeText;
        Text bestText;
        Text statusText;
        Text[] buttonLabels;
        Transform target;
        Transform head;
        float heightAboveTarget;
        bool hasPlaced;
        int shownHundredths = -1;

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
            var background = CreateRect("Background", rect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            background.gameObject.AddComponent<Image>().color = Background;

            hud.timeText = CreateText(font, rect, "Time", 64, TextAnchor.MiddleLeft, TextColor,
                new Vector2(0f, 0.6f), new Vector2(0.55f, 1f));
            hud.bestText = CreateText(font, rect, "Best", 30, TextAnchor.MiddleRight, AccentColor,
                new Vector2(0.55f, 0.6f), new Vector2(1f, 1f));
            hud.statusText = CreateText(font, rect, "Status", 28, TextAnchor.MiddleLeft, TextColor,
                new Vector2(0f, 0.36f), new Vector2(1f, 0.6f));

            hud.buttonLabels = new Text[buttons.Length];
            for (var i = 0; i < buttons.Length; i++)
            {
                var x0 = (float)i / buttons.Length;
                var x1 = (float)(i + 1) / buttons.Length;
                hud.buttonLabels[i] = CreateButton(font, rect, buttons[i].label, buttons[i].action,
                    new Vector2(x0, 0f), new Vector2(x1, 0.34f));
            }
            return hud;
        }

        /// <summary>The panel floats this far above the target and stays upright, facing the head.</summary>
        public void Follow(Transform target, float heightAboveTarget)
        {
            this.target = target;
            this.heightAboveTarget = heightAboveTarget;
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
        public void SetBest(float? seconds) => bestText.text = seconds.HasValue ? $"BEST {FormatTime(seconds.Value)}" : "BEST --:--.--";
        public void SetStatus(string text) => statusText.text = text;
        public void SetButtonLabel(int index, string text) => buttonLabels[index].text = text;

        public static string FormatTime(float seconds)
        {
            var clamped = Mathf.Max(0f, seconds);
            var minutes = (int)(clamped / 60f);
            return $"{minutes:00}:{clamped - minutes * 60f:00.00}";
        }

        void LateUpdate()
        {
            if (target == null || head == null) return;
            var goal = target.position + Vector3.up * heightAboveTarget;
            var t = hasPlaced ? 1f - Mathf.Exp(-FollowSpeed * Time.deltaTime) : 1f;
            transform.position = Vector3.Lerp(transform.position, goal, t);
            hasPlaced = true;

            var away = transform.position - head.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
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
            image.color = ButtonColor;
            var button = rect.gameObject.AddComponent<PressButton>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            var text = CreateText(font, rect, "Label", 30, TextAnchor.MiddleCenter, TextColor, Vector2.zero, Vector2.one);
            text.text = label;
            return text;
        }
    }
}
