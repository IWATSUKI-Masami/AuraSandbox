using System;
using System.Collections.Generic;
using UnityEngine;

namespace TekkyuAR.Box
{
    /// <summary>
    /// The scale, rotation and translation that best map points onto other points (least squares,
    /// Horn's quaternion method). Used to find where the camera sits on the glasses: box corners seen
    /// by the camera against the same corners touched with a fingertip. The scale absorbs an error
    /// in the camera's assumed focal length.
    /// </summary>
    public static class SimilarityFit
    {
        public readonly struct Result
        {
            public readonly float scale;
            public readonly Pose pose; // dst ≈ pose.position + pose.rotation * (scale * src)
            public readonly float rmsError;

            public Result(float scale, Pose pose, float rmsError) { this.scale = scale; this.pose = pose; this.rmsError = rmsError; }

            public Vector3 Apply(Vector3 p) => pose.position + pose.rotation * (p * scale);
        }

        public static Result Fit(IReadOnlyList<Vector3> src, IReadOnlyList<Vector3> dst, bool withScale = true)
        {
            if (src.Count != dst.Count) throw new ArgumentException("The point lists differ in length.");
            if (src.Count < 3) throw new ArgumentException("At least three point pairs are needed.");

            var cs = Vector3.zero; var cd = Vector3.zero;
            for (var i = 0; i < src.Count; i++) { cs += src[i]; cd += dst[i]; }
            cs /= src.Count; cd /= src.Count;

            // Cross-covariance S = Σ a bᵀ of the centred points
            var s = new double[3, 3];
            double srcSq = 0;
            for (var i = 0; i < src.Count; i++)
            {
                var a = src[i] - cs; var b = dst[i] - cd;
                srcSq += a.sqrMagnitude;
                for (var r = 0; r < 3; r++)
                for (var c = 0; c < 3; c++)
                    s[r, c] += a[r] * b[c];
            }
            var n = new double[4, 4]
            {
                { s[0,0] + s[1,1] + s[2,2], s[1,2] - s[2,1],           s[2,0] - s[0,2],           s[0,1] - s[1,0] },
                { s[1,2] - s[2,1],           s[0,0] - s[1,1] - s[2,2], s[0,1] + s[1,0],           s[2,0] + s[0,2] },
                { s[2,0] - s[0,2],           s[0,1] + s[1,0],          -s[0,0] + s[1,1] - s[2,2], s[1,2] + s[2,1] },
                { s[0,1] - s[1,0],           s[2,0] + s[0,2],          s[1,2] + s[2,1],          -s[0,0] - s[1,1] + s[2,2] },
            };
            var q = LargestEigenvector(n); // (w, x, y, z) of the rotation src → dst (right-handed maths)
            // Horn's quaternion rotates column vectors in a right-handed sense; Unity's Quaternion uses the
            // same component meaning for the rotation matrix, so it maps over directly
            var rotation = new Quaternion((float)q[1], (float)q[2], (float)q[3], (float)q[0]);
            rotation = Normalize(rotation);

            var scale = 1f;
            if (withScale && srcSq > 1e-12)
            {
                double num = 0;
                for (var i = 0; i < src.Count; i++) num += Vector3.Dot(dst[i] - cd, rotation * (src[i] - cs));
                scale = (float)(num / srcSq);
            }
            var translation = cd - rotation * (cs * scale);
            var result = new Result(scale, new Pose(translation, rotation), 0f);

            double err = 0;
            for (var i = 0; i < src.Count; i++) err += (result.Apply(src[i]) - dst[i]).sqrMagnitude;
            return new Result(scale, result.pose, (float)Math.Sqrt(err / src.Count));
        }

        static Quaternion Normalize(Quaternion q)
        {
            var m = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            return new Quaternion(q.x / m, q.y / m, q.z / m, q.w / m);
        }

        /// <summary>Eigenvector of the largest eigenvalue of a symmetric 4×4 matrix (Jacobi rotations).</summary>
        static double[] LargestEigenvector(double[,] input)
        {
            var a = (double[,])input.Clone();
            var v = new double[4, 4];
            for (var i = 0; i < 4; i++) v[i, i] = 1;
            for (var sweep = 0; sweep < 50; sweep++)
            {
                double off = 0;
                for (var p = 0; p < 4; p++) for (var r = p + 1; r < 4; r++) off += a[p, r] * a[p, r];
                if (off < 1e-20) break;
                for (var p = 0; p < 4; p++)
                for (var r = p + 1; r < 4; r++)
                {
                    if (Math.Abs(a[p, r]) < 1e-30) continue;
                    var theta = (a[r, r] - a[p, p]) / (2 * a[p, r]);
                    var t = Math.Sign(theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                    if (theta == 0) t = 1;
                    var c = 1 / Math.Sqrt(t * t + 1); var sn = t * c;
                    for (var k = 0; k < 4; k++)
                    {
                        var akp = a[k, p]; var akr = a[k, r];
                        a[k, p] = c * akp - sn * akr; a[k, r] = sn * akp + c * akr;
                    }
                    for (var k = 0; k < 4; k++)
                    {
                        var apk = a[p, k]; var ark = a[r, k];
                        a[p, k] = c * apk - sn * ark; a[r, k] = sn * apk + c * ark;
                    }
                    for (var k = 0; k < 4; k++)
                    {
                        var vkp = v[k, p]; var vkr = v[k, r];
                        v[k, p] = c * vkp - sn * vkr; v[k, r] = sn * vkp + c * vkr;
                    }
                }
            }
            var best = 0;
            for (var i = 1; i < 4; i++) if (a[i, i] > a[best, best]) best = i;
            return new[] { v[0, best], v[1, best], v[2, best], v[3, best] };
        }
    }
}
