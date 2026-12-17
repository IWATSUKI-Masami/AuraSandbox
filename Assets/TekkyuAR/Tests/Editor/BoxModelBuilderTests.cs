using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TekkyuAR.Box;
using UnityEngine;

namespace TekkyuAR.Tests
{
    public sealed class BoxModelBuilderTests
    {
        const float MarkerLength = 0.035f;
        static readonly Vector3 BoxSize = new Vector3(0.18f, 0.12f, 0.07f);

        /// <summary>A marker on each face, off-centre and turned, ids 0..5 on +x, -x, +y, -y, +z, -z.</summary>
        static Dictionary<int, Pose> TrueMarkers()
        {
            var h = BoxSize * 0.5f;
            var faces = new (Vector3 normal, Vector3 up, Vector3 offset)[]
            {
                (Vector3.right, Vector3.up, new Vector3(0, 0.01f, -0.02f)),
                (Vector3.left, Vector3.forward, new Vector3(0, -0.02f, 0.01f)),
                (Vector3.up, Vector3.right, new Vector3(0.03f, 0, 0.01f)),
                (Vector3.down, Vector3.forward, new Vector3(-0.04f, 0, 0)),
                (Vector3.forward, new Vector3(1, 1, 0).normalized, new Vector3(0.02f, -0.01f, 0)),
                (Vector3.back, Vector3.down, new Vector3(-0.01f, 0.02f, 0)),
            };
            var result = new Dictionary<int, Pose>();
            for (var i = 0; i < faces.Length; i++)
            {
                var (n, up, offset) = faces[i];
                result[i] = new Pose(Vector3.Scale(n, h) + offset, Quaternion.LookRotation(-n, up));
            }
            return result;
        }

        /// <summary>The markers a camera sees of a box in some pose: the ones facing it.</summary>
        static Dictionary<int, Pose> View(Dictionary<int, Pose> markersInBox, Pose boxInCamera)
        {
            var seen = new Dictionary<int, Pose>();
            foreach (var (id, m) in markersInBox)
            {
                var inCamera = PoseMath.Multiply(boxInCamera, m);
                var outward = -(inCamera.rotation * Vector3.forward);
                if (Vector3.Dot(outward, -inCamera.position.normalized) > 0.2f) seen[id] = inCamera;
            }
            return seen;
        }

        static IEnumerable<Pose> TurningBox()
        {
            // About ten seconds of a turning box at 30 frames per second
            for (var yaw = 0; yaw < 360; yaw += 10)
            for (var pitch = -80; pitch <= 80; pitch += 20)
                yield return new Pose(new Vector3(0.02f, -0.05f, 0.4f), Quaternion.Euler(pitch, yaw, 10));
        }

        [Test]
        public void TryBuild_LearnsTheSizeOfTheBox()
        {
            var builder = new BoxModelBuilder(MarkerLength);
            var truth = TrueMarkers();
            foreach (var pose in TurningBox()) builder.AddFrame(View(truth, pose));

            Assert.IsTrue(builder.TryBuild(out var model));

            // The box axes are found from the markers, so they may come in another order
            var learned = new[] { model.size.x, model.size.y, model.size.z }.OrderBy(v => v).ToArray();
            var expected = new[] { BoxSize.x, BoxSize.y, BoxSize.z }.OrderBy(v => v).ToArray();
            for (var i = 0; i < 3; i++) Assert.AreEqual(expected[i], learned[i], 1e-3f);
            Assert.AreEqual(6, model.markers.Count);
            Assert.AreEqual(BoxModelBuilder.FaceCount, builder.CoveredFaces());
        }

        [Test]
        public void TryBuild_PlacesMarkersWhereTheyAreOnTheBox()
        {
            var builder = new BoxModelBuilder(MarkerLength);
            var truth = TrueMarkers();
            foreach (var pose in TurningBox()) builder.AddFrame(View(truth, pose));
            Assert.IsTrue(builder.TryBuild(out var model));

            // Relative poses between markers match the real box, whatever frame the model chose
            Assert.IsTrue(model.TryGetMarker(0, out var m0));
            for (var id = 1; id < 6; id++)
            {
                Assert.IsTrue(model.TryGetMarker(id, out var m));
                var learned = PoseMath.Multiply(PoseMath.Inverse(m0), m);
                var real = PoseMath.Multiply(PoseMath.Inverse(truth[0]), truth[id]);
                Assert.Less((learned.position - real.position).magnitude, 1e-3f, $"marker {id}");
                Assert.Less(Quaternion.Angle(learned.rotation, real.rotation), 0.5f, $"marker {id}");
            }
        }

