using System.Collections.Generic;
using NUnit.Framework;
using TekkyuAR.Box;
using UnityEngine;

namespace TekkyuAR.Tests
{
    public sealed class BoxMathTests
    {
        const float Tolerance = 1e-3f;

        static void AssertNear(Vector3 expected, Vector3 actual, float tolerance = Tolerance) =>
            Assert.Less((expected - actual).magnitude, tolerance, $"expected {expected:F4}, got {actual:F4}");

        static void AssertNear(Quaternion expected, Quaternion actual, float degrees = 0.1f) =>
            Assert.Less(Quaternion.Angle(expected, actual), degrees, $"expected {expected.eulerAngles:F2}, got {actual.eulerAngles:F2}");

        [Test]
        public void Rodrigues_TurnsAboutTheAxis()
        {
            var r = PoseMath.Rodrigues(new[] { 0.0, 0.0, System.Math.PI / 2 });

            Assert.AreEqual(0.0, r[0, 0], 1e-9);
            Assert.AreEqual(-1.0, r[0, 1], 1e-9);
            Assert.AreEqual(1.0, r[1, 0], 1e-9);
        }

        [Test]
        public void FromOpenCv_MarkerFacingTheCamera_LooksAway()
        {
            // OpenCV: a marker 0.5 m in front, unrotated, its z (out of the marker) towards the camera... flipped by solvePnP's identity:
            // with rvec = 0 the marker frame equals the camera frame, so its outward z points away from the camera.
            var pose = PoseMath.FromOpenCv(new[] { 0.0, 0.0, 0.0 }, new[] { 0.1, 0.2, 0.5 });

            AssertNear(new Vector3(0.1f, -0.2f, 0.5f), pose.position);
            // Marker y (up) is camera -y in OpenCV, i.e. camera up in Unity... the frames line up with z flipped
            AssertNear(Vector3.down, pose.rotation * Vector3.up);
            AssertNear(Vector3.back, pose.rotation * Vector3.forward);
        }

        [Test]
        public void FromOpenCv_IsAProperRotationForAnyRvec()
        {
            var pose = PoseMath.FromOpenCv(new[] { 0.3, -1.2, 2.0 }, new[] { 0.0, 0.0, 1.0 });
            var m = Matrix4x4.Rotate(pose.rotation);

            Assert.AreEqual(1f, m.determinant, 1e-4f);
        }

        [Test]
        public void FromOpenCv_MapsObjectPointsLikeOpenCv()
        {
            var rvec = new[] { 0.4, 0.9, -0.3 };
            var tvec = new[] { 0.05, -0.1, 0.6 };
            var objectUnity = new Vector3(0.02f, -0.03f, 0.04f);

            // OpenCV: p_cam = R · p_obj + t, with p_obj in OpenCV's object frame
            var r = PoseMath.Rodrigues(rvec);
            var o = PoseMath.ToOpenCvObject(objectUnity);
            var cam = new Vector3(
                (float)(r[0, 0] * o.x + r[0, 1] * o.y + r[0, 2] * o.z + tvec[0]),
                (float)(r[1, 0] * o.x + r[1, 1] * o.y + r[1, 2] * o.z + tvec[1]),
                (float)(r[2, 0] * o.x + r[2, 1] * o.y + r[2, 2] * o.z + tvec[2]));

            var pose = PoseMath.FromOpenCv(rvec, tvec);

            AssertNear(PoseMath.FromOpenCvCamera(cam), PoseMath.Apply(pose, objectUnity));
        }

        [Test]
        public void Inverse_UndoesMultiply()
        {
            var a = new Pose(new Vector3(1, 2, 3), Quaternion.Euler(10, 50, -20));
            var b = new Pose(new Vector3(-0.5f, 0.2f, 4), Quaternion.Euler(-30, 5, 70));

            var back = PoseMath.Multiply(PoseMath.Inverse(a), PoseMath.Multiply(a, b));

            AssertNear(b.position, back.position);
            AssertNear(b.rotation, back.rotation);
        }

        [Test]
        public void SimilarityFit_RecoversScaleRotationAndTranslation()
        {
            var truth = new Pose(new Vector3(0.03f, -0.02f, 0.05f), Quaternion.Euler(8, -15, 3));
            const float scale = 1.07f;
            var src = new List<Vector3> { new(0.1f, 0.2f, 0.4f), new(-0.1f, 0.05f, 0.5f), new(0.05f, -0.1f, 0.35f), new(0f, 0f, 0.6f), new(0.12f, 0.1f, 0.3f) };
            var dst = src.ConvertAll(p => truth.position + truth.rotation * (p * scale));

            var fit = SimilarityFit.Fit(src, dst);

            Assert.AreEqual(scale, fit.scale, 1e-3f);
            AssertNear(truth.position, fit.pose.position);
            AssertNear(truth.rotation, fit.pose.rotation);
            Assert.Less(fit.rmsError, 1e-4f);
        }

        [Test]
        public void SimilarityFit_WithoutScale_KeepsUnitScale()
        {
            var truth = new Pose(new Vector3(0f, 0.1f, 0f), Quaternion.Euler(0, 90, 0));
            var src = new List<Vector3> { new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), new(1, 1, 1) };
            var dst = src.ConvertAll(p => PoseMath.Apply(truth, p));

            var fit = SimilarityFit.Fit(src, dst, withScale: false);

            Assert.AreEqual(1f, fit.scale);
            AssertNear(truth.rotation, fit.pose.rotation);
        }

        [Test]
        public void PoseHistory_InterpolatesBetweenSamples()
        {
            var history = new PoseHistory(8);
            history.Add(1f, new Pose(Vector3.zero, Quaternion.identity));
            history.Add(2f, new Pose(new Vector3(2, 0, 0), Quaternion.Euler(0, 90, 0)));

            Assert.IsTrue(history.TrySample(1.5f, out var mid));
            AssertNear(new Vector3(1, 0, 0), mid.position);
            AssertNear(Quaternion.Euler(0, 45, 0), mid.rotation);
            Assert.IsTrue(history.TrySample(5f, out var late));
            AssertNear(new Vector3(2, 0, 0), late.position);
            Assert.IsTrue(history.TrySample(0f, out var early));
            AssertNear(Vector3.zero, early.position);
        }

        [Test]
        public void PoseHistory_WrapsAround()
        {
            var history = new PoseHistory(4);
            for (var i = 0; i < 10; i++) history.Add(i, new Pose(new Vector3(i, 0, 0), Quaternion.identity));

            Assert.IsTrue(history.TrySample(8.25f, out var pose));
            AssertNear(new Vector3(8.25f, 0, 0), pose.position);
            Assert.IsTrue(history.TrySample(1f, out var oldest));
            AssertNear(new Vector3(6, 0, 0), oldest.position);
        }
    }
}
