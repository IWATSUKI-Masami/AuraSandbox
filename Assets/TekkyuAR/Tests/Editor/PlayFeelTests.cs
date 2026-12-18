using System.Linq;
using NUnit.Framework;
using TekkyuAR.Box;
using UnityEngine;

namespace TekkyuAR.Tests
{
    /// <summary>The ball's size, the simple maze, what counts as a hit, the wall outlines and the Japanese panel.</summary>
    public sealed class PlayFeelTests
    {
        [Test]
        public void TissueBox_GetsASimpleOneLayerMaze()
        {
            var tissue = BoxLayout.Tissue.size;
            var d = TekkyuGame.BoxDimensions(tissue, TekkyuGame.CellTarget(tissue, 0.038f));
            Assert.AreEqual(new Vector3Int(6, 1, 3), d);
            Assert.LessOrEqual(d.x * d.y * d.z, 20);
        }

        [Test]
        public void Ball_Is18MillimetresAcross_InBigCells()
        {
            var cell = new Vector3(0.0377f, 0.052f, 0.0387f);
            var diameter = MazeCube.BallRadiusCells(cell) * 2f * Mathf.Min(cell.x, cell.y, cell.z);
            Assert.AreEqual(0.018f, diameter, 1e-5f);
        }

        [Test]
        public void Ball_ShrinksOnlyWhenTheCellIsTooSmall()
        {
            Assert.AreEqual(0.4f, MazeCube.BallRadiusCells(Vector3.one * 0.015f), 1e-6f);
        }

        [TestCase(0.01f, 1f, false)]   // resting against a wall, trembling
        [TestCase(0.2f, 0.01f, false)] // the same wall again at once
        [TestCase(0.2f, 1f, true)]
        public void Hit_NeedsSpeedIntoTheWallAndTimeSinceTheLast(float speed, float since, bool expected)
        {
            Assert.AreEqual(expected, BallContacts.IsHit(speed, since));
        }

        [Test]
        public void Outline_FramesTheFourSidesOfAWall()
        {
            var edges = MazeCube.Outline(Vector3.zero, new Vector3(1f, 0.08f, 1f), 0.03f).ToArray();
            Assert.AreEqual(4, edges.Length);
            foreach (var (center, size) in edges)
            {
                Assert.AreEqual(0.11f, size.y, 1e-5f, "a little thicker than the wall, so it shows on both sides");
                Assert.AreEqual(0.485f, Mathf.Max(Mathf.Abs(center.x), Mathf.Abs(center.z)), 1e-5f);
            }
        }

        [TestCase("Tilt the box to roll the ball", "箱を傾けて玉を転がそう")]
        [TestCase("GOAL!  NEW BEST 00:12.34", "ゴール！ 新記録 00:12.34")]
        [TestCase("GOAL!  00:12.34", "ゴール！ 00:12.34")]
        [TestCase("LENS 3/15: Sheet to the top left of the view", "レンズ 3/15: ボードを視野の左上へ")]
        [TestCase("LENS 9/15: Turn the sheet to face up", "レンズ 9/15: ボードを上に向けて")]
        [TestCase("CALIB: touch the orange corner, hold (2/6)", "校正：オレンジの角に指先で触れて止める (2/6)")]
        [TestCase("Calibrated (0.8 cm)", "校正完了（0.8 cm）")]
        [TestCase("Reset", "戻す")]
        [TestCase("6x1x3", "6x1x3")]
        [TestCase("Something new", "Something new")]
        public void Japanese_CoversThePanelMessages(string english, string japanese)
        {
            Assert.AreEqual(japanese, Loc.ToJapanese(english));
        }
    }
}
