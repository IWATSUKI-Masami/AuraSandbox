using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TekkyuAR
{
    /// <summary>
    /// A button that acts when it is pressed, not when it is released. A hand ray shakes while
    /// the fingers pinch, so the release often lands off the button and a normal click is lost.
    /// </summary>
    public sealed class PressButton : Button
    {
        public override void OnPointerDown(PointerEventData eventData)
        {
            base.OnPointerDown(eventData);
            if (eventData.button != PointerEventData.InputButton.Left || !IsActive() || !IsInteractable()) return;
            onClick.Invoke();
        }

        // The press already acted
        public override void OnPointerClick(PointerEventData eventData) { }
    }
}
