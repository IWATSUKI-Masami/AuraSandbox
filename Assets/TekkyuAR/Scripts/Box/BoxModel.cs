using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TekkyuAR.Box
{
    /// <summary>
    /// A real box with ArUco markers stuck on its faces: its size, and where each marker is on it.
    /// The box frame is centred in the box with its axes along the edges. Learned once by
    /// <see cref="BoxModelBuilder"/> and kept on the device.
    /// </summary>
    [Serializable]
    public sealed class BoxModel
    {
        [Serializable]
        public struct Marker
        {
            public int id;
            public Vector3 position;    // centre, in the box frame (metres)
            public Quaternion rotation; // marker frame in the box frame (x right, y up, z into the face)
            public float length;        // side of this marker's black square; 0: the model's markerLength
        }

        public Vector3 size;          // metres, along the box axes
        public float markerLength;    // side of the black square, metres
        public List<Marker> markers = new List<Marker>();

        public bool TryGetMarker(int id, out Pose pose) => TryGetMarker(id, out pose, out _);

        public bool TryGetMarker(int id, out Pose pose, out float length)
        {
            foreach (var m in markers)
                if (m.id == id) { pose = new Pose(m.position, m.rotation); length = LengthOf(m); return true; }
            pose = default;
            length = markerLength;
            return false;
        }

        public float LengthOf(Marker m) => m.length > 0f ? m.length : markerLength;

        /// <summary>The four corners of a marker in the box frame, in ArUco's order (top-left, top-right, bottom-right, bottom-left).</summary>
        public Vector3[] CornersInBox(Pose markerInBox, float length) =>
            MarkerCorners(length).Select(c => PoseMath.Apply(markerInBox, c)).ToArray();

        /// <summary>The corners of a marker of the given side in its own frame, in ArUco's order.</summary>
        public static Vector3[] MarkerCorners(float length)
        {
            var h = length * 0.5f;
            return new[] { new Vector3(-h, h, 0f), new Vector3(h, h, 0f), new Vector3(h, -h, 0f), new Vector3(-h, -h, 0f) };
        }

        /// <summary>The eight corners of the box, in the box frame.</summary>
        public Vector3[] BoxCorners()
        {
            var h = size * 0.5f;
            var corners = new Vector3[8];
            for (var i = 0; i < 8; i++)
                corners[i] = new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
            return corners;
        }

        public string ToJson() => JsonUtility.ToJson(this);
        public static BoxModel FromJson(string json) => JsonUtility.FromJson<BoxModel>(json);
    }
}
