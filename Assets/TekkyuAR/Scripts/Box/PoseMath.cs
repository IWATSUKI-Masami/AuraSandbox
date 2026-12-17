using System.Collections.Generic;
using UnityEngine;

namespace TekkyuAR.Box
{
    /// <summary>
    /// Pose helpers, and the conversion between OpenCV and Unity frames.
    /// OpenCV cameras look down +z with y down (right-handed); Unity cameras look down +z with y up
    /// (left-handed). A marker's Unity frame has x right and y up as printed, and z into the marker,
    /// so its outward normal is -forward.
    /// </summary>
    public static class PoseMath
    {
        public static Pose Multiply(Pose a, Pose b) => new Pose(a.position + a.rotation * b.position, a.rotation * b.rotation);

        public static Pose Inverse(Pose p)
        {
            var inv = Quaternion.Inverse(p.rotation);
            return new Pose(inv * -p.position, inv);
        }

        public static Vector3 Apply(Pose p, Vector3 point) => p.position + p.rotation * point;

        /// <summary>
        /// The Unity pose of an object from OpenCV's rvec/tvec (object → camera), where the object's
        /// OpenCV frame is its Unity frame with z flipped (x right, y up, z out of the surface).
        /// </summary>
        public static Pose FromOpenCv(double[] rvec, double[] tvec)
        {
            var r = Rodrigues(rvec);
            // R_unity = Sc · R_cv · Sm, Sc = diag(1, -1, 1) (camera), Sm = diag(1, 1, -1) (object)
            var m = new Matrix4x4();
            for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
                m[i, j] = (float)(r[i, j] * (i == 1 ? -1 : 1) * (j == 2 ? -1 : 1));
            m[3, 3] = 1f;
            var position = new Vector3((float)tvec[0], -(float)tvec[1], (float)tvec[2]);
            return new Pose(position, m.rotation);
        }

        /// <summary>An object point in Unity coordinates, as OpenCV's object frame (z flipped).</summary>
        public static Vector3 ToOpenCvObject(Vector3 p) => new Vector3(p.x, p.y, -p.z);

        /// <summary>A camera-frame point from OpenCV (y down) to Unity (y up).</summary>
        public static Vector3 FromOpenCvCamera(Vector3 p) => new Vector3(p.x, -p.y, p.z);

        /// <summary>The rotation matrix of a rotation vector (axis × angle in radians).</summary>
        public static double[,] Rodrigues(double[] rvec)
        {
            var theta = System.Math.Sqrt(rvec[0] * rvec[0] + rvec[1] * rvec[1] + rvec[2] * rvec[2]);
            var r = new double[3, 3];
            if (theta < 1e-12)
            {
                r[0, 0] = r[1, 1] = r[2, 2] = 1;
                return r;
            }
            double kx = rvec[0] / theta, ky = rvec[1] / theta, kz = rvec[2] / theta;
            double c = System.Math.Cos(theta), s = System.Math.Sin(theta), v = 1 - c;
            r[0, 0] = kx * kx * v + c;      r[0, 1] = kx * ky * v - kz * s; r[0, 2] = kx * kz * v + ky * s;
            r[1, 0] = ky * kx * v + kz * s; r[1, 1] = ky * ky * v + c;      r[1, 2] = ky * kz * v - kx * s;
            r[2, 0] = kz * kx * v - ky * s; r[2, 1] = kz * ky * v + kx * s; r[2, 2] = kz * kz * v + c;
            return r;
        }

        /// <summary>The mean of several rotations (close to each other), by summing aligned quaternions.</summary>
        public static Quaternion Average(IReadOnlyList<Quaternion> rotations)
        {
            if (rotations.Count == 0) return Quaternion.identity;
            var first = rotations[0];
            var sum = Vector4.zero;
            foreach (var q in rotations)
            {
                var v = new Vector4(q.x, q.y, q.z, q.w);
                if (Quaternion.Dot(first, q) < 0f) v = -v; // q and -q are the same rotation
                sum += v;
            }
            sum.Normalize();
            return new Quaternion(sum.x, sum.y, sum.z, sum.w);
        }

        public static Pose Average(IReadOnlyList<Pose> poses)
        {
            var position = Vector3.zero;
            var rotations = new List<Quaternion>(poses.Count);
            foreach (var p in poses) { position += p.position; rotations.Add(p.rotation); }
            return new Pose(poses.Count > 0 ? position / poses.Count : Vector3.zero, Average(rotations));
        }
    }
}
