using System;
using UnityEngine;

namespace TekkyuAR.Box
{
    /// <summary>
    /// Follows a real box in the player's hands. The game depends only on this; the tracker that
    /// reads the camera (ArUco markers with OpenCV, later also markerless) lives in its own assembly.
    /// </summary>
    public interface IBoxTracker
    {
        /// <summary>The learned box, or null until the player has shown every face.</summary>
        BoxModel Model { get; }
        /// <summary>True while the box was seen a moment ago.</summary>
        bool IsTracking { get; }
        /// <summary>True once the box has been seen since it was learned: until then <see cref="BoxInWorld"/> means nothing.</summary>
        bool HasPose { get; }
        /// <summary>The box in the world (smoothed). Its last value stays while the box is out of sight.</summary>
        Pose BoxInWorld { get; }
        bool IsLearning { get; }
        /// <summary>Faces with a linked marker while learning (0..6), and markers seen so far.</summary>
        (int faces, int markers) LearningProgress { get; }
        /// <summary>While learning: how to show the box next.</summary>
        string LearningHint { get; }
        /// <summary>Where the camera sits on the glasses, from the head (scale corrects the focal length).</summary>
        CameraMount Mount { get; set; }
        /// <summary>The latest raw sighting of the box: its pose in the camera frame and the head pose when the frame was taken.</summary>
        bool TryGetLatestSighting(out Pose boxInCamera, out Pose headAtCapture, out float time);

        /// <summary>True while the lens is measured with the printed board; the box is not followed meanwhile.</summary>
        bool IsMeasuringLens { get; }
        /// <summary>While measuring: what to do next; afterwards: how it ended.</summary>
        string LensStatus { get; }
        void StartLensMeasurement();
        void StopLensMeasurement();

        void StartLearning();
        void ForgetModel();
        event Action<BoxModel> ModelLearned;
    }

    /// <summary>The camera's place on the glasses: head-frame point = position + rotation · (scale · camera-frame point).</summary>
    [Serializable]
    public struct CameraMount
    {
        public Vector3 position;
        public Quaternion rotation;
        public float scale;

        /// <summary>A guess before calibration: the camera at the centre of the glasses, a little ahead of the eyes, looking straight on.</summary>
        public static CameraMount Default => new CameraMount { position = new Vector3(0f, 0f, 0.02f), rotation = Quaternion.identity, scale = 1f };

        public Vector3 ToHead(Vector3 cameraPoint) => position + rotation * (cameraPoint * scale);

        public Pose ToHead(Pose inCamera) => new Pose(ToHead(inCamera.position), rotation * inCamera.rotation);

        public static CameraMount From(SimilarityFit.Result fit) =>
            new CameraMount { position = fit.pose.position, rotation = fit.pose.rotation, scale = fit.scale };
    }
}
