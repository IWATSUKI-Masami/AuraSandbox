using UnityEngine;

namespace TekkyuAR.Box
{
    /// <summary>
    /// Recent head poses with their times. A camera frame arrives some time after it was taken,
    /// so the box seen in it is placed with the head pose of that earlier moment.
    /// </summary>
    public sealed class PoseHistory
    {
        readonly float[] times;
        readonly Pose[] poses;
        int count;
        int next;

        public PoseHistory(int capacity = 128)
        {
            times = new float[capacity];
            poses = new Pose[capacity];
        }

        public void Add(float time, Pose pose)
        {
            times[next] = time;
            poses[next] = pose;
            next = (next + 1) % times.Length;
            if (count < times.Length) count++;
        }

        /// <summary>The pose at a time, interpolated between the samples around it (clamped to the oldest and newest).</summary>
        public bool TrySample(float time, out Pose pose)
        {
            pose = default;
            if (count == 0) return false;
            var newest = (next - 1 + times.Length) % times.Length;
            if (time >= times[newest]) { pose = poses[newest]; return true; }
            for (var k = 1; k < count; k++)
            {
                var later = (newest - k + 1 + times.Length) % times.Length;
                var earlier = (newest - k + times.Length) % times.Length;
                if (times[earlier] > time) continue;
                var span = times[later] - times[earlier];
                var t = span > 1e-6f ? (time - times[earlier]) / span : 0f;
                pose = new Pose(Vector3.Lerp(poses[earlier].position, poses[later].position, t),
                    Quaternion.Slerp(poses[earlier].rotation, poses[later].rotation, t));
                return true;
            }
            pose = poses[(newest - count + 1 + times.Length) % times.Length];
            return true;
        }
    }
}
