using System.Collections.Generic;
using UnityEngine;

namespace TekkyuAR
{
    /// <summary>A side of a flat top centred on the box: Front is -z, Back +z, Left -x, Right +x.</summary>
    public enum Side { Front, Back, Left, Right }

    /// <summary>
    /// Builds what stands on the box twice: once to be seen, under the cube, and once to roll on, in
    /// the physics copy. Both parents are in the same units (centimetres), so one call makes both.
    /// </summary>
    public sealed class Diorama
    {
        readonly Transform visual;
        readonly Transform physics;
        readonly PhysicsMaterial surface;
        readonly int layer;

        public Diorama(Transform visual, Transform physics, PhysicsMaterial surface, int layer)
        {
            this.visual = visual;
            this.physics = physics;
            this.surface = surface;
            this.layer = layer;
        }

        /// <summary>A solid block to roll on, seen with a material (none: only felt) and, optionally, bright edges.</summary>
        public void Block(string name, Vector3 center, Vector3 size, Material material, Material edges = null,
            float edgeThickness = 0.15f)
        {
            Collider(name, center, Quaternion.identity, size);
            if (material != null) Shape(PrimitiveType.Cube, name, center, Quaternion.identity, size, material);
            if (edges == null) return;
            foreach (var (c, s) in MazeCube.BoxEdges(center, size, edgeThickness))
                Shape(PrimitiveType.Cube, name + " Edge", c, Quaternion.identity, s, edges);
        }

        /// <summary>
        /// A straight ramp whose top runs from a low point to a high point (the middle of each end), a
        /// slab of the given width; its low end sinks a little into the floor so the ball rolls on smoothly.
        /// </summary>
        public void Ramp(string name, Vector3 low, Vector3 high, float width, Material material, float thickness = 0.5f,
            float lipRise = 0f, float lipRun = 0f, bool outerOnly = false)
        {
            var (center, rotation, size) = RampSlab(low, high, width, thickness);
            Collider(name, center, rotation, size);
            Shape(PrimitiveType.Cube, name, center, rotation, size, material);
            if (lipRise <= 0f || lipRun <= 0f) return;
            // A lip sloping up along each side, so a slow ball rolls back from the edge. The outer side
            // is on the left going up: the ramps climb with the tier they lead to on their right
            var direction = (high - low).normalized;
            var side = Vector3.Cross(Vector3.up, direction).normalized;
            var normal = Vector3.Cross(direction, side);
            for (var s = -1; s <= (outerOnly ? -1 : 1); s += 2)
            {
                var outward = side * s;
                var edge = outward * (width * 0.5f - lipRun);
                Lip(name + " Lip", low + edge, high + edge, outward, normal, lipRise, lipRun, material);
            }
        }

        /// <summary>
        /// A strip sloping up outwards: its top face starts on the floor along a to b and rises by
        /// rise over run towards outward. It goes on under the floor on the inner side.
        /// </summary>
        public void Lip(string name, Vector3 a, Vector3 b, Vector3 outward, Vector3 up, float rise, float run,
            Material material, Material edges = null)
        {
            var (center, rotation, size) = LipSlab(a, b, outward, up, rise, run);
            Collider(name, center, rotation, size);
            Shape(PrimitiveType.Cube, name, center, rotation, size, material);
            if (edges == null) return;
            // The crest, drawn brighter, so the edge reads on see-through glasses
            var crest = (a + b) * 0.5f + outward * run + up * rise;
            Shape(PrimitiveType.Cube, name + " Crest", crest, rotation, new Vector3(size.x, 0.12f, 0.12f), edges);
        }

        public static (Vector3 center, Quaternion rotation, Vector3 size) LipSlab(Vector3 a, Vector3 b, Vector3 outward,
            Vector3 up, float rise, float run)
        {
            const float Thickness = 0.4f;
            const float Sink = 0.6f; // units on beyond the inner edge, under the floor
            var across = outward * run + up * rise;
            var acrossDirection = across.normalized;
            var along = b - a;
            var normal = Vector3.Cross(acrossDirection, along.normalized);
            if (Vector3.Dot(normal, up) < 0f) normal = -normal;
            var top = (a + b) * 0.5f + acrossDirection * ((across.magnitude - Sink) * 0.5f);
            return (top - normal * (Thickness * 0.5f), Quaternion.LookRotation(acrossDirection, normal),
                new Vector3(along.magnitude, Thickness, across.magnitude + Sink));
        }

