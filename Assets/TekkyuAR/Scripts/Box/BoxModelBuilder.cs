using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TekkyuAR.Box
{
    /// <summary>
    /// Learns a box from camera frames while the player turns it in view. Markers seen together give
    /// their poses relative to each other; once every marker is linked, each one stands for the face
    /// it lies on (its normal says which), and the distance between opposite faces gives the size.
    /// Markers may be stuck anywhere on a face and turned any way; every face needs at least one.
    /// </summary>
    public sealed class BoxModelBuilder
    {
        public const int FaceCount = 6;
        const int MinSamplesPerLink = 10;
        const float MaxNormalAngle = 25f; // degrees from a box axis: a marker must lie flat on a face
        const int MaxSamplesPerLink = 40;  // the latest ones
        const float InlierAngle = 8f;      // degrees from the most typical sample
        const float InlierDistance = 0.015f;
        const float MaxOffFace = 0.006f;   // metres a marker may lie off its face's median plane
        const float AxisTolerance = 15f;   // degrees, when voting for the box axes
        const int RefineRounds = 8;

        /// <summary>After a build: each face's marker ids and its distance from the box centre (for the log).</summary>
        public string LastFitReport { get; private set; } = "";

        readonly float markerLength;
        readonly Dictionary<(int, int), List<Pose>> links = new Dictionary<(int, int), List<Pose>>();
        readonly HashSet<int> seen = new HashSet<int>();
        readonly Dictionary<(int, int), Pose> averages = new Dictionary<(int, int), Pose>(); // only links that changed are averaged again

        public BoxModelBuilder(float markerLength) => this.markerLength = markerLength;

        public IReadOnlyCollection<int> SeenMarkers => seen;
        HashSet<int> lastLinked = new HashSet<int>();
        int[] lastFrame = System.Array.Empty<int>();

        /// <summary>What the player should do next to teach the box, in a few words for the panel.</summary>
        public string Hint(int coveredFaces)
        {
            if (lastFrame.Length == 0) return "Bring the box to eye level, 30-40 cm";
            if (lastFrame.Length == 1) return "Tilt to show two faces at once";
            if (seen.Count > 0 && lastFrame.Any(id => !lastLinked.Contains(id)) && lastLinked.Count > 0)
                return "Good - hold this view (joining a face)";
            return coveredFaces == 0
                ? "Show a face, then tilt to its edge"
                : "Now show a face not learned yet";
        }

        /// <summary>Adds one frame: the pose of each marker seen in it, in the camera frame.</summary>
        public void AddFrame(IReadOnlyDictionary<int, Pose> markersInCamera) =>
            AddFrame(markersInCamera.ToDictionary(p => p.Key, p => (IReadOnlyList<Pose>)new[] { p.Value }));

        /// <summary>
        /// Adds one frame where each marker may have two candidate poses (a small square seen from afar fits
        /// two poses almost equally). Markers on one box face each other at 0°, 90° or 180°, so each pair takes
        /// the candidates that fit a box best, and is left out when none does.
        /// </summary>
        public void AddFrame(IReadOnlyDictionary<int, IReadOnlyList<Pose>> candidates)
        {
            foreach (var id in candidates.Keys) seen.Add(id);
            lastFrame = candidates.Keys.ToArray();
            var ids = candidates.Keys.OrderBy(i => i).ToArray();
            for (var i = 0; i < ids.Length; i++)
            for (var j = i + 1; j < ids.Length; j++)
            {
                if (!TryBoxLikePair(candidates[ids[i]], candidates[ids[j]], out var relative)) continue;
                if (!links.TryGetValue((ids[i], ids[j]), out var list)) links[(ids[i], ids[j])] = list = new List<Pose>();
                list.Add(relative);
                if (list.Count > MaxSamplesPerLink) list.RemoveAt(0);
                averages.Remove((ids[i], ids[j]));
            }
        }

        const float MaxBoxAngleError = 10f; // degrees off 0°, 90° or 180° between two markers' normals
        const float MaxOffPlane = 0.005f;   // metres: two markers facing the same way lie in one plane

        /// <summary>The relative pose of b in a's frame, from the candidates that best fit a box.</summary>
        public static bool TryBoxLikePair(IReadOnlyList<Pose> a, IReadOnlyList<Pose> b, out Pose relative)
        {
            relative = default;
            var best = float.MaxValue;
            foreach (var pa in a)
            foreach (var pb in b)
            {
                var r = PoseMath.Multiply(PoseMath.Inverse(pa), pb);
                var normal = r.rotation * Vector3.forward; // b's normal in a's frame; a's is forward
                var angle = Vector3.Angle(Vector3.forward, normal);
                var error = Mathf.Min(angle, Mathf.Abs(angle - 90f), 180f - angle);
                // Side by side on one face: b must lie in a's plane
                if (angle < 45f && Mathf.Abs(r.position.z) > MaxOffPlane) continue;
                if (error >= best) continue;
                best = error;
                relative = r;
            }
            return best < MaxBoxAngleError;
        }

        /// <summary>
        /// Markers linked through pairs seen together often enough, starting from the most seen one and
        /// always taking the most seen link next (a maximum spanning tree), so that weak links are used last.
        /// </summary>
        public Dictionary<int, Pose> LinkedMarkers()
        {
            var result = new Dictionary<int, Pose>();
            var strong = links.Where(l => l.Value.Count >= MinSamplesPerLink).ToList();
            if (strong.Count == 0) return result;
            var root = strong.OrderByDescending(l => l.Value.Count).First().Key.Item1;
            result[root] = Pose.identity;
            while (true)
            {
                var next = strong.Where(l => result.ContainsKey(l.Key.Item1) != result.ContainsKey(l.Key.Item2))
                    .OrderByDescending(l => l.Value.Count).FirstOrDefault();
                if (next.Value == null) break;
                var (i, j) = next.Key;
                if (!averages.TryGetValue((i, j), out var average)) averages[(i, j)] = average = RobustAverage(next.Value); // pose of j in i's frame
                if (result.ContainsKey(i)) result[j] = PoseMath.Multiply(result[i], average);
                else result[i] = PoseMath.Multiply(result[j], PoseMath.Inverse(average));
            }
            foreach (var link in strong)
                if (!averages.ContainsKey(link.Key)) averages[link.Key] = RobustAverage(link.Value);
            return Refine(result, strong);
        }

        /// <summary>
        /// The tree uses one path to each marker, so one bad link moves everything past it. Each round
        /// places every marker again from all its linked neighbours, keeping the placements most agree on.
        /// </summary>
        Dictionary<int, Pose> Refine(Dictionary<int, Pose> poses, List<KeyValuePair<(int, int), List<Pose>>> strong)
        {
            var root = poses.First().Key;
            for (var round = 0; round < RefineRounds; round++)
            {
                var next = new Dictionary<int, Pose>(poses);
                foreach (var id in poses.Keys)
                {
                    if (id == root) continue;
                    var votes = new List<Pose>();
                    foreach (var link in strong)
                    {
                        var (i, j) = link.Key;
                        var average = averages[(i, j)];
                        if (i == id && poses.TryGetValue(j, out var pj)) votes.Add(PoseMath.Multiply(pj, PoseMath.Inverse(average)));
                        else if (j == id && poses.TryGetValue(i, out var pi)) votes.Add(PoseMath.Multiply(pi, average));
                    }
                    if (votes.Count >= 2) next[id] = RobustAverage(votes);
                }
                poses = next;
            }
            return poses;
        }

        /// <summary>
        /// A small marker's pose sometimes flips (two poses fit its four corners almost equally), so a
        /// relative pose is averaged over the samples close to the most typical one only.
        /// </summary>
        public static Pose RobustAverage(IReadOnlyList<Pose> samples)
        {
            var typical = samples[0];
            var best = float.MaxValue;
            foreach (var a in samples)
            {
                var cost = 0f;
                foreach (var b in samples) cost += Quaternion.Angle(a.rotation, b.rotation) + (a.position - b.position).magnitude * 1000f;
                if (cost < best) { best = cost; typical = a; }
            }
            var inliers = samples.Where(s => Quaternion.Angle(s.rotation, typical.rotation) < InlierAngle
                && (s.position - typical.position).magnitude < InlierDistance).ToList();
            return PoseMath.Average(inliers);
        }

        /// <summary>Number of the six faces that a linked marker covers so far.</summary>
        public int CoveredFaces() => TryFit(out _, out var faces) ? FaceCount : faces;

        public bool TryBuild(out BoxModel model) => TryFit(out model, out _);

        /// <summary>Builds when it can, and says how many faces are covered either way (one fit for both).</summary>
        public bool TryBuild(out BoxModel model, out int coveredFaces)
        {
            var built = TryFit(out model, out coveredFaces);
            if (built) coveredFaces = FaceCount;
            return built;
        }

        bool TryFit(out BoxModel model, out int coveredFaces)
        {
            model = null;
            coveredFaces = 0;
            var linked = LinkedMarkers();
            lastLinked = new HashSet<int>(linked.Keys);
            if (linked.Count == 0) return false;

            // Outward normals in the frame of the first marker
            var normals = linked.ToDictionary(p => p.Key, p => -(p.Value.rotation * Vector3.forward));
            var axes = BoxAxes(normals.Values.ToList());
            if (axes == null) { coveredFaces = 1; return false; }

            var faces = new Dictionary<(int axis, int sign), List<int>>();
            foreach (var (id, n) in normals)
            {
                var axis = Enumerable.Range(0, 3).OrderByDescending(k => Mathf.Abs(Vector3.Dot(n, axes[k]))).First();
                var dot = Vector3.Dot(n, axes[axis]);
                if (Vector3.Angle(n, axes[axis] * Mathf.Sign(dot)) > MaxNormalAngle) continue;
                var key = (axis, dot > 0 ? 1 : -1);
                if (!faces.TryGetValue(key, out var list)) faces[key] = list = new List<int>();
                list.Add(id);
            }
            coveredFaces = faces.Count;
            if (faces.Count < FaceCount) return false;

            // A face is where most of its markers lie; a marker far off it was linked through a bad pose
            foreach (var ((axis, _), ids) in faces)
            {
                var plane = Median(ids.Select(id => Vector3.Dot(linked[id].position, axes[axis])));
                ids.RemoveAll(id => Mathf.Abs(Vector3.Dot(linked[id].position, axes[axis]) - plane) > MaxOffFace);
            }
            coveredFaces = faces.Count(f => f.Value.Count > 0);
            if (coveredFaces < FaceCount) return false;

            var center = Vector3.zero;
            var size = Vector3.zero;
            for (var k = 0; k < 3; k++)
            {
                var plus = Median(faces[(k, 1)].Select(id => Vector3.Dot(linked[id].position, axes[k])));
                var minus = Median(faces[(k, -1)].Select(id => Vector3.Dot(linked[id].position, axes[k])));
                size[k] = plus - minus;
                center += axes[k] * ((plus + minus) * 0.5f);
            }
            if (size.x <= 0f || size.y <= 0f || size.z <= 0f) return false;

            LastFitReport = string.Join("  ", faces.OrderBy(f => f.Key.axis).ThenBy(f => f.Key.sign).Select(f =>
                $"{"xyz"[f.Key.axis]}{(f.Key.sign > 0 ? "+" : "-")}[{string.Join(",", f.Value.Select(id => $"{id}:{(Vector3.Dot(linked[id].position, axes[f.Key.axis]) - Vector3.Dot(center, axes[f.Key.axis])) * 1000f:F0}"))}]"));
            var boxRotation = Quaternion.LookRotation(axes[2], axes[1]);
            var box = new Pose(center, boxRotation);
            var toBox = PoseMath.Inverse(box);
            model = new BoxModel { size = size, markerLength = markerLength };
            foreach (var ((axis, sign), ids) in faces)
            foreach (var id in ids)
            {
                var inBox = PoseMath.Multiply(toBox, linked[id]);
                // Snap the marker onto its face: exactly on the plane, its normal exactly along the axis
                var normal = Vector3.zero;
                normal[axis] = sign;
                var position = inBox.position;
                position[axis] = sign * size[axis] * 0.5f;
                var up = Vector3.ProjectOnPlane(inBox.rotation * Vector3.up, normal).normalized;
                model.markers.Add(new BoxModel.Marker { id = id, position = position, rotation = Quaternion.LookRotation(-normal, up) });
            }
            model.markers.Sort((a, b) => a.id.CompareTo(b.id));
            return true;
        }

        /// <summary>
        /// Three orthonormal box axes (x, y, z) from face normals, or null while they span one direction only.
        /// Each axis is the normal that most other normals agree with (parallel or opposite), so one
        /// flipped marker cannot tilt the box.
        /// </summary>
        static Vector3[] BoxAxes(List<Vector3> normals)
        {
            static float Off(Vector3 a, Vector3 b) => Mathf.Min(Vector3.Angle(a, b), Vector3.Angle(a, -b));
            Vector3 Refine(Vector3 axis)
            {
                var sum = Vector3.zero;
                foreach (var n in normals) if (Off(axis, n) < AxisTolerance) sum += Vector3.Dot(n, axis) >= 0f ? n : -n;
                return sum.normalized;
            }
            var x = Refine(normals.OrderByDescending(a => normals.Count(n => Off(a, n) < AxisTolerance)).First());
            var side = normals.Where(n => Mathf.Abs(90f - Vector3.Angle(x, n)) < AxisTolerance).ToList();
            if (side.Count == 0) return null;
            var y0 = side.OrderByDescending(a => side.Count(n => Off(a, n) < AxisTolerance)).First();
            var y = Vector3.ProjectOnPlane(Refine(y0), x).normalized;
            var z = Vector3.Cross(x, y).normalized; // with LookRotation(z, y) the box frame's x is this x
            return new[] { x, y, z };
        }

        static float Median(IEnumerable<float> values)
        {
            var sorted = values.OrderBy(v => v).ToList();
            var n = sorted.Count;
            return n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) * 0.5f;
        }
    }
}
