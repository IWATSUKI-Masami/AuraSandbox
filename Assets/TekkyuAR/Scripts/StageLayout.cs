using System.Collections.Generic;
using UnityEngine;

namespace TekkyuAR
{
    /// <summary>
    /// Where a stage starts and ends, its checkpoints and the space the ball may be in, all in the
    /// units of the physics copy (cells for the maze in the box, centimetres for a diorama on the box).
    /// A ball that leaves that space has fallen; it comes back at the last checkpoint it reached.
    /// </summary>
    public sealed class StageLayout
    {
        /// <summary>The stage's name, in English (the panel translates it).</summary>
        public string Name;
        /// <summary>A point the ball rests on (its lowest point) at the start.</summary>
        public Vector3 Start;
        /// <summary>The centre of the goal space and its half size.</summary>
        public Vector3 Goal;
        public Vector3 GoalHalfExtents;
        /// <summary>Resting points the ball comes back to after a fall, in the order of the way.</summary>
        public readonly List<Vector3> Checkpoints = new List<Vector3>();
        /// <summary>How near (in units) the ball passes a checkpoint to reach it.</summary>
        public float CheckpointRadius = 2.5f;
        /// <summary>How far the ball goes from the start before the clock runs.</summary>
        public float LeaveDistance = 2f;
        /// <summary>The ball's radius in units.</summary>
        public float BallRadius = 0.9f;
        /// <summary>The space the ball may be in; out of it, it has fallen.</summary>
        public Bounds Space;
        /// <summary>The pulsing goal ball and its size in units.</summary>
        public Transform GoalMarker;
        public float GoalMarkerSize = 1.6f;
        /// <summary>The visible checkpoint discs, lit once reached; may be empty.</summary>
        public readonly List<Renderer> CheckpointMarkers = new List<Renderer>();
        /// <summary>The height of what stands on the box, in metres, so the panel goes above it.</summary>
        public float HeightAboveBox;

        public bool IsAtGoal(Vector3 ball)
        {
            var d = ball - Goal;
            return Mathf.Abs(d.x) <= GoalHalfExtents.x && Mathf.Abs(d.y) <= GoalHalfExtents.y
                && Mathf.Abs(d.z) <= GoalHalfExtents.z;
        }

        /// <summary>How far (in units) under a checkpoint's floor the ball may go before it counts as a fall.</summary>
        public float DropTolerance = 1.2f;

        /// <summary>
        /// Out of the space, or, once a checkpoint is reached, down below its floor (off a tier onto the
        /// one under it): either way the ball goes back to the checkpoint.
        /// </summary>
        public bool HasFallen(Vector3 ball, int checkpoint = -1)
        {
            if (!Space.Contains(ball)) return true;
            return checkpoint >= 0 && checkpoint < Checkpoints.Count
                && ball.y < Checkpoints[checkpoint].y - DropTolerance;
        }

        public bool HasLeftStart(Vector3 ball) => (ball - RestingCentre(Start)).sqrMagnitude > LeaveDistance * LeaveDistance;

        /// <summary>The farthest checkpoint along the way the ball is at now, or the one it had.</summary>
        public int CheckpointReached(Vector3 ball, int current)
        {
            for (var i = Checkpoints.Count - 1; i > current; i--)
                if ((ball - RestingCentre(Checkpoints[i])).sqrMagnitude <= CheckpointRadius * CheckpointRadius)
                    return i;
            return current;
        }

        /// <summary>Where the ball's centre goes to come back: on the checkpoint, or at the start.</summary>
        public Vector3 RespawnCentre(int checkpoint) =>
            RestingCentre(checkpoint >= 0 && checkpoint < Checkpoints.Count ? Checkpoints[checkpoint] : Start);

        /// <summary>The ball's centre when it rests on a point of a floor (+y is up in the box).</summary>
        public Vector3 RestingCentre(Vector3 floorPoint) => floorPoint + Vector3.up * (BallRadius + 0.05f);
    }
}
