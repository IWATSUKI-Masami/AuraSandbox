using UnityEngine;
using UnityEngine.UI;

namespace AuraSandbox.Rehere
{
    /// <summary>
    /// "● Rec" on the panel: records the screen with Android's MediaProjection (Assets/Plugins/Android/RehereScreenRecorder.java).
    /// On AURA the recording contains the passthrough camera image and the scene, like the system screen recorder.
    /// Each recording asks for consent in a system dialog; the file goes to Movies/Rehere.
    /// </summary>
    public class RehereAuraRecorder : MonoBehaviour
    {
        const string RecorderClass = "com.iwatsuki.rehere.RehereScreenRecorder";
        const float PollSeconds = 0.25f;

        [SerializeField] Text label;

        string state = "idle";
        float nextPoll;

        public void Toggle()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var recorder = new AndroidJavaClass(RecorderClass);
            recorder.CallStatic("toggle", activity);
            Debug.Log($"[Rehere] button Rec ({state})");
#else
            Debug.Log("[Rehere] screen recording works only on the device");
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        void Update()
        {
            if (Time.unscaledTime < nextPoll) return;
            nextPoll = Time.unscaledTime + PollSeconds;
            using var recorder = new AndroidJavaClass(RecorderClass);
            var current = recorder.CallStatic<string>("getState");
            if (current == state) return;

            if (current == "idle")
                Debug.Log($"[Rehere] recording {recorder.CallStatic<string>("getLastMessage")}");
            else
                Debug.Log($"[Rehere] recording state: {current}");
            state = current;
            SetLabel(current == "recording" ? "■ Stop" : current == "requesting" ? "…" : "● Rec");
        }
#endif

        void SetLabel(string text)
        {
            if (label != null) label.text = text;
        }
    }
}
