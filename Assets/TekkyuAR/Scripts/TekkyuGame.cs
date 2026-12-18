using System.Collections;
using TekkyuAR.Box;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace TekkyuAR
{
    /// <summary>
    /// TekkyuAR for XREAL AURA: a see-through cube holds a 3D maze and a steel ball. Grab the cube
    /// with one or both hands and turn it so the ball rolls to the glowing green goal.
    /// The clock starts when the ball leaves the start; the best time per stage is kept on the device.
    /// In box mode the maze fills a real box with ArUco markers on its faces, followed by the camera.
    /// Clearing a stage leads to the next: after the maze in the box come dioramas standing on the
    /// box, its base, with checkpoints to come back to after a fall.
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
        [Tooltip("Follows a real box (an IBoxTracker). Without one, only the virtual cube is offered.")]
        [SerializeField] MonoBehaviour boxTrackerSource;
        [Tooltip("Wanted cell size in a real box, metres; each side gets a whole number of cells.")]
        [SerializeField] float boxCellTarget = 0.038f; // a tissue box (226×116×52 mm) gets a one-layer 6×3 maze
        [SerializeField] float virtualInertia = 0.3f;

        const int PhysicsLayer = 2; // Ignore Raycast; the hand rays never reach the physics copy because it is far below
        static readonly Vector3 PhysicsOrigin = new Vector3(0f, -1000f, 0f);
        const float HudGap = 0.04f;       // metres above the cube
        const float HudDistance = 0.6f;   // box mode: the panel in front of the eyes...
        const float HudDrop = 0.22f;      // ...below them, under the box held at eye level
        const float PhysicsRate = 90f;    // steps per second, the display rate of the glasses
        const float BoxTiltSmoothing = 8f; // 1/s: a camera-tracked box trembles; the ball feels its turn smoothed
        const float MaxBallSpeed = 0.15f;  // m/s: a very heavy ball never races
        const string BestKeyPrefix = "TekkyuAR.Best.";

        enum State { Ready, Playing, Cleared }

        Camera head;
        Transform cube;
        Transform visualRoot;
        Transform physicsRoot;
        BallSimulation ball;
        BallSounds ballSounds;
        ImpactStars stars;
        TekkyuHud hud;
        PhysicsMaterial surface;
        XRGrabInteractable grab;
        Maze maze;          // the maze in the box (stage 1), else null
        StageLayout layout; // the stage being played
        int stage;
        int checkpoint = -1;
        State state;
        float elapsed;
        float total;        // over the stages cleared in a row
        Coroutine nextMaze;
        IBoxTracker tracker;
        const float MinLayers = 2f;
        Transform shownBall;
        MountCalibrator calibrator;
        BoxGuide fitGuide;
        int calibTarget = -1; // the corner the player is asked to touch, kept until it is touched   // over the real box while calibrating
        BoxGuide demoGuide;  // beside the panel while learning: shows how to turn the box
        const float DemoAbovePanel = 0.07f;      // metres
        const float DemoStepSeconds = 1.3f;
        static readonly Vector3 DemoSize = new Vector3(0.094f, 0.061f, 0.028f);
        // Face on, then tilted to show each edge face with it; then the back the same way
        static readonly Vector3[] DemoTurns =
        {
            new Vector3(0, 0, 0), new Vector3(40, 0, 0), new Vector3(0, 0, 0), new Vector3(0, 40, 0),
            new Vector3(0, 0, 0), new Vector3(-40, 0, 0), new Vector3(0, 0, 0), new Vector3(0, -40, 0),
            new Vector3(0, 180, 0), new Vector3(40, 180, 0), new Vector3(0, 180, 0), new Vector3(0, 220, 0),
            new Vector3(0, 180, 0), new Vector3(-40, 180, 0), new Vector3(0, 180, 0), new Vector3(0, 140, 0),
        };
        bool boxMode;
        Vector3 cellSize;

        bool BoxReady => boxMode && tracker.Model != null;

        void Awake()
        {
            Time.fixedDeltaTime = 1f / PhysicsRate;
            head = Camera.main
                ?? throw new System.InvalidOperationException("TekkyuAR needs the XR rig camera tagged MainCamera.");
            // A heavy steel ball: it grips and rolls, and barely bounces off a wall
            surface = new PhysicsMaterial("Tekkyu Steel")
            {
                dynamicFriction = 0.4f,
                staticFriction = 0.5f,
                bounciness = 0.08f,
                bounceCombine = PhysicsMaterialCombine.Minimum,
                frictionCombine = PhysicsMaterialCombine.Average,
            };
            CreateCube();
            stars = ImpactStars.Create(cube, materials.star);
            physicsRoot = new GameObject("Maze Physics") { layer = PhysicsLayer }.transform;
            physicsRoot.position = PhysicsOrigin;
            gameObject.AddComponent<HiddenHands>();
            ball = gameObject.AddComponent<BallSimulation>();
            tracker = boxTrackerSource as IBoxTracker;
            if (tracker != null)
            {
                calibrator = gameObject.AddComponent<MountCalibrator>();
                tracker.ModelLearned += _ => { if (boxMode) BuildMaze(); };
                boxMode = true;
            }
            hud = TekkyuHud.Create(font, head, new (string, UnityAction)[]
            {
                ("New", NewMaze), ("Reset", ResetBall), ("", ThirdButton), ("", FourthButton), ("", LensButton), ("", ToggleMode), ("Quit", QuitButton),
            });
            fitGuide = BoxGuide.Create("Calibration Box", cube, materials.edge);
            demoGuide = BoxGuide.Create("How To Turn The Box", null, materials.edge);
            demoGuide.SetSize(DemoSize);
            demoGuide.ClearCorners();
            fitGuide.gameObject.SetActive(false);
            demoGuide.gameObject.SetActive(false);
            ApplyMode();
        }

        IEnumerator Start()
        {
            // The head pose arrives a few frames after the session starts
            for (var i = 0; i < 30 && head.transform.localPosition == Vector3.zero; i++) yield return null;
            if (!boxMode) PlaceInFront();
        }

        void Update()
        {
            if (boxMode) FollowBox();
            ShowMode();
            if (layout == null || !ball.IsReady) return;
            AnimateGoal();
            if (state == State.Playing && !ball.Paused) elapsed += Time.deltaTime;
            hud.SetTime(elapsed);
        }

        /// <summary>
        /// What the box is doing now. Only Play moves the ball and the clock: the box is turned around
        /// while learning and while calibrating, and the ball must not roll off then.
        /// </summary>
        enum BoxStep { Play, Learn, Calibrate, Lens, Lost }

        const int LearnButtonIndex = 2, CalibButtonIndex = 3, LensButtonIndex = 4, ModeButtonIndex = 5;
        const float LensMessageSeconds = 8f;
        float lensMessageUntil = -1f;
        bool wasMeasuringLens;

        BoxStep CurrentStep()
        {
            if (!boxMode) return BoxStep.Play;
            if (tracker.IsMeasuringLens) return BoxStep.Lens;
            if (tracker.Model == null) return BoxStep.Learn;
            if (calibrator.IsActive) return BoxStep.Calibrate;
            return tracker.IsTracking ? BoxStep.Play : BoxStep.Lost;
        }

        /// <summary>Lights the button of the running mode, names the mode on the panel and pauses the ball.</summary>
        void ShowMode()
        {
            var step = CurrentStep();
            if (ball.IsReady) ball.Paused = step != BoxStep.Play;
            hud.SetButtonActive(LearnButtonIndex, boxMode && step == BoxStep.Learn);
            hud.SetButtonActive(CalibButtonIndex, boxMode && step == BoxStep.Calibrate);
            hud.SetButtonActive(LensButtonIndex, boxMode && step == BoxStep.Lens);
            demoGuide.gameObject.SetActive(boxMode && step == BoxStep.Learn);
            if (!boxMode) { fitGuide.gameObject.SetActive(false); return; }
            hud.SetButtonLabel(CalibButtonIndex, step == BoxStep.Calibrate ? "Stop" : "Calib");
            hud.SetButtonLabel(LensButtonIndex, step == BoxStep.Lens ? "Stop" : "Lens");
            if (step == BoxStep.Learn) TurnDemo();
        }

        /// <summary>The small wire box above the panel turns through the views the camera needs.</summary>
        void TurnDemo()
        {
            var t = Time.time / DemoStepSeconds;
            var from = DemoTurns[(int)t % DemoTurns.Length];
            var to = DemoTurns[((int)t + 1) % DemoTurns.Length];
            var blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - Mathf.Floor(t)) * 2f)); // turn, then hold
            var turn = Quaternion.Slerp(Quaternion.Euler(from), Quaternion.Euler(to), blend);
            var panel = hud.transform;
            var position = panel.position + Vector3.up * (TekkyuHud.HalfHeightMetres + DemoAbovePanel);
            var away = position - head.transform.position; // its -z face looks at the player
            demoGuide.transform.SetPositionAndRotation(position, Quaternion.LookRotation(away, Vector3.up) * turn);
        }

        /// <summary>
        /// The untouched corner easiest for the right index finger: on the right of the box and on the near side,
        /// as the eyes see it now.
        /// </summary>
        int PickCorner()
        {
            var best = float.MinValue;
            var pick = -1;
            for (var i = 0; i < 8; i++)
            {
                if (calibrator.IsTouched(i)) continue;
                var seen = head.transform.InverseTransformPoint(cube.TransformPoint(BoxGuide.Corner(tracker.Model.size, i)));
                var score = seen.x - seen.z; // right of the eyes, and close to them
                if (score > best) { best = score; pick = i; }
            }
            return pick;
        }

        /// <summary>While calibrating: the wire box over the real one, its next corner to touch marked.</summary>
        void ShowCalibrationBox()
        {
            fitGuide.SetSize(tracker.Model.size);
            // The target stays on the same corner of the box until it is touched: picked again every frame,
            // it jumped to another corner whenever the box turned
            if (calibTarget < 0 || calibrator.IsTouched(calibTarget)) calibTarget = PickCorner();
            var target = calibrator.HeldCorner >= 0 ? calibrator.HeldCorner : calibTarget;
            fitGuide.MarkCorners(calibrator.IsTouched, target, calibrator.HeldCorner >= 0 ? calibrator.HoldProgress : 0f);
        }

        /// <summary>Box mode: the maze sits in the real box; the clock starts when the ball leaves the start.</summary>
        void FollowBox()
        {
            // How the lens measurement ended stays on the panel for a while
            if (wasMeasuringLens && !tracker.IsMeasuringLens) lensMessageUntil = Time.time + LensMessageSeconds;
            wasMeasuringLens = tracker.IsMeasuringLens;
            if (tracker.IsMeasuringLens)
            {
                // The maze and the wire boxes would cover the sheet
                visualRoot.gameObject.SetActive(false);
                if (shownBall != null) shownBall.gameObject.SetActive(false);
                fitGuide.gameObject.SetActive(false);
                hud.SetStatus($"LENS {tracker.LensStatus}");
                return;
            }
            if (Time.time < lensMessageUntil) hud.SetStatus(tracker.LensStatus);
            if (tracker.Model == null)
            {
                fitGuide.gameObject.SetActive(false);
                var (faces, markers) = tracker.LearningProgress;
                Say($"LEARN {faces}/{BoxModelBuilder.FaceCount}: {tracker.LearningHint}");
                return;
            }
            // While calibrating, the maze would hide the corners: a wire box of the same size stands in for it
            var showMaze = tracker.HasPose && !calibrator.IsActive;
            visualRoot.gameObject.SetActive(showMaze);
            if (shownBall != null) shownBall.gameObject.SetActive(showMaze);
            fitGuide.gameObject.SetActive(tracker.HasPose && calibrator.IsActive);
            if (!tracker.HasPose) { Say("Show the box's markers to the camera"); return; }
            var pose = tracker.BoxInWorld;
            cube.SetPositionAndRotation(pose.position, pose.rotation);
            if (calibrator.IsActive) ShowCalibrationBox();
            if (calibrator.IsActive) Say($"CALIB: touch the orange corner, hold ({calibrator.Count}/{MountCalibrator.Touches})");
            else if (calibrator.Failed) Say(calibrator.Status);
            else if (!tracker.IsTracking) Say("Paused: show the box's markers to the camera");
            else if (state == State.Ready) Say(StageMessage("Tilt the box to roll the ball"));
            if (state == State.Ready && tracker.IsTracking && layout != null && ball.IsReady
                && layout.HasLeftStart(ball.LocalPosition))
            {
                state = State.Playing;
                Say("Roll the ball to the green goal");
            }
        }

        /// <summary>A box-mode status, unless the end of a lens measurement is still being shown.</summary>
        void Say(string text)
        {
            if (Time.time >= lensMessageUntil) hud.SetStatus(text);
        }

        /// <summary>"STAGE 2/3: Pyramid - ...": the panel says where the player is.</summary>
        string StageMessage(string text) => $"STAGE {stage + 1}/{Stages.Count}: {Stages.Name(stage)} - {text}";

        // Checked at every physics step: a ball falling through the goal cell is there for only a few steps
        void FixedUpdate()
        {
            if (layout == null || !ball.IsReady || ball.Paused) return;
            var local = ball.LocalPosition;
            if (layout.HasFallen(local, checkpoint)) { Respawn(); return; }
            var reached = layout.CheckpointReached(local, checkpoint);
            if (reached != checkpoint)
            {
                checkpoint = reached;
                LightCheckpoints();
                hud.SetStatus("Checkpoint!");
                Debug.Log($"[TekkyuAR] Checkpoint {checkpoint + 1}/{layout.Checkpoints.Count}");
            }
            if (state != State.Cleared && layout.IsAtGoal(local)) Clear();
        }

        /// <summary>A fallen ball comes back on the last checkpoint it reached; the clock goes on.</summary>
        void Respawn()
        {
            ball.Teleport(layout.RespawnCentre(checkpoint));
            hud.SetStatus(checkpoint >= 0 ? "Fell! Back to the checkpoint" : "Fell! Back to the start");
            Debug.Log($"[TekkyuAR] Fell; back to checkpoint {checkpoint + 1}");
        }

        /// <summary>The checkpoints reached turn white; the ones ahead stay cyan.</summary>
        void LightCheckpoints()
        {
            for (var i = 0; i < layout.CheckpointMarkers.Count; i++)
                layout.CheckpointMarkers[i].sharedMaterial = i <= checkpoint ? materials.edge : materials.wallEdge;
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
            maze = null;
            layout = null;
            if (shownBall != null) { Destroy(shownBall.gameObject); shownBall = null; }
            if (boxMode) hud.FollowHead(HudDistance, HudDrop); // also while the box is not learned yet
            if (boxMode && tracker.Model == null) return; // the maze appears once the box is learned

            var extent = boxMode ? tracker.Model.size : Vector3.one * cubeEdge;
            if (Stages.IsDiorama(stage)) BuildDiorama(extent);
            else BuildBoxMaze(extent);

            // Cells may differ a little per axis; the ball stays round, 18 mm across in the thinnest cell
            var thinnest = Mathf.Min(cellSize.x, cellSize.y, cellSize.z);
            var visualBall = CreateVisualBall(layout.BallRadius * 2f * thinnest);
            var body = CreatePhysicsBall(layout.BallRadius, MaxBallSpeed / thinnest);
            ball.Init(cube, physicsRoot, visualBall, body, cellSize, ballSounds);
            body.GetComponent<BallContacts>().Hit += OnBallHit;
            ResetBall();
            hud.SetBest(LoadBest());
            PlaceHud(extent);
        }

        /// <summary>Stage 1: the maze fills the box, in cells.</summary>
        void BuildBoxMaze(Vector3 extent)
        {
            var dimensions = boxMode ? BoxDimensions(extent, CellTarget(extent, boxCellTarget)) : Vector3Int.one * mazeSize;
            cellSize = new Vector3(extent.x / dimensions.x, extent.y / dimensions.y, extent.z / dimensions.z);
            maze = Maze.Generate(dimensions, System.Environment.TickCount);
            visualRoot.localScale = cellSize;
            var goal = MazeCube.BuildVisual(maze, visualRoot, materials);
            MazeCube.BuildPhysics(maze, physicsRoot, surface, PhysicsLayer);
            layout = Stages.InTheBox(maze, MazeCube.BallRadiusCells(cellSize), goal);
            Debug.Log($"[TekkyuAR] Stage 1: maze {DimensionsLabel()} in {extent * 100f:F1} cm, path {maze.PathLength} cells, goal {maze.Goal}");
        }

        /// <summary>The later stages stand on the box, in centimetres.</summary>
        void BuildDiorama(Vector3 extent)
        {
            cellSize = Vector3.one * Stages.UnitMetres;
            visualRoot.localScale = cellSize;
            var diorama = new Diorama(visualRoot, physicsRoot, surface, PhysicsLayer);
            var boxCm = extent / Stages.UnitMetres;
            layout = stage == 1
                ? Stages.OnTheLid(diorama, boxCm, System.Environment.TickCount, materials)
                : Stages.Pyramid(diorama, boxCm, materials);
            Debug.Log($"[TekkyuAR] Stage {stage + 1}: {layout.Name} on {boxCm:F1} cm, {layout.Checkpoints.Count} checkpoints");
        }

        /// <summary>
        /// The ball hangs from the cube itself, not from the maze: the maze is stretched per axis when its
        /// cells are not cubes, and a rolling sphere under a stretched parent would turn into a skewed ellipsoid.
        /// </summary>
        Transform CreateVisualBall(float diameter)
        {
            if (shownBall != null) Destroy(shownBall.gameObject);
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Ball";
            DestroyImmediate(go.GetComponent<Collider>()); // only the cube's own collider is grabbed
            go.transform.SetParent(cube, false);
            go.transform.localScale = Vector3.one * diameter;
            shownBall = go.transform;
            go.GetComponent<MeshRenderer>().sharedMaterial = materials.ball;
            ballSounds = BallSounds.Create(go);
            return go.transform;
        }

        /// <param name="radius">In cells.</param>
        /// <param name="maxSpeed">In cells per second.</param>
        Rigidbody CreatePhysicsBall(float radius, float maxSpeed)
        {
            var go = new GameObject("Ball Body") { layer = PhysicsLayer };
            go.transform.SetParent(physicsRoot, false);
            var sphere = go.AddComponent<SphereCollider>();
            sphere.radius = radius;
            sphere.sharedMaterial = surface;
            var body = go.AddComponent<Rigidbody>();
            body.useGravity = false; // gravity comes from the cube's frame
            body.mass = 0.024f;      // 18 mm of steel; it plays as a ball of a ton, slow to start and to turn
            body.linearDamping = 1.5f;
            body.angularDamping = 1.5f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.maxLinearVelocity = maxSpeed;
            go.AddComponent<BallContacts>();
            return body;
        }

        /// <summary>The ball struck a wall: a knock, and stars out of the wall where it struck.</summary>
        void OnBallHit(Vector3 point, Vector3 normal, float speed)
        {
            if (ball.Paused) return;
            ballSounds.Knock(speed);
            stars.Burst(ball.ToCube(point), ball.DirectionToCube(normal), speed);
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
            total += elapsed;
            var best = LoadBest();
            var isBest = !best.HasValue || elapsed < best.Value;
            if (isBest)
            {
                PlayerPrefs.SetFloat(BestKey(), elapsed);
                PlayerPrefs.Save();
                hud.SetBest(elapsed);
            }
            hud.SetStatus(isBest ? $"GOAL!  NEW BEST {TekkyuHud.FormatTime(elapsed)}" : $"GOAL!  {TekkyuHud.FormatTime(elapsed)}");
            Debug.Log($"[TekkyuAR] Stage {stage + 1} goal in {elapsed:F2}s (best {(isBest ? elapsed : best.Value):F2}s)");
            nextMaze = StartCoroutine(NextStageLater());
        }

        /// <summary>On to the next stage; after the last, the total time, then the first stage again.</summary>
        IEnumerator NextStageLater()
        {
            yield return new WaitForSeconds(nextMazeDelay);
            if (stage + 1 >= Stages.Count)
            {
                hud.SetStatus($"ALL CLEAR!  TOTAL {TekkyuHud.FormatTime(total)}");
                Debug.Log($"[TekkyuAR] All clear in {total:F2}s");
                yield return new WaitForSeconds(nextMazeDelay * 2f);
                total = 0f;
            }
            stage = (stage + 1) % Stages.Count;
            nextMaze = null;
            BuildMaze();
        }

        /// <summary>From the first stage again, with a new maze.</summary>
        void NewMaze()
        {
            stage = 0;
            total = 0f;
            BuildMaze();
            Debug.Log("[TekkyuAR] Button: New");
        }

        void ResetBall()
        {
            if (nextMaze != null) { StopCoroutine(nextMaze); nextMaze = null; }
            if (layout == null) return;
            ball.Teleport(layout.RespawnCentre(-1));
            checkpoint = -1;
            LightCheckpoints();
            elapsed = 0f;
            state = State.Ready;
            hud.SetTime(0f);
            hud.SetStatus(StageMessage(boxMode ? "Tilt the box to roll the ball" : "Grab the cube and turn it"));
        }

        void CycleSize()
        {
            mazeSize = mazeSize >= 5 ? Maze.MinSize + 1 : mazeSize + 1;
            BuildMaze();
            hud.SetButtonLabel(LearnButtonIndex, DimensionsLabel());
        }

        // Virtual cube: size / move it here. Real box: learn it again / calibrate the camera.
        void ThirdButton()
        {
            if (!boxMode) { CycleSize(); return; }
            calibrator.Cancel();
            tracker.StopLensMeasurement();
            tracker.ForgetModel();
            BuildMaze();
            Debug.Log("[TekkyuAR] Button: Learn");
        }

        void FourthButton()
        {
            if (!boxMode) { PlaceInFront(); return; }
            // The same button starts and stops calibration
            if (calibrator.IsActive)
            {
                calibrator.Cancel();
                hud.SetStatus("Calibration stopped");
                Debug.Log("[TekkyuAR] Button: Calib stop");
                return;
            }
            if (tracker.Model == null) { hud.SetStatus("Learn the box first"); return; }
            tracker.StopLensMeasurement();
            calibTarget = -1;
            calibrator.Begin(tracker);
            Debug.Log("[TekkyuAR] Button: Calib start");
        }

        const float QuitConfirmSeconds = 3f;
        float quitArmedUntil = -1f;

        /// <summary>Quits on a second press within a few seconds, so a stray ray does not end the game.</summary>
        void QuitButton()
        {
            if (Time.unscaledTime < quitArmedUntil)
            {
                Debug.Log("[TekkyuAR] Button: Quit");
                Application.Quit();
                return;
            }
            quitArmedUntil = Time.unscaledTime + QuitConfirmSeconds;
            hud.SetStatus("Press Quit again to exit");
        }

        /// <summary>Measures the lens with the printed board; the same button stops it.</summary>
        void LensButton()
        {
            if (!boxMode) return;
            if (tracker.IsMeasuringLens)
            {
                tracker.StopLensMeasurement();
                Debug.Log("[TekkyuAR] Button: Lens stop");
                return;
            }
            calibrator.Cancel();
            lensMessageUntil = -1f;
            tracker.StartLensMeasurement();
            Debug.Log("[TekkyuAR] Button: Lens start");
        }

        void ToggleMode()
        {
            if (tracker == null) return;
            boxMode = !boxMode;
            calibrator.Cancel();
            tracker.StopLensMeasurement();
            ApplyMode();
            if (!boxMode) PlaceInFront();
        }

        void PlaceHud(Vector3 extent)
        {
            // A held box moves and drops out of sight: its panel stays in front of the eyes instead
            if (boxMode) hud.FollowHead(HudDistance, HudDrop);
            else hud.Follow(cube, Mathf.Max(extent.x, extent.y, extent.z) * 0.5f + layout.HeightAboveBox + HudGap
                + TekkyuHud.HalfHeightMetres);
        }

        void ApplyMode()
        {
            grab.enabled = !boxMode;
            visualRoot.gameObject.SetActive(!boxMode || tracker.HasPose);
            if (shownBall != null) shownBall.gameObject.SetActive(!boxMode || tracker.HasPose);
            // A camera-tracked box jitters; its measured acceleration would shake the ball, its turn would shiver it
            ball.InertiaScale = boxMode ? 0f : virtualInertia;
            ball.TiltSmoothing = boxMode ? BoxTiltSmoothing : 0f;
            BuildMaze();
            hud.SetButtonLabel(LearnButtonIndex, boxMode ? "Learn" : DimensionsLabel());
            hud.SetButtonLabel(CalibButtonIndex, boxMode ? "Calib" : "Here");
            hud.SetButtonLabel(LensButtonIndex, boxMode ? "Lens" : "");
            hud.SetButtonLabel(ModeButtonIndex, tracker == null ? "" : boxMode ? "Cube" : "Box");
        }

        /// <summary>Whole cells on each side of a box, each close to the wanted size.</summary>
        /// <summary>A big box gets bigger cells: no more than two layers through its thinnest side.</summary>
        public static float CellTarget(Vector3 size, float smallest) =>
            Mathf.Max(smallest, Mathf.Min(size.x, size.y, size.z) / MinLayers);

        public static Vector3Int BoxDimensions(Vector3 size, float cellTarget)
        {
            var d = Vector3Int.one;
            for (var k = 0; k < 3; k++)
                d[k] = Mathf.Clamp(Mathf.RoundToInt(size[k] / cellTarget), 1, Maze.MaxCellsPerAxis);
            if (d.x * d.y * d.z < 2)
            {
                var longest = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
                d[longest] = 2;
            }
            return d;
        }

        /// <summary>Puts the cube in front of the eyes, a little below them, square to the view.</summary>
        void PlaceInFront()
        {
            if (boxMode || grab.isSelected) return;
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
            if (layout.GoalMarker == null) return;
            var speed = state == State.Cleared ? 12f : 3f;
            var pulse = 1f + 0.15f * Mathf.Sin(Time.time * speed);
            layout.GoalMarker.localScale = MazeCube.RoundIn(cellSize) * (layout.GoalMarkerSize * pulse);
        }

        string DimensionsLabel()
        {
            var d = maze != null ? maze.Dimensions : Vector3Int.one * mazeSize;
            return $"{d.x}x{d.y}x{d.z}";
        }

        // Cubes keep their old keys ("3"); boxes are kept by their cells, sorted so the box's turn does not matter
        string BestKey()
        {
            if (maze == null) return $"{BestKeyPrefix}Stage{stage + 1}.{(boxMode ? "Box" : "Cube")}";
            var d = maze.Dimensions;
            if (d.x == d.y && d.y == d.z) return BestKeyPrefix + d.x;
            var sorted = new[] { d.x, d.y, d.z };
            System.Array.Sort(sorted);
            return $"{BestKeyPrefix}{sorted[0]}x{sorted[1]}x{sorted[2]}";
        }
        float? LoadBest() => PlayerPrefs.HasKey(BestKey()) ? PlayerPrefs.GetFloat(BestKey()) : (float?)null;

        static void DestroyChildren(Transform root)
        {
            for (var i = root.childCount - 1; i >= 0; i--) Destroy(root.GetChild(i).gameObject);
        }
    }
}
