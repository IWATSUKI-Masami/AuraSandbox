using System.Collections.Generic;
using UnityEngine;

namespace TekkyuAR.Box
{
    /// <summary>
    /// Picks the views of the printed board that a lens measurement needs: different from each other
    /// (place, distance, tilt), together covering the whole image, and tilted every way. Says what to do next.
    /// </summary>
    public sealed class LensViewPicker
    {
        public const int MinCorners = 10;      // of the board's 24
        public const int EnoughViews = 15;
        public const int MaxViews = 30;        // measure with what there is
        public const int GridSize = 3;         // the image in 3×3 parts, each to hold corners from some view
        public const float TiltDegrees = 20f;  // a view counts as tilted one way beyond this
        const float MinSecondsApart = 0.4f;
        const float NewPlace = 0.12f;          // of the image width
        const float NewDistance = 0.2f;        // log ratio: about 22 %
        const float NewTiltDegrees = 10f;

        readonly float width, height;
        readonly List<(Vector2 centre, float logDistance, Vector3 facing)> views = new List<(Vector2, float, Vector3)>();
        readonly bool[,] covered = new bool[GridSize, GridSize];
        readonly bool[] tilts = new bool[4]; // facing left, right, up, down
        float lastTime = float.NegativeInfinity;

        public LensViewPicker(int imageWidth, int imageHeight)
        {
            width = imageWidth;
            height = imageHeight;
        }

        public int Count => views.Count;
        public int CoveredParts { get { var n = 0; foreach (var c in covered) if (c) n++; return n; } }
        public int Tilts { get { var n = 0; foreach (var t in tilts) if (t) n++; return n; } }
        public bool IsEnough => Count >= MaxViews || Count >= EnoughViews && CoveredParts == GridSize * GridSize && Tilts == tilts.Length;

        /// <summary>
        /// Keeps the view if it adds something. corners: the board corners in the image (pixels, y down);
        /// facing: the board's normal toward the camera, in the camera frame (x right, y up, z ahead); distance in metres.
        /// </summary>
        public bool Offer(IReadOnlyList<Vector2> corners, Vector3 facing, float distance, float time)
        {
            if (corners.Count < MinCorners || distance <= 0f || time - lastTime < MinSecondsApart) return false;
            var centre = Vector2.zero;
            foreach (var c in corners) centre += c;
            centre /= corners.Count;
            centre = new Vector2(centre.x / width, centre.y / width); // both in image widths
            var logDistance = Mathf.Log(distance);
            facing = facing.normalized;
            foreach (var v in views)
            {
                var samePlace = (v.centre - centre).magnitude < NewPlace;
                var sameDistance = Mathf.Abs(v.logDistance - logDistance) < NewDistance;
                var sameTilt = Vector3.Angle(v.facing, facing) < NewTiltDegrees;
                if (samePlace && sameDistance && sameTilt) return false;
            }
            views.Add((centre, logDistance, facing));
            lastTime = time;
            foreach (var c in corners)
            {
                var gx = Mathf.Clamp((int)(c.x / width * GridSize), 0, GridSize - 1);
                var gy = Mathf.Clamp((int)(c.y / height * GridSize), 0, GridSize - 1);
                covered[gx, gy] = true;
            }
            // The normal points back at the camera (z < 0): toward the left means the sheet faces your left
            var sideways = Mathf.Atan2(facing.x, -facing.z) * Mathf.Rad2Deg;
            var upDown = Mathf.Atan2(facing.y, -facing.z) * Mathf.Rad2Deg;
            if (sideways < -TiltDegrees) tilts[0] = true;
            if (sideways > TiltDegrees) tilts[1] = true;
            if (upDown > TiltDegrees) tilts[2] = true;
            if (upDown < -TiltDegrees) tilts[3] = true;
            return true;
        }

        static readonly string[] Rows = { "top", "middle", "bottom" };
        static readonly string[] Columns = { "left", "centre", "right" };
        static readonly string[] TiltNames = { "face left", "face right", "face up", "face down" };

        /// <summary>What the player should do next.</summary>
        public string Hint()
        {
            if (Count == 0) return "Hold the whole sheet 30-50 cm away";
            for (var gy = 0; gy < GridSize; gy++)
            for (var gx = 0; gx < GridSize; gx++)
            {
                if (covered[gx, gy]) continue;
                var where = gy == 1 && gx == 1 ? "middle" : gy == 1 ? Columns[gx] : gx == 1 ? Rows[gy] : $"{Rows[gy]} {Columns[gx]}";
                return $"Sheet to the {where} of the view";
            }
            for (var i = 0; i < tilts.Length; i++)
                if (!tilts[i]) return $"Turn the sheet to {TiltNames[i]}";
            return "Nearer, farther, tilted";
        }
    }
}
