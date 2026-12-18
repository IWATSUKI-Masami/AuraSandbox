using UnityEngine;

namespace TekkyuAR
{
    /// <summary>
    /// Rolls the steel ball in the physics copy of the maze, which never moves (one unit per cell).
    /// Gravity is turned into the frame of the hand-held cube, so turning the cube turns the
    /// world for the ball. A part of the cube's own acceleration is added the other way, so a
    /// quick shake jolts the ball like a real toy. The visible ball mirrors the physics ball.
    ///
    /// The ball is a heavy steel ball that rolls slowly: gravity is scaled down, and a rolling
    /// resistance holds it still on a floor that is nearly level. A camera-tracked box trembles a
    /// little every frame; the tilt is smoothed, so the ball does not shiver against the walls.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)] // after XRI has moved the cube this frame
    public sealed class BallSimulation : MonoBehaviour
    {
        [Tooltip("How much of the cube's acceleration (hand shakes) the ball feels. 0 = gravity only.")]
        [SerializeField, Range(0f, 1f)] float inertiaScale = 0.3f;
        [Tooltip("Part of the real gravity that rolls the ball: below 1 it rolls slower, like a toy in slow motion.")]
        [SerializeField, Range(0.1f, 1f)] float gravityScale = 0.3f;
        [Tooltip("Rolling resistance as a part of gravity: the ball stays still on a floor tilted less than this.")]
        [SerializeField, Range(0f, 0.2f)] float rollingResistance = 0.08f;

        const float MaxInertiaG = 2f;         // a jolt never exceeds twice the gravity
        const float VelocitySmoothing = 12f;  // 1/s, hand tracking is noisy at the frame rate
        const float AccelSmoothing = 6f;      // 1/s
        const float FloorCosine = 0.7f;       // a contact this much against gravity is a floor
        const float RestSpeed = 0.01f;        // m/s: slower than this, held by what it touches, the ball stops
        const float WakeFactor = 1.5f;        // a resting ball starts again only when pushed clearly harder

        Transform cube;
        Transform physicsRoot;
        Transform visualBall;
        Rigidbody body;
        BallContacts contacts;
        BallSounds sounds;
        Vector3 cellSize; // metres per cell on each axis (a box may have slightly unequal cells)
        float metresPerCell;

        Vector3 lastCubePosition;
        Vector3 cubeVelocity;
        Vector3 cubeAcceleration;
        bool hasLastPosition;
        Quaternion tilt = Quaternion.identity; // the cube's turn, smoothed when TiltSmoothing > 0
        bool hasTilt;
        bool resting; // held still by the floor and walls it leans on

        public bool IsReady => body != null;

        /// <summary>Position of the ball in cells, relative to the cube centre.</summary>
        public Vector3 LocalPosition => physicsRoot.InverseTransformPoint(body.position);

        public Rigidbody Body => body;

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

        /// <summary>0 while a camera tracks a real box: its measured motion is too noisy to shake the ball.</summary>
        public float InertiaScale { get => inertiaScale; set => inertiaScale = Mathf.Clamp01(value); }

        /// <summary>1/s; 0 follows the cube's turn at once (a hand-held virtual cube), more smooths a trembling tracked box.</summary>
        public float TiltSmoothing { get; set; }

        /// <summary>The ball's speed in metres per second at the real scale.</summary>
        public float Speed => body == null || body.isKinematic ? 0f : body.linearVelocity.magnitude * metresPerCell;

        public void Init(Transform cube, Transform physicsRoot, Transform visualBall, Rigidbody body, Vector3 cellSize,
            BallSounds sounds)
        {
            this.cube = cube;
            this.physicsRoot = physicsRoot;
            this.visualBall = visualBall;
            this.body = body;
            this.cellSize = cellSize;
            this.sounds = sounds;
            metresPerCell = (cellSize.x + cellSize.y + cellSize.z) / 3f;
            contacts = body.GetComponent<BallContacts>();
            contacts.Init(metresPerCell);
            ResetTracking();
        }