        [Test]
        public void TryBuild_ToleratesMarkersThatSometimesFlip()
        {
            var builder = new BoxModelBuilder(MarkerLength);
            var truth = TrueMarkers();
            var frame = 0;
            foreach (var pose in TurningBox())
            {
                var view = View(truth, pose);
                // Every third sighting of marker 2 comes out tilted 35° and 2 cm off, like a flipped IPPE pose
                if (view.TryGetValue(2, out var m) && frame++ % 3 == 0)
                    view[2] = new Pose(m.position + m.rotation * new Vector3(0f, 0.02f, 0f), m.rotation * Quaternion.Euler(35f, 0f, 0f));
                builder.AddFrame(view);
            }

            Assert.IsTrue(builder.TryBuild(out var model));
            var learned = new[] { model.size.x, model.size.y, model.size.z }.OrderBy(v => v).ToArray();
            var expected = new[] { BoxSize.x, BoxSize.y, BoxSize.z }.OrderBy(v => v).ToArray();
            for (var i = 0; i < 3; i++) Assert.AreEqual(expected[i], learned[i], 2e-3f);
        }

        [Test]
        public void TryBoxLikePair_PicksTheCandidatesThatFitABox()
        {
            var a = new Pose(new Vector3(0f, 0f, 0.4f), Quaternion.Euler(0, 180, 0));
            var bTrue = new Pose(new Vector3(0.05f, 0f, 0.4f), Quaternion.Euler(0, 180, 0)); // same face
            var bFlipped = new Pose(bTrue.position, bTrue.rotation * Quaternion.Euler(30, 0, 0));

            Assert.IsTrue(BoxModelBuilder.TryBoxLikePair(new[] { a }, new[] { bFlipped, bTrue }, out var relative));
            Assert.Less(Quaternion.Angle(relative.rotation, Quaternion.identity), 0.1f);
            Assert.IsFalse(BoxModelBuilder.TryBoxLikePair(new[] { a }, new[] { bFlipped }, out _));
        }

        [Test]
        public void Hint_AsksForTheBoxThenForTwoFaces()
        {
            var builder = new BoxModelBuilder(MarkerLength);
            var truth = TrueMarkers();

            builder.AddFrame(new Dictionary<int, Pose>());
            StringAssert.Contains("eye level", builder.Hint(0));
            builder.AddFrame(new Dictionary<int, Pose> { [0] = truth[0] });
            StringAssert.Contains("two faces", builder.Hint(0));
        }

        [Test]
        public void TryBuild_WaitsForEveryFace()
        {
            var builder = new BoxModelBuilder(MarkerLength);
            var truth = TrueMarkers();
            truth.Remove(3); // the bottom has no marker
            foreach (var pose in TurningBox()) builder.AddFrame(View(truth, pose));

            Assert.IsFalse(builder.TryBuild(out _));
            Assert.AreEqual(5, builder.CoveredFaces());
        }

        [Test]
        public void TryBuild_NeedsMarkersSeenTogether()
        {
            var builder = new BoxModelBuilder(MarkerLength);
            var truth = TrueMarkers();
            foreach (var (id, m) in truth) builder.AddFrame(new Dictionary<int, Pose> { [id] = m });

            Assert.IsFalse(builder.TryBuild(out _));
            Assert.AreEqual(6, builder.SeenMarkers.Count);
        }

        [Test]
        public void RobustAverage_IgnoresFlippedSamples()
        {
            var truth = new Pose(new Vector3(0.1f, 0f, 0f), Quaternion.Euler(0, 90, 0));
            var flipped = new Pose(new Vector3(0.1f, 0.03f, 0f), Quaternion.Euler(40, 90, 0));
            var samples = new List<Pose> { truth, truth, flipped, truth, flipped, truth };

            var average = BoxModelBuilder.RobustAverage(samples);

            Assert.Less((average.position - truth.position).magnitude, 1e-4f);
            Assert.Less(Quaternion.Angle(average.rotation, truth.rotation), 0.1f);
        }

        [Test]
        public void BoxModel_SurvivesJson()
        {
            var builder = new BoxModelBuilder(MarkerLength);
            foreach (var pose in TurningBox()) builder.AddFrame(View(TrueMarkers(), pose));
            Assert.IsTrue(builder.TryBuild(out var model));

            var copy = BoxModel.FromJson(model.ToJson());

            Assert.AreEqual(model.size, copy.size);
            Assert.AreEqual(model.markers.Count, copy.markers.Count);
            Assert.AreEqual(MarkerLength, copy.markerLength);
        }
    }
}
