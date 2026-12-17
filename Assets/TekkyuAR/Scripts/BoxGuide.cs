using UnityEngine;

namespace TekkyuAR
{
    /// <summary>
    /// A wire box: twelve thin edges and a dot on each corner. Calibration lays it over the real box with
    /// the maze hidden, so the corners can be seen, and marks the corner to touch next. While learning,
    /// a small one beside the panel turns the way the real box should be turned.
    /// </summary>
    public sealed class BoxGuide : MonoBehaviour
    {
        const float EdgeWidth = 0.0015f;   // metres
        const float CornerSize = 0.007f;
        const float TargetSize = 0.014f;
        const float PulsePerSecond = 3f;
        static readonly Color EdgeColor = new Color(0.6f, 0.95f, 1f, 1f);
        static readonly Color CornerColor = new Color(1f, 1f, 1f, 1f);
        static readonly Color DoneColor = new Color(0.3f, 1f, 0.4f, 1f);
        static readonly Color TargetColor = new Color(1f, 0.6f, 0.15f, 1f);

        readonly Transform[] edges = new Transform[12];
        readonly Transform[] corners = new Transform[8];
        readonly Renderer[] cornerRenderers = new Renderer[8];
        Material edgeMaterial, cornerMaterial, doneMaterial, targetMaterial;
        Vector3 size;

        public static BoxGuide Create(string name, Transform parent, Material template)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var guide = go.AddComponent<BoxGuide>();
            guide.edgeMaterial = Tinted(template, EdgeColor);
            guide.cornerMaterial = Tinted(template, CornerColor);
            guide.doneMaterial = Tinted(template, DoneColor);
            guide.targetMaterial = Tinted(template, TargetColor);
            for (var i = 0; i < 12; i++) guide.edges[i] = Part(PrimitiveType.Cube, go.transform, guide.edgeMaterial).transform;
            for (var i = 0; i < 8; i++)
            {
                var corner = Part(PrimitiveType.Sphere, go.transform, guide.cornerMaterial);
                guide.corners[i] = corner.transform;
                guide.cornerRenderers[i] = corner.GetComponent<Renderer>();
            }
            return guide;
        }

        /// <summary>Corner i sits at (±x, ±y, ±z) by bits 0, 1 and 2 of i, as in BoxModel.BoxCorners.</summary>
        public static Vector3 Corner(Vector3 size, int i)
        {
            var h = size * 0.5f;
            return new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
        }

        public void SetSize(Vector3 boxSize)
        {
            if (boxSize == size) return;
            size = boxSize;
            var e = 0;
            for (var i = 0; i < 8; i++)
            {
                corners[i].localPosition = Corner(size, i);
                for (var axis = 0; axis < 3; axis++)
                {
                    var bit = 1 << axis;
                    if ((i & bit) != 0) continue; // each edge once: from the corner with that bit clear
                    var a = Corner(size, i);
                    var b = Corner(size, i | bit);
                    var edge = edges[e++];
                    edge.localPosition = (a + b) * 0.5f;
                    var scale = Vector3.one * EdgeWidth;
                    scale[axis] = (b - a).magnitude + EdgeWidth;
                    edge.localScale = scale;
                }
            }
        }

        /// <summary>Colours the corners: done ones green, the next one orange and pulsing, the rest white.</summary>
        public void MarkCorners(System.Func<int, bool> isDone, int target, float holdProgress)
        {
            var pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * PulsePerSecond * Mathf.PI * 2f);
            for (var i = 0; i < 8; i++)
            {
                var done = isDone(i);
                var isTarget = i == target;
                cornerRenderers[i].sharedMaterial = done ? doneMaterial : isTarget ? targetMaterial : cornerMaterial;
                // The held corner grows as the finger holds still, so the player sees the touch coming
                var grow = isTarget ? pulse + holdProgress : 1f;
                corners[i].localScale = Vector3.one * (isTarget ? TargetSize * grow : CornerSize);
            }
        }

        public void ClearCorners() => MarkCorners(_ => false, -1, 0f);

        static GameObject Part(PrimitiveType type, Transform parent, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        static Material Tinted(Material template, Color color)
        {
            var material = new Material(template);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            if (material.HasProperty("_Color")) material.SetColor("_Color", color);
            if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", color * 0.6f);
            return material;
        }
    }
}
