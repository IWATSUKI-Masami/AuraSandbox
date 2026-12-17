using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace TekkyuAR
{
    /// <summary>
    /// TekkyuAR for XREAL AURA: a see-through cube holds a 3D maze and a steel ball. Grab the cube
    /// with one or both hands and turn it so the ball rolls from the blue start to the green goal.
    /// The clock starts at the first grab; the best time per maze size is kept on the device.
    /// </summary>
    public sealed class TekkyuGame : MonoBehaviour
    {
        [SerializeField] MazeMaterials materials = new MazeMaterials();
        [SerializeField] Font font;
        [SerializeField, Range(Maze.MinSize, 5)] int mazeSize = 3;
        [Tooltip("Edge of the cube in metres; the cells shrink when the maze grows.")]
        [SerializeField] float cubeEdge = 0.2f;
        [SerializeField] float placeDistance = 0.5f;
        [SerializeField] float placeDrop = 0.08f;
        [SerializeField] float nextMazeDelay = 3f;

        const int PhysicsLayer = 2; // Ignore Raycast; the hand rays never reach the physics copy because it is far below
        static readonly Vector3 PhysicsOrigin = new Vector3(0f, -1000f, 0f);
        const float HudGap = 0.04f;       // metres above the cube
        const float PhysicsRate = 90f;    // steps per second, the display rate of the glasses
        const string BestKeyPrefix = "TekkyuAR.Best.";

        enum State { Ready, Playing, Cleared }

        Camera head;
        Transform cube;
        Transform visualRoot;
        Transform physicsRoot;
        Transform goalMarker;
        BallSimulation ball;
        TekkyuHud hud;
        PhysicsMaterial surface;
        XRGrabInteractable grab;
        Maze maze;
        State state;
        float elapsed;
        Coroutine nextMaze;

        float CellSize => cubeEdge / mazeSize;

        void Awake()
        {
            Time.fixedDeltaTime = 1f / PhysicsRate;
            head = Camera.main
                ?? throw new System.InvalidOperationException("TekkyuAR needs the XR rig camera tagged MainCamera.");
            surface = new PhysicsMaterial("Tekkyu Steel")
            {
                dynamicFriction = 0.25f,
                staticFriction = 0.25f,
                bounciness = 0.3f,
                bounceCombine = PhysicsMaterialCombine.Average,
                frictionCombine = PhysicsMaterialCombine.Average,
            };
            CreateCube();
            physicsRoot = new GameObject("Maze Physics") { layer = PhysicsLayer }.transform;
            physicsRoot.position = PhysicsOrigin;
            ball = gameObject.AddComponent<BallSimulation>();
            hud = TekkyuHud.Create(font, head, new (string, UnityAction)[]
            {
                ("New", NewMaze), ("Reset", ResetBall), (SizeLabel(), CycleSize), ("Here", PlaceInFront),
            });
            hud.Follow(cube, cubeEdge * 0.5f + HudGap + TekkyuHud.HalfHeightMetres);
            BuildMaze();
        }

        IEnumerator Start()
        {
            // The head pose arrives a few frames after the session starts
            for (var i = 0; i < 30 && head.transform.localPosition == Vector3.zero; i++) yield return null;
            PlaceInFront();
        }

        void Update()
        {
            if (maze == null || !ball.IsReady) return;
            AnimateGoal();
            if (state == State.Playing) elapsed += Time.deltaTime;
            hud.SetTime(elapsed);

        }

        // Checked at every physics step: a ball falling through the goal cell is there for only a few steps
        void FixedUpdate()
        {
            if (maze == null || !ball.IsReady) return;
            var local = ball.LocalPosition;
            if (Escaped(local)) { Debug.LogWarning("[TekkyuAR] The ball left the maze; back to the start."); ResetBall(); return; }
            if (state != State.Cleared && MazeCube.CellAt(maze, local) == maze.Goal) Clear();
        }

        void CreateCube()
        {
            var go = new GameObject("Maze Cube");
            cube = go.transform;
            var box = go.AddComponent<BoxCollider>();
            box.size = Vector3.one * cubeEdge * 1.1f;
            var body = go.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            // Added before the interactable, so it uses this transformer: two hands turn the cube, never scale it
            var transformer = go.AddComponent<XRGeneralGrabTransformer>();
            transformer.allowTwoHandedScaling = false;
            grab = go.AddComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.throwOnDetach = false;
            grab.useDynamicAttach = true; // held where the hand took it, so it turns around the hand
            grab.selectMode = InteractableSelectMode.Multiple;
            grab.selectEntered.AddListener(OnGrabbed);

            visualRoot = new GameObject("Visual").transform;
            visualRoot.SetParent(cube, false);
        }

        void BuildMaze()
        {
            if (nextMaze != null) { StopCoroutine(nextMaze); nextMaze = null; }
            DestroyChildren(visualRoot);
            DestroyChildren(physicsRoot);

            maze = Maze.Generate(mazeSize, System.Environment.TickCount);
            visualRoot.localScale = Vector3.one * CellSize;
            goalMarker = MazeCube.BuildVisual(maze, visualRoot, materials);
            MazeCube.BuildPhysics(maze, physicsRoot, surface, PhysicsLayer);

            var visualBall = CreateVisualBall();
            var body = CreatePhysicsBall();
            ball.Init(cube, physicsRoot, visualBall, body, CellSize);
            body.GetComponent<ImpactSound>().Init(visualBall.GetComponent<AudioSource>(), CellSize);
            ResetBall();
            hud.SetBest(LoadBest());
            hud.SetButtonLabel(2, SizeLabel());
            Debug.Log($"[TekkyuAR] New maze {mazeSize}^3, path {maze.PathLength} cells, goal {maze.Goal}");
        }

        Transform CreateVisualBall()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Ball";
            DestroyImmediate(go.GetComponent<Collider>()); // only the cube's own collider is grabbed
            go.transform.SetParent(visualRoot, false);
            go.transform.localScale = Vector3.one * (MazeCube.BallRadius * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = materials.ball;
            var audio = go.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 1f;
            audio.minDistance = 0.3f;
            return go.transform;
        }

        Rigidbody CreatePhysicsBall()
        {
            var go = new GameObject("Ball Body") { layer = PhysicsLayer };
            go.transform.SetParent(physicsRoot, false);
            var sphere = go.AddComponent<SphereCollider>();
            sphere.radius = MazeCube.BallRadius;
            sphere.sharedMaterial = surface;
            var body = go.AddComponent<Rigidbody>();
            body.useGravity = false; // gravity comes from the cube's frame
            body.mass = 1f;
            body.linearDamping = 0.15f;
            body.angularDamping = 0.3f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.maxLinearVelocity = 30f;
            go.AddComponent<ImpactSound>();
            return body;
        }

        void OnGrabbed(SelectEnterEventArgs args)
        {
            Debug.Log($"[TekkyuAR] grabbed by {args.interactorObject.transform.name}");
            if (state != State.Ready) return;
            state = State.Playing;
            hud.SetStatus("Roll the ball to the green goal");
        }

        void Clear()
        {
            state = State.Cleared;
            var best = LoadBest();
            var isBest = !best.HasValue || elapsed < best.Value;
            if (isBest)
            {
                PlayerPrefs.SetFloat(BestKey(), elapsed);
                PlayerPrefs.Save();
                hud.SetBest(elapsed);
            }
            hud.SetStatus(isBest ? $"GOAL!  NEW BEST {TekkyuHud.FormatTime(elapsed)}" : $"GOAL!  {TekkyuHud.FormatTime(elapsed)}");
            Debug.Log($"[TekkyuAR] Goal in {elapsed:F2}s (best {(isBest ? elapsed : best.Value):F2}s)");
            nextMaze = StartCoroutine(NextMazeLater());
        }

        IEnumerator NextMazeLater()
        {
            yield return new WaitForSeconds(nextMazeDelay);
            nextMaze = null;
            BuildMaze();
        }

        void NewMaze() => BuildMaze();

        void ResetBall()
        {
            if (nextMaze != null) { StopCoroutine(nextMaze); nextMaze = null; }
            ball.Teleport(MazeCube.CellCenter(maze, maze.Start));
            elapsed = 0f;
            state = State.Ready;
            hud.SetTime(0f);
            hud.SetStatus("Grab the cube and turn it");
        }

        void CycleSize()
        {
            mazeSize = mazeSize >= 5 ? Maze.MinSize + 1 : mazeSize + 1;
            BuildMaze();
        }

        /// <summary>Puts the cube in front of the eyes, a little below them, square to the view.</summary>
        void PlaceInFront()
        {
            if (grab.isSelected) return;
            var forward = head.transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 1e-4f ? forward.normalized : Vector3.forward;
            cube.SetPositionAndRotation(
                head.transform.position + forward * placeDistance + Vector3.down * placeDrop,
                Quaternion.LookRotation(forward, Vector3.up));
            ball.ResetTracking(); // a jump is not a shake
        }

        void AnimateGoal()
        {
            if (goalMarker == null) return;
            var speed = state == State.Cleared ? 12f : 3f;
            var pulse = 1f + 0.15f * Mathf.Sin(Time.time * speed);
            goalMarker.localScale = Vector3.one * (0.6f * pulse);
        }

        bool Escaped(Vector3 local) =>
            Mathf.Abs(local.x) > mazeSize * 0.5f + 0.5f
            || Mathf.Abs(local.y) > mazeSize * 0.5f + 0.5f
            || Mathf.Abs(local.z) > mazeSize * 0.5f + 0.5f;

        string SizeLabel() => $"{mazeSize}x{mazeSize}x{mazeSize}";
        string BestKey() => BestKeyPrefix + mazeSize;
        float? LoadBest() => PlayerPrefs.HasKey(BestKey()) ? PlayerPrefs.GetFloat(BestKey()) : (float?)null;

        static void DestroyChildren(Transform root)
        {
            for (var i = root.childCount - 1; i >= 0; i--) Destroy(root.GetChild(i).gameObject);
        }
    }
}
