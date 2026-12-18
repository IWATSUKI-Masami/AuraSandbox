using UnityEngine;

namespace TekkyuAR
{
    /// <summary>
    /// The sounds of the heavy steel ball: a low rumble while it rolls, louder and higher the faster it
    /// goes, and a knock when it strikes a wall. The clips are sound effects from 効果音ラボ
    /// (soundeffect-lab.info) in Resources/Sounds; their terms forbid publishing the files, so they are
    /// not in the repository. Without them the ball rolls silently and knocks with a made-up click.
    /// </summary>
    public sealed class BallSounds : MonoBehaviour
    {
        const string RollClipPath = "Sounds/TekkyuRoll";
        const string HitClipPath = "Sounds/TekkyuImpact";
        const float FullRollSpeed = 0.12f; // m/s: the rumble at full volume
        const float SilentSpeed = 0.006f;  // m/s: slower than this, a heavy ball makes no sound
        const float MaxRollVolume = 0.8f;
        const float RollFade = 10f;        // 1/s
        const float FullHitSpeed = 0.15f;  // m/s into the wall: the knock at full volume
        const float MinHitVolume = 0.15f;

        static AudioClip rollClip;
        static AudioClip hitClip;

        AudioSource roll;
        AudioSource hit;
        float rollVolume;

        /// <summary>Adds the two sources to the visible ball, so the sound comes from where the ball is seen.</summary>
        public static BallSounds Create(GameObject visualBall)
        {
            var sounds = visualBall.AddComponent<BallSounds>();
            sounds.roll = AddSource(visualBall);
            sounds.roll.clip = rollClip = rollClip != null ? rollClip : Resources.Load<AudioClip>(RollClipPath);
            sounds.roll.loop = true;
            sounds.roll.volume = 0f;
            sounds.hit = AddSource(visualBall);
            hitClip = hitClip != null ? hitClip : Resources.Load<AudioClip>(HitClipPath) ?? SynthesizedKnock();
            if (sounds.roll.clip == null) Debug.LogWarning($"[TekkyuAR] No rolling sound: Resources/{RollClipPath} is missing");
            return sounds;
        }

        /// <summary>Called every frame with the ball's speed in m/s and whether it rests on something.</summary>
        public void Roll(float speed, bool touching)
        {
            if (roll.clip == null) return;
            var wanted = touching && speed > SilentSpeed ? MaxRollVolume * Mathf.Clamp01(speed / FullRollSpeed) : 0f;
            rollVolume = Mathf.Lerp(rollVolume, wanted, 1f - Mathf.Exp(-RollFade * Time.deltaTime));
            roll.volume = rollVolume;
            // A heavy ball rumbles low; it rises a little with speed
            roll.pitch = Mathf.Lerp(0.6f, 0.9f, Mathf.Clamp01(speed / (FullRollSpeed * 1.5f)));
            if (rollVolume > 0.01f && !roll.isPlaying)
            {
                roll.time = Random.Range(0f, roll.clip.length); // not the same bump every start
                roll.Play();
            }
            else if (rollVolume <= 0.005f && roll.isPlaying) roll.Stop();
        }

        public void Knock(float speedIntoWall)
        {
            var volume = Mathf.Lerp(MinHitVolume, 1f, Mathf.Clamp01(speedIntoWall / FullHitSpeed));
            hit.pitch = Random.Range(0.75f, 0.88f); // a ton of steel: lower than the clip
            hit.PlayOneShot(hitClip, volume);
        }

        static AudioSource AddSource(GameObject host)
        {
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.minDistance = 0.3f;
            source.dopplerLevel = 0f;
            return source;
        }

        /// <summary>A low, short knock, made here, for a build without the sound files.</summary>
        static AudioClip SynthesizedKnock()
        {
            const int sampleRate = 44100;
            var data = new float[(int)(sampleRate * 0.15f)];
            for (var i = 0; i < data.Length; i++)
            {
                var t = (float)i / sampleRate;
                data[i] = Mathf.Exp(-t * 35f) * (0.6f * Mathf.Sin(2f * Mathf.PI * 420f * t) + 0.4f * Mathf.Sin(2f * Mathf.PI * 1130f * t));
            }
            var clip = AudioClip.Create("Tekkyu Knock", data.Length, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