        /// <summary>A low wall round the edge of a flat top (its floor height and size), so a slow ball stops there.</summary>
        /// A gap (a side, and from and to along it: x on the front and back, z on the left and right)
        /// leaves the way open where the ball comes up onto the top from a ramp.
        public void Rim(string name, float floor, Vector2 size, float rise, float run, Material material,
            Material edges = null, params (Side side, float from, float to)[] gaps)
        {
            var hx = size.x * 0.5f;
            var hz = size.y * 0.5f;
            foreach (Side side in System.Enum.GetValues(typeof(Side)))
            {
                var alongX = side == Side.Front || side == Side.Back;
                var half = (alongX ? size.x : size.y) * 0.5f;
                var sideGaps = new List<(float, float)>();
                foreach (var g in gaps) if (g.side == side) sideGaps.Add((g.from, g.to));
                var outward = side == Side.Front ? Vector3.back : side == Side.Back ? Vector3.forward
                    : side == Side.Left ? Vector3.left : Vector3.right;
                // The inner foot of the lip, run in from the edge
                var foot = alongX ? (hz - run) : (hx - run);
                foreach (var (a, b) in Segments(-half, half, sideGaps))
                {
                    var from = alongX ? new Vector3(a, floor, 0f) : new Vector3(0f, floor, a);
                    var to = alongX ? new Vector3(b, floor, 0f) : new Vector3(0f, floor, b);
                    var shift = outward * foot;
                    Lip(name, from + shift, to + shift, outward, Vector3.up, rise, run, material, edges);
                }
            }
        }

        /// <summary>What is left of a span once the gaps are taken out (pieces shorter than a millimetre are dropped).</summary>
        public static List<(float from, float to)> Segments(float min, float max, IEnumerable<(float from, float to)> gaps)
        {
            var pieces = new List<(float, float)> { (min, max) };
            foreach (var (g0, g1) in gaps)
            {
                var next = new List<(float, float)>();
                foreach (var (a, b) in pieces)
                {
                    if (g1 <= a || g0 >= b) { next.Add((a, b)); continue; }
                    if (g0 > a) next.Add((a, g0));
                    if (g1 < b) next.Add((g1, b));
                }
                pieces = next;
            }
            pieces.RemoveAll(p => p.Item2 - p.Item1 < 0.1f);
            return pieces;
        }

        /// <summary>The slab of a ramp: its top face holds both points; the low end goes on under the floor.</summary>
        public static (Vector3 center, Quaternion rotation, Vector3 size) RampSlab(Vector3 low, Vector3 high, float width,
            float thickness)
        {
            const float Sink = 0.8f; // units beyond the low end, under the floor
            var along = high - low;
            var direction = along.normalized;
            var side = Vector3.Cross(Vector3.up, direction).normalized;
            var normal = Vector3.Cross(direction, side);
            var length = along.magnitude + Sink;
            var center = (low - direction * Sink + high) * 0.5f - normal * (thickness * 0.5f);
            return (center, Quaternion.LookRotation(direction, normal), new Vector3(width, thickness, length));
        }

        /// <summary>Only seen: a flat disc on a floor point (a checkpoint), returned to be lit later.</summary>
        public Renderer Disc(string name, Vector3 floorPoint, float diameter, Material material)
        {
            var center = floorPoint + Vector3.up * 0.06f;
            return Shape(PrimitiveType.Cylinder, name, center, Quaternion.identity, new Vector3(diameter, 0.05f, diameter), material);
        }

        /// <summary>Only seen: a ball (the goal).</summary>
        public Transform Sphere(string name, Vector3 center, float diameter, Material material) =>
            Shape(PrimitiveType.Sphere, name, center, Quaternion.identity, Vector3.one * diameter, material).transform;

        /// <summary>Only seen: the 12 edges of a box (a frame around the goal).</summary>
        public void Frame(string name, Vector3 center, Vector3 size, float thickness, Material material)
        {
            foreach (var (c, s) in MazeCube.BoxEdges(center, size, thickness))
                Shape(PrimitiveType.Cube, name, c, Quaternion.identity, s, material);
        }

        void Collider(string name, Vector3 center, Quaternion rotation, Vector3 size)
        {
            var go = new GameObject(name + " Collider") { layer = layer };
            go.transform.SetParent(physics, false);
            go.transform.SetLocalPositionAndRotation(center, rotation);
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            box.sharedMaterial = surface;
        }

        Renderer Shape(PrimitiveType type, string name, Vector3 center, Quaternion rotation, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            // Removed at once: the grab interactable must only see the cube's own collider
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(visual, false);
            go.transform.SetLocalPositionAndRotation(center, rotation);
            go.transform.localScale = size;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }
    }
}
