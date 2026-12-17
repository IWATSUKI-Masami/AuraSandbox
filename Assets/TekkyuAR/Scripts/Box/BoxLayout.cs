using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TekkyuAR.Box
{
    /// <summary>
    /// A fixed way of sticking markers on a known box: printed panels cut to the faces and glued flush with
    /// their edges, so every box made this way has the same model and needs no learning.
    /// Box frame: x along the length, y up (the opening is on top), z from the front face to the back one.
    /// </summary>
    public sealed class BoxLayout
    {
        public struct Placed
        {
            public int id;
            public Vector2 at;    // marker centre on its face: along Right and Up from the face centre (metres)
            public float length;  // side of the black square (metres)
        }

        /// <summary>A printed panel: a rectangle on one face (the whole face, or a strip of it).</summary>
        public struct Panel
        {
            public string name;
            public string note;    // printed on the panel: which edge goes where
            public Vector3 normal; // outward normal of its face
            public Vector3 up;     // the panel's up as printed
            public Vector2 center; // panel centre on the face, along Right and Up
            public Vector2 size;   // panel width (along Right) and height (along Up)
            public Placed[] markers;

            /// <summary>The panel's right as it is looked at from outside the box.</summary>
            public Vector3 Right => Vector3.Cross(up, -normal);
        }

        public string name;
        public Vector3 size;
        public Panel[] panels;

        public IEnumerable<int> Ids => panels.SelectMany(p => p.markers).Select(m => m.id);

        public BoxModel ToModel()
        {
            var model = new BoxModel { size = size, markerLength = panels[0].markers[0].length };
            foreach (var panel in panels)
            {
                var face = panel.normal * Mathf.Abs(Vector3.Dot(panel.normal, size)) * 0.5f;
                foreach (var m in panel.markers)
                    model.markers.Add(new BoxModel.Marker
                    {
                        id = m.id,
                        position = face + panel.Right * m.at.x + panel.up * m.at.y,
                        rotation = Quaternion.LookRotation(-panel.normal, panel.up),
                        length = m.length,
                    });
            }
            return model;
        }

        // A flat box tissue (226 × 116 × 52 mm); the top panel covers its opening
        const float L = 0.226f, H = 0.052f, D = 0.116f;
        const float SideMarker = 0.040f;   // the 52 mm sides leave 6 mm of white above and below
        const float LargeMarker = 0.070f;  // top (covering the opening) and bottom
        const float LargeSpread = 0.055f;
        const float Spread = 0.07f;        // markers this far either side of the middle of the long faces

        public static readonly BoxLayout Tissue = new BoxLayout
        {
            name = "Tissue box 226x116x52",
            size = new Vector3(L, H, D),
            panels = new[]
            {
                Side("FRONT", "one long side (your choice). ^ = top", Vector3.back, new[] { 30, 31, 32 }),
                Side("BACK", "the other long side. ^ = top", Vector3.forward, new[] { 33, 34, 35 }),
                End("LEFT", "short side on the left when FRONT faces you. ^ = top", Vector3.left, 36),
                End("RIGHT", "short side on the right when FRONT faces you. ^ = top", Vector3.right, 37),
                Face("TOP", "top, over the opening. ^ = BACK edge", Vector3.up, 38, 39),
                Face("BOTTOM", "bottom. ^ = BACK edge", Vector3.down, 40, 41),
            },
        };

        static Panel Side(string name, string note, Vector3 normal, int[] ids) => new Panel
        {
            name = name, note = note, normal = normal, up = Vector3.up, center = Vector2.zero, size = new Vector2(L, H),
            markers = new[]
            {
                new Placed { id = ids[0], at = new Vector2(-Spread, 0f), length = SideMarker },
                new Placed { id = ids[1], at = Vector2.zero, length = SideMarker },
                new Placed { id = ids[2], at = new Vector2(Spread, 0f), length = SideMarker },
            },
        };

        static Panel End(string name, string note, Vector3 normal, int id) => new Panel
        {
            name = name, note = note, normal = normal, up = Vector3.up, center = Vector2.zero, size = new Vector2(D, H),
            markers = new[] { new Placed { id = id, at = Vector2.zero, length = SideMarker } },
        };

        /// <summary>A large face (top or bottom), its up toward the back edge.</summary>
        static Panel Face(string name, string note, Vector3 normal, int left, int right) => new Panel
        {
            name = name, note = note, normal = normal, up = Vector3.forward, center = Vector2.zero, size = new Vector2(L, D),
            markers = new[]
            {
                new Placed { id = left, at = new Vector2(-LargeSpread, 0f), length = LargeMarker },
                new Placed { id = right, at = new Vector2(LargeSpread, 0f), length = LargeMarker },
            },
        };
    }
}
