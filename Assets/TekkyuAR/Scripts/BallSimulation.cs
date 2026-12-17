using UnityEngine;

namespace TekkyuAR
{
    /// <summary>
    /// Rolls the steel ball in the physics copy of the maze, which never moves (one unit per cell).
    /// Gravity is turned into the frame of the hand-held cube, so turning the cube turns the
    /// world for the ball. A part of the cube's own acceleration is added the other way, so a
    /// quick shake jolts the ball like a real toy. The visible ball mirrors the physics ball.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)] // after XRI has moved the cube this frame
    public sealed class BallSimulation : MonoBehaviour
    {
        [Tooltip("How much of the cube's acceleration (hand shakes) the ball feels. 0 = gravity only.")]
        [SerializeField, Range(0f, 1f)] float inertiaScale = 0.3f;

        const float MaxInertiaG = 2f;         // a jolt never exceeds twice the gravity
        const float VelocitySmoothing = 12f;  // 1/s, hand tracking is noisy at the frame rate
        const float AccelSmoothing = 6f;      // 1/s

        Transform cube;
        Transform physicsRoot;
        Transform visualBall;
        Rigidbody body;
        Vector3 cellSize; // metres per cell on each axis (a box may have slightly unequal cells)

        Vector3 lastCubePosition;
        Vector3 cubeVelocity;
        Vector3 cubeAcceleration;
        bool hasLastPosition;

        public bool IsReady => body != null;

        /// <summary>Position of the ball in cells, relative to the cube centre.</summary>
        public Vector3 LocalPosition => physicsRoot.InverseTransformPoint(body.position);

        public Rigidbody Body => body;

        /// <summary>0 while a camera tracks a real box: its measured motion is too noisy to shake the ball.</summary>
        /// <summary>A paused ball stays where it is, whatever the cube does (while learning or calibrating).</summary>
        public bool Paused
        {
            get => body != null && body.isKinematic;
            set
            {
                if (body == null || body.isKinematic == value) return;
                if (value) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                body.isKinematic = value;
            }
        }

        public float InertiaScale { get => inertiaScale; set => inertiaScale = Mathf.Clamp01(value); }

        public void Init(Transform cube, Transform physicsRoot, Transform visualBall, Rigidbody body, Vector3 cellSize)
        {
            this.cube = cube;
            this.physicsRoot = physicsRoot;
            this.visualBall = visualBall;
            this.body = body;
            this.cellSize = cellSize;
            ResetTracking();
        }

        /// <summary>Forgets the cube's motion, so a jump (placing it in front again) does not jolt the ball.</summary>
        public void ResetTracking()
        {
            hasLastPosition = false;
            cubeVelocity = cubeAcceleration = Vector3.zero;
        }

        /// <summary>Puts the ball at rest at a position in cells.</summary>
        public void Teleport(Vector3 localCells)
        {
            var world = physicsRoot.TransformPoint(localCells);
            var wasPaused = body.isKinematic;
            body.isKinematic = false; // velocities can be cleared only on a moving body
            body.position = world;
            body.transform.position = world;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = wasPaused;
        }

        void Update()
        {
            if (!IsReady || Time.deltaTime <= 0f) return;
            var dt = Time.deltaTime;
            var position = cube.position;
            if (!hasLastPosition) { lastCubePosition = position; hasLastPosition = true; return; }

            var rawVelocity = (position - lastCubePosition) / dt;
            lastCubePosition = position;
            var previousVelocity = cubeVelocity;
            cubeVelocity = Vector3.Lerp(cubeVelocity, rawVelocity, 1f - Mathf.Exp(-VelocitySmoothing * dt));
            var rawAcceleration = (cubeVelocity - previousVelocity) / dt;
            cubeAcceleration = Vector3.Lerp(cubeAcceleration, rawAcceleration, 1f - Mathf.Exp(-AccelSmoothing * dt));
        }

        void FixedUpdate()
        {
            if (!IsReady || Paused) return;
            var toCube = Quaternion.Inverse(cube.rotation);
            var inertia = Vector3.ClampMagnitude(-cubeAcceleration * inertiaScale, MaxInertiaG * Physics.gravity.magnitude);
            // Metres per second squared in the world, cells per second squared in the physics copy
            var local = toCube * (Physics.gravity + inertia);
            var acceleration = new Vector3(local.x / cellSize.x, local.y / cellSize.y, local.z / cellSize.z);
            body.AddForce(acceleration, ForceMode.Acceleration);
        }

        void LateUpdate()
        {
            if (!IsReady) return;
            // The interpolated transform, not the body, so the ball moves smoothly between physics steps
            // Cells to metres per axis: the ball is a child of the cube, which is not stretched
            visualBall.localPosition = Vector3.Scale(physicsRoot.InverseTransformPoint(body.transform.position), cellSize);
            visualBall.localRotation = Quaternion.Inverse(physicsRoot.rotation) * body.transform.rotation;
        }
    }
}