        /// <summary>Forgets the cube's motion, so a jump (placing it in front again) does not jolt the ball.</summary>
        public void ResetTracking()
        {
            hasLastPosition = false;
            hasTilt = false;
            resting = false;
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

        /// <summary>A point of the physics copy, in the cube's space in metres (where the visible ball is).</summary>
        public Vector3 ToCube(Vector3 physicsPoint) => Vector3.Scale(physicsRoot.InverseTransformPoint(physicsPoint), cellSize);

        /// <summary>A direction of the physics copy, in the cube's space.</summary>
        public Vector3 DirectionToCube(Vector3 physicsDirection) => Vector3.Scale(physicsDirection, cellSize).normalized;

        void Update()
        {
            if (!IsReady || Time.deltaTime <= 0f) return;
            var dt = Time.deltaTime;
            var position = cube.position;
            if (!hasLastPosition) { lastCubePosition = position; hasLastPosition = true; }
            else
            {
                var rawVelocity = (position - lastCubePosition) / dt;
                lastCubePosition = position;
                var previousVelocity = cubeVelocity;
                cubeVelocity = Vector3.Lerp(cubeVelocity, rawVelocity, 1f - Mathf.Exp(-VelocitySmoothing * dt));
                var rawAcceleration = (cubeVelocity - previousVelocity) / dt;
                cubeAcceleration = Vector3.Lerp(cubeAcceleration, rawAcceleration, 1f - Mathf.Exp(-AccelSmoothing * dt));
            }
            if (sounds != null) sounds.Roll(resting ? 0f : Speed, touching);
        }

        bool touching; // the ball touched something in the last physics step

        void FixedUpdate()
        {
            if (!IsReady) return;
            touching = contacts.IsTouching;
            if (Paused) { contacts.ClearContacts(); return; }
            var dt = Time.fixedDeltaTime;
            tilt = !hasTilt || TiltSmoothing <= 0f
                ? cube.rotation
                : Quaternion.Slerp(tilt, cube.rotation, 1f - Mathf.Exp(-TiltSmoothing * dt));
            hasTilt = true;

            var toCube = Quaternion.Inverse(tilt);
            var inertia = Vector3.ClampMagnitude(-cubeAcceleration * inertiaScale, MaxInertiaG * Physics.gravity.magnitude);
            // Metres per second squared in the world, cells per second squared in the physics copy
            var local = toCube * (Physics.gravity * gravityScale + inertia);
            var acceleration = new Vector3(local.x / cellSize.x, local.y / cellSize.y, local.z / cellSize.z);
            acceleration += RollingResistance(acceleration);
            body.AddForce(acceleration, ForceMode.Acceleration);
            contacts.ClearContacts(); // the next physics step collects them again
        }

        /// <summary>
        /// On a floor, a steady push against the motion. A slow ball leaning on a floor, or in a
        /// corner against walls, stays still unless what is left of the push is more than the
        /// resistance: it rests instead of creeping and shivering against the walls, and stays silent.
        /// </summary>
        Vector3 RollingResistance(Vector3 acceleration)
        {
            if (rollingResistance <= 0f || acceleration.sqrMagnitude < 1e-8f || !contacts.IsTouching)
            {
                resting = false;
                return Vector3.zero;
            }
            var limit = rollingResistance * acceleration.magnitude;
            var free = FreeAcceleration(acceleration, contacts.Normals);
            var slow = body.linearVelocity.magnitude * metresPerCell < RestSpeed;
            resting = (resting || slow) && free.magnitude <= limit * (resting ? WakeFactor : 1f);
            if (resting)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                return -acceleration; // what it leans on holds it
            }
            var floor = Vector3.zero;
            var down = acceleration.normalized;
            foreach (var n in contacts.Normals)
                if (Vector3.Dot(n, -down) > FloorCosine) { floor = n; break; }
            if (floor == Vector3.zero) return Vector3.zero;
            var velocity = body.linearVelocity - floor * Vector3.Dot(body.linearVelocity, floor);
            return velocity.sqrMagnitude > 1e-8f ? -velocity.normalized * limit : Vector3.zero;
        }

        /// <summary>The push left once the floor and walls the ball is pressed against take their part.</summary>
        public static Vector3 FreeAcceleration(Vector3 acceleration, System.Collections.Generic.IReadOnlyList<Vector3> normals)
        {
            var free = acceleration;
            // Twice, for a corner: taking one wall's part can push into the other
            for (var pass = 0; pass < 2; pass++)
                foreach (var n in normals)
                {
                    var into = Vector3.Dot(free, n);
                    if (into < 0f) free -= n * into;
                }
            return free;
        }

        void LateUpdate()
        {
            if (!IsReady) return;
            // The interpolated transform, not the body, so the ball moves smoothly between physics steps
            // Cells to metres per axis: the ball is a child of the cube, which is not stretched
            visualBall.localPosition = ToCube(body.transform.position);
            visualBall.localRotation = Quaternion.Inverse(physicsRoot.rotation) * body.transform.rotation;
        }
    }
}
