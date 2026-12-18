using UnityEngine;

namespace TekkyuAR
{
    /// <summary>
    /// Little stars that burst out of a wall where the ball strikes it, as in the 2013 TekkyuAR.
    /// The star picture is drawn here, so the app needs no image file. The particles live in the
    /// cube's space, so they stay on the wall while the box moves.
    /// </summary>
    public sealed class ImpactStars : MonoBehaviour
    {
        const int TextureSize = 64;
        const int MinStars = 5;
        const int MaxStars = 12;
        const float FullSpeed = 0.35f; // m/s into the wall: the biggest burst

        static readonly Color[] Colours =
        {
            new Color(1f, 0.95f, 0.45f), new Color(1f, 0.8f, 0.3f), new Color(1f, 1f, 0.85f), new Color(0.6f, 0.95f, 1f),
        };

        static Texture2D starTexture;

        ParticleSystem stars;

        public static ImpactStars Create(Transform cube, Material material)
        {
            var go = new GameObject("Impact Stars");
            go.transform.SetParent(cube, false);
            var result = go.AddComponent<ImpactStars>();
            result.stars = go.AddComponent<ParticleSystem>();
            result.stars.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = result.stars.main;
            main.playOnAwake = false;
            main.loop = true; // keeps simulating the stars of every burst
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 200;
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            var emission = result.stars.emission;
            emission.enabled = false; // only bursts from Burst()
            var shape = result.stars.shape;
            shape.enabled = false;

            var size = result.stars.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.6f), new Keyframe(0.2f, 1f), new Keyframe(1f, 0f)));
            var drag = result.stars.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 4f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (material != null)
            {
                var instance = new Material(material);
                instance.SetTexture("_BaseMap", StarTexture());
                instance.mainTexture = StarTexture();
                renderer.sharedMaterial = instance;
            }
            result.stars.Play();
            return result;
        }

        /// <summary>A burst at a point of the cube (metres, in its space), flying out of the wall along the normal.</summary>
        public void Burst(Vector3 point, Vector3 normal, float speedIntoWall)
        {
            var strength = Mathf.Clamp01(speedIntoWall / FullSpeed);
            var count = Mathf.RoundToInt(Mathf.Lerp(MinStars, MaxStars, strength));
            normal = normal.sqrMagnitude > 1e-6f ? normal.normalized : Vector3.up;
            for (var i = 0; i < count; i++)
            {
                // Out of the wall and sideways along it, like sparks
                var direction = (normal * Random.Range(0.3f, 1f) + Random.insideUnitSphere).normalized;
                if (Vector3.Dot(direction, normal) < 0f) direction = Vector3.Reflect(direction, normal);
                var emit = new ParticleSystem.EmitParams
                {
                    position = point + normal * 0.002f,
                    velocity = direction * Random.Range(0.08f, 0.2f) * Mathf.Lerp(0.6f, 1.3f, strength),
                    startSize = Random.Range(0.005f, 0.01f),
                    startLifetime = Random.Range(0.35f, 0.6f),
                    startColor = Colours[Random.Range(0, Colours.Length)],
                    rotation = Random.Range(0f, 360f),
                    angularVelocity = Random.Range(-360f, 360f),
                };
                stars.Emit(emit, 1);
            }
        }

        /// <summary>A white five-pointed star with a soft glow, on black (the material adds it to the view).</summary>
        static Texture2D StarTexture()
        {
            if (starTexture != null) return starTexture;
            var pixels = new Color[TextureSize * TextureSize];
            var centre = (TextureSize - 1) * 0.5f;
            for (var y = 0; y < TextureSize; y++)
            for (var x = 0; x < TextureSize; x++)
            {
                var dx = (x - centre) / centre;
                var dy = (y - centre) / centre;
                var r = Mathf.Sqrt(dx * dx + dy * dy);
                var angle = Mathf.Atan2(dx, dy); // 0 at the top point
                // Radius of the star outline at this angle: 1 at the points, 0.42 between them
                var sector = Mathf.Repeat(angle, 2f * Mathf.PI / 5f) / (2f * Mathf.PI / 5f);
                var edge = Mathf.Lerp(1f, 0.42f, 1f - Mathf.Abs(sector * 2f - 1f));
                var star = Mathf.Clamp01((edge * 0.9f - r) * 12f);
                var glow = Mathf.Clamp01(1f - r) * 0.35f;
                var value = Mathf.Clamp01(star + glow * glow);
                pixels[y * TextureSize + x] = new Color(value, value, value, value);
            }
            starTexture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, true)
            {
                name = "Tekkyu Star",
                wrapMode = TextureWrapMode.Clamp,
            };
            starTexture.SetPixels(pixels);
            starTexture.Apply(true, true);
            return starTexture;
        }
    }
}
