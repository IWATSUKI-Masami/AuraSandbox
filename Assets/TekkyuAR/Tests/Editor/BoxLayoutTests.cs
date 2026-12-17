using System.Linq;
using NUnit.Framework;
using TekkyuAR.Box;
using UnityEngine;

namespace TekkyuAR.Tests
{
    public sealed class BoxLayoutTests
    {
        const float QuietZone = 0.004f; // white the detector needs around a black square

        static BoxModel Tissue => BoxLayout.Tissue.ToModel();

        [Test]
        public void Tissue_HasTwelveUniqueIdsOnSixFaces()
        {
            var ids = BoxLayout.Tissue.Ids.ToArray();
            Assert.AreEqual(12, ids.Length);
            Assert.AreEqual(ids.Length, ids.Distinct().Count());
            Assert.AreEqual(6, BoxLayout.Tissue.panels.Select(p => p.normal).Distinct().Count());
        }

        [Test]
        public void Tissue_MarkersFaceOutwardOnTheirFace()
        {
            var model = Tissue;
            foreach (var panel in BoxLayout.Tissue.panels)
            foreach (var placed in panel.markers)
            {
                Assert.IsTrue(model.TryGetMarker(placed.id, out var pose, out var length));
                Assert.AreEqual(placed.length, length, 1e-6f);
                var half = Mathf.Abs(Vector3.Dot(panel.normal, model.size)) * 0.5f;
                Assert.AreEqual(half, Vector3.Dot(pose.position, panel.normal), 1e-5f, $"ID {placed.id} off its face");
                Assert.Less(Vector3.Angle(pose.rotation * Vector3.back, panel.normal), 0.01f, $"ID {placed.id} faces inward");
            }
        }

        [Test]
        public void Tissue_MarkersFitTheirFaceWithAQuietZone()
        {
            var model = Tissue;
            foreach (var m in model.markers)
            foreach (var corner in model.CornersInBox(new Pose(m.position, m.rotation), model.LengthOf(m)))
            for (var k = 0; k < 3; k++)
                Assert.LessOrEqual(Mathf.Abs(corner[k]), model.size[k] * 0.5f + 1e-6f, $"ID {m.id} leaves the box");

            // Within a face, along both of its edges: the square plus the quiet zone fits
            foreach (var panel in BoxLayout.Tissue.panels)
            foreach (var placed in panel.markers)
            {
                var halfWidth = Mathf.Abs(Vector3.Dot(panel.Right, model.size)) * 0.5f;
                var halfHeight = Mathf.Abs(Vector3.Dot(panel.up, model.size)) * 0.5f;
                var reach = placed.length * 0.5f + QuietZone;
                Assert.LessOrEqual(Mathf.Abs(placed.at.x) + reach, halfWidth, $"ID {placed.id} too close to a side edge");
                Assert.LessOrEqual(Mathf.Abs(placed.at.y) + reach, halfHeight, $"ID {placed.id} too close to a top or bottom edge");
            }
        }

        [Test]
        public void Tissue_MarkersOnAFaceDoNotOverlap()
        {
            foreach (var panel in BoxLayout.Tissue.panels)
            for (var i = 0; i < panel.markers.Length; i++)
            for (var j = i + 1; j < panel.markers.Length; j++)
            {
                var a = panel.markers[i]; var b = panel.markers[j];
                var gap = Mathf.Abs(a.at.x - b.at.x) - (a.length + b.length) * 0.5f;
                Assert.GreaterOrEqual(gap, 2f * QuietZone, $"IDs {a.id} and {b.id} too close");
            }
        }

        [Test]
        public void CellTarget_GivesTwoLayersInATissueBoxAndKeepsSmallBoxes()
        {
            var tissue = BoxLayout.Tissue.size;
            Assert.AreEqual(new Vector3Int(8, 2, 4), TekkyuGame.BoxDimensions(tissue, TekkyuGame.CellTarget(tissue, 0.018f)));
            var card = new Vector3(0.094f, 0.061f, 0.028f);
            Assert.AreEqual(new Vector3Int(5, 3, 2), TekkyuGame.BoxDimensions(card, TekkyuGame.CellTarget(card, 0.018f)));
        }
    }
}
