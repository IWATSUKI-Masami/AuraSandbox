using UnityEngine;

namespace TekkyuAR
{
    /// <summary>
    /// A metallic click when the physics ball hits a wall, played at the visible ball. The clip
    /// is synthesized, so the app has no audio assets.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ImpactSound : MonoBehaviour
    {
        const int SampleRate = 44100;
        const float ClipSeconds = 0.09f;
        const float MinSpeed = 0.04f;   // m/s at real scale: softer touches are silent
        const float FullSpeed = 0.6f;   // m/s at real scale: full volume
        const float MinInterval = 0.04f;

        static AudioClip clip;

        AudioSource source;
        float cellSize;
        float lastPlayTime;

        public void Init(AudioSource source, float cellSize)
        {
            this.source = source;
            this.cellSize = cellSize;
            source.clip = Clip();
        }

        void OnCollisionEnter(Collision collision)
        {
            if (source == null || Time.time - lastPlayTime < MinInterval) return;
            var speed = collision.relativeVelocity.magnitude * cellSize;
            if (speed < MinSpeed) return;
            lastPlayTime = Time.time;
            source.pitch = Random.Range(0.92f, 1.08f);
            source.PlayOneShot(source.clip, Mathf.Clamp01(speed / FullSpeed));
        }

        static AudioClip Clip()
        {
            if (clip != null) return clip;
            var count = (int)(SampleRate * ClipSeconds);
            var data = new float[count];
            for (var i = 0; i < count; i++)
            {
                var t = (float)i / SampleRate;
                var envelope = Mathf.Exp(-t * 60f);
                data[i] = envelope * (0.55f * Mathf.Sin(2f * Mathf.PI * 2350f * t)
                                    + 0.3f * Mathf.Sin(2f * Mathf.PI * 3910f * t)
                                    + 0.15f * Mathf.Sin(2f * Mathf.PI * 6120f * t));
            }
            clip = AudioClip.Create("Tekkyu Click", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
