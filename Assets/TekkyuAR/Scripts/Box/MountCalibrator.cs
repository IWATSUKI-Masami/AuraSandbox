using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace TekkyuAR.Box
{
    /// <summary>
    /// Finds where the camera sits on the glasses. The player touches corners of the tracked box with
    /// an index fingertip and holds still; each touch pairs the corner as the camera sees it with the
    /// fingertip as hand tracking sees it. Six touches give the camera's place, turn and the scale
    /// that corrects the assumed focal length.
    /// </summary>
    public sealed class MountCalibrator : MonoBehaviour
    {
        public const int Touches = 6;
        const float MaxCornerDistance = 0.1f; // metres: nearest corner under the current guess
        const float StillRadius = 0.006f;
        const float StillSeconds = 0.6f;
        const float LiftDistance = 0.03f;
        const float MaxSightingAge = 0.15f;
        const float MaxFitError = 0.02f;

        IBoxTracker tracker;
        XRHandSubsystem hands;
        XROrigin origin;
        Transform head;
        readonly List<Vector3> cameraPoints = new List<Vector3>();
        readonly List<Vector3> headPoints = new List<Vector3>();
        readonly HashSet<int> touchedCorners = new HashSet<int>(); // six different corners, so the fit cannot degenerate
        Vector3 stillAnchor;
        float stillSince;
        Vector3? lastTouch;

        public bool IsActive { get; private set; }
        public int Count => cameraPoints.Count;
        public string Status { get; private set; } = "";
        public bool Failed { get; private set; }
        /// <summary>Box corners already touched, by BoxModel.BoxCorners index.</summary>
        public bool IsTouched(int corner) => touchedCorners.Contains(corner);
        /// <summary>The corner under the fingertip now (-1: none), and how far the hold is (0 to 1).</summary>
        public int HeldCorner { get; private set; } = -1;
        public float HoldProgress { get; private set; }

        public void Begin(IBoxTracker boxTracker)
        {
            tracker = boxTracker;
            head = Camera.main.transform;
            origin = FindAnyObjectByType<XROrigin>();
            cameraPoints.Clear();
            headPoints.Clear();
            touchedCorners.Clear();
            lastTouch = null;
            Failed = false;
            IsActive = true;
            Status = $"Touch box corners with a fingertip and hold (0/{Touches})";
            Debug.Log("[TekkyuAR] Calibration started");
        }

        public void Cancel() => IsActive = false;

        void Update()
        {
            HeldCorner = -1;
            HoldProgress = 0f;
            if (!IsActive || tracker?.Model == null) return;
            if (!tracker.TryGetLatestSighting(out var boxInCamera, out var headAtCapture, out var seenAt) || Time.time - seenAt > MaxSightingAge) return;

            // Fingertips in the head frame of the moment the camera saw the box (the finger is held still).
            // The left hand holds the box and the right one touches it; the left one touches only when the right is not seen.
            var toHead = PoseMath.Inverse(headAtCapture);
            var found = false;
            var tip = Vector3.zero;
            var corner = -1;
            var cornerInCamera = Vector3.zero;
            var nearest = float.MaxValue;
            foreach (var tipWorld in Fingertips())
            {
                var candidate = PoseMath.Apply(toHead, tipWorld);
                if (!NearestCorner(boxInCamera, candidate, out var index, out var inCamera, out var distance) || distance >= nearest) continue;
                found = true; nearest = distance; tip = candidate; corner = index; cornerInCamera = inCamera;
            }
            if (!found) return;
            if (lastTouch.HasValue && (tip - lastTouch.Value).magnitude < LiftDistance) return; // lift the finger between touches

            if (!touchedCorners.Contains(corner)) HeldCorner = corner;
            if ((tip - stillAnchor).magnitude > StillRadius) { stillAnchor = tip; stillSince = Time.time; return; }
            HoldProgress = Mathf.Clamp01((Time.time - stillSince) / StillSeconds);
            if (Time.time - stillSince < StillSeconds) return;

            if (!touchedCorners.Add(corner)) { Status = $"Touch a different corner ({Count}/{Touches})"; return; }
            cameraPoints.Add(cornerInCamera);
            headPoints.Add(tip);
            lastTouch = tip;
            Status = $"Touch box corners with a fingertip and hold ({Count}/{Touches})";
            Debug.Log($"[TekkyuAR] Calibration touch {Count}: tip {tip * 100f:F1} cm, corner {tracker.Mount.ToHead(cornerInCamera) * 100f:F1} cm");
            if (Count >= Touches) Finish();
        }

        void Finish()
        {
            IsActive = false;
            var fit = SimilarityFit.Fit(cameraPoints, headPoints);
            if (fit.rmsError > MaxFitError || fit.scale < 0.5f || fit.scale > 2f)
            {
                Failed = true;
                Status = $"Calibration failed ({fit.rmsError * 100f:F1} cm off). Press Calib again";
                Debug.LogWarning($"[TekkyuAR] {Status}, scale {fit.scale:F3}");
                return;
            }
            tracker.Mount = CameraMount.From(fit);
            Status = $"Calibrated ({fit.rmsError * 100f:F1} cm)";
        }

        bool NearestCorner(Pose boxInCamera, Vector3 tipInHead, out int index, out Vector3 cornerInCamera, out float distanceToTip)
        {
            index = -1;
            cornerInCamera = default;
            var best = MaxCornerDistance;
            var corners = tracker.Model.BoxCorners();
            for (var i = 0; i < corners.Length; i++)
            {
                var inCamera = PoseMath.Apply(boxInCamera, corners[i]);
                var distance = (tracker.Mount.ToHead(inCamera) - tipInHead).magnitude;
                if (distance >= best) continue;
                best = distance;
                index = i;
                cornerInCamera = inCamera;
            }
            distanceToTip = best;
            return best < MaxCornerDistance;
        }

        /// <summary>The touching index fingertip in the world: the right hand's, or the left one's when the right is not tracked.</summary>
        IEnumerable<Vector3> Fingertips()
        {
            if (hands == null || !hands.running)
            {
                var list = new List<XRHandSubsystem>();
                SubsystemManager.GetSubsystems(list);
                hands = list.Count > 0 ? list[0] : null;
                if (hands == null) yield break;
            }
            foreach (var hand in new[] { hands.rightHand, hands.leftHand })
            {
                if (!hand.isTracked || !hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out var pose)) continue;
                // Hand joints are in the XR origin's space
                yield return origin != null ? origin.transform.TransformPoint(pose.position) : pose.position;
                yield break;
            }
        }
    }
}
