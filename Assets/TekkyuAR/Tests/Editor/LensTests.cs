using System.Collections.Generic;
using NUnit.Framework;
using TekkyuAR.Box;
using UnityEngine;

namespace TekkyuAR.Tests
{
    public sealed class LensTests
    {
        const int W = 1280, H = 720;
        static readonly Vector3 FacingCamera = Vector3.back;

        /// <summary>Corners of a board seen square on, centred at (u, v) pixels, about 400 px wide.</summary>
        static List<Vector2> Board(float u, float v, float scale = 1f)
        {
            var corners = new List<Vector2>();
            for (var y = 0; y < 4; y++)
            for (var x = 0; x < 6; x++)
                corners.Add(new Vector2(u + (x - 2.5f) * 70f * scale, v + (y - 1.5f) * 70f * scale));
            return corners;
        }

        static Vector3 Turned(float sideways, float upDown) =>
            Quaternion.Euler(-upDown, sideways, 0f) * FacingCamera;

        [Test]
        public void GuessPutsTheCentreInTheMiddle()
        {
            var lens = CameraIntrinsics.Guess(W, H, 0.75);
            Assert.AreEqual(960.0, lens.fx, 1e-9);
            Assert.AreEqual(640.0, lens.cx, 1e-9);
            Assert.AreEqual(360.0, lens.cy, 1e-9);
            Assert.IsTrue(lens.IsPlausible(out var why), why);
            Assert.IsTrue(lens.Fits(W, H));
            Assert.IsFalse(lens.Fits(1920, 1080));
        }

        [TestCase(2.0, "error")]
        [TestCase(0.3, "focal")]
        public void ImplausibleMeasurementIsRefused(double rmsOrFocal, string reason)
        {
            var lens = CameraIntrinsics.Guess(W, H, 0.75);
            if (reason == "error") lens.rms = rmsOrFocal;
            else { lens.fx = rmsOrFocal * W; lens.fy = lens.fx; }
            Assert.IsFalse(lens.IsPlausible(out var why));
            StringAssert.Contains(reason, why);
        }

        [Test]
        public void OffCentreImageCentreIsRefused()
        {
            var lens = CameraIntrinsics.Guess(W, H, 0.75);
            lens.cx = W * 0.8;
            Assert.IsFalse(lens.IsPlausible(out _));
        }

        [Test]
        public void SameViewIsKeptOnce()
        {
            var picker = new LensViewPicker(W, H);
            Assert.IsTrue(picker.Offer(Board(640, 360), FacingCamera, 0.4f, 0f));
            Assert.IsFalse(picker.Offer(Board(645, 362), FacingCamera, 0.41f, 1f), "barely moved");
            Assert.IsTrue(picker.Offer(Board(645, 362), Turned(25f, 0f), 0.41f, 2f), "tilted");
            Assert.AreEqual(2, picker.Count);
        }

        [Test]
        public void ViewsTooCloseInTimeOrWithFewCornersAreSkipped()
        {
            var picker = new LensViewPicker(W, H);
            Assert.IsTrue(picker.Offer(Board(640, 360), FacingCamera, 0.4f, 0f));
            Assert.IsFalse(picker.Offer(Board(300, 200), FacingCamera, 0.4f, 0.1f), "too soon");
            Assert.IsFalse(picker.Offer(Board(300, 200).GetRange(0, LensViewPicker.MinCorners - 1), FacingCamera, 0.4f, 1f), "too few corners");
        }

        [Test]
        public void TiltsAreSortedByWhereTheSheetFaces()
        {
            var picker = new LensViewPicker(W, H);
            picker.Offer(Board(640, 360), Turned(-30f, 0f), 0.4f, 0f);
            StringAssert.Contains("Sheet to the", picker.Hint());
            Assert.AreEqual(1, picker.Tilts);
            picker.Offer(Board(640, 360), Turned(30f, 0f), 0.4f, 1f);
            picker.Offer(Board(640, 360), Turned(0f, 30f), 0.4f, 2f);
            Assert.AreEqual(3, picker.Tilts);
            picker.Offer(Board(640, 360), Turned(0f, 10f), 0.4f, 3f);
            Assert.AreEqual(3, picker.Tilts, "10° is not a tilt");
        }

        [Test]
        public void HintAsksForTheMissingPartsThenTilts()
        {
            var picker = new LensViewPicker(W, H);
            Assert.AreEqual("Hold the whole sheet 30-50 cm away", picker.Hint());
            picker.Offer(Board(640, 360, 0.5f), FacingCamera, 0.6f, 0f); // middle only
            Assert.AreEqual("Sheet to the top left of the view", picker.Hint());
            picker.Offer(Board(640, 360, 2.6f), FacingCamera, 0.2f, 1f); // fills the image
            Assert.AreEqual(9, picker.CoveredParts);
            Assert.AreEqual("Turn the sheet to face left", picker.Hint());
        }

        [Test]
        public void EnoughNeedsViewsPartsAndTilts()
        {
            var picker = new LensViewPicker(W, H);
            var t = 0f;
            picker.Offer(Board(640, 360, 2.6f), FacingCamera, 0.2f, t += 1f);
            foreach (var (s, u) in new[] { (-30f, 0f), (30f, 0f), (0f, 30f), (0f, -30f) }) picker.Offer(Board(640, 360), Turned(s, u), 0.4f, t += 1f);
            Assert.IsFalse(picker.IsEnough, "5 views");
            for (var i = 0; picker.Count < LensViewPicker.EnoughViews; i++)
                Assert.IsTrue(picker.Offer(Board(100 + 160 * (i % 8), 360), FacingCamera, i < 8 ? 0.4f : 0.6f, t += 1f));
            Assert.IsTrue(picker.IsEnough);
        }

        [Test]
        public void ManyViewsAreEnoughEvenWithoutEveryTilt()
        {
            var picker = new LensViewPicker(W, H);
            var t = 0f;
            for (var i = 0; i < LensViewPicker.MaxViews; i++)
                Assert.IsTrue(picker.Offer(Board(640, 360), FacingCamera, 0.3f * Mathf.Pow(1.25f, i), t += 1f));
            Assert.IsTrue(picker.IsEnough);
        }
    }
}
