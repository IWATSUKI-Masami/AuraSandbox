using System;
using System.Collections.Generic;
using System.Linq;
using OpenCVForUnity.CoreModule;
using OpenCVForUnity.GeometryModule;
using OpenCVForUnity.ImgprocModule;
using OpenCVForUnity.ObjdetectModule;
using OpenCVForUnity.UnityIntegration;
using TekkyuAR.Box;
using UnityEngine;
using UnityEngine.Android;

namespace TekkyuAR.Vision
{
    /// <summary>
    /// Follows a real box with ArUco markers on its faces through the glasses' front camera
    /// (WebCamTexture = Camera2, 1280×720). While learning, it links the markers seen together into
    /// a box model; afterwards it fits the box pose to every visible marker corner at once
    /// (solvePnP), and places it in the world with the head pose of the moment the frame was taken.
    /// </summary>
    [DefaultExecutionOrder(-50)] // the game places the maze from this frame's pose
    public sealed class ArucoBoxTracker : MonoBehaviour, IBoxTracker
    {
        [Tooltip("Side of the printed black square, metres. Must match the printed sheet.")]
        [SerializeField] float markerLength = 0.02f; // small enough for the 28 mm sides of a business-card box
        [SerializeField] int requestedWidth = 1280;
        [SerializeField] int requestedHeight = 720;
        [Tooltip("Focal length over image width. AURA's camera: 2.4 mm lens on a 3.2 mm wide sensor.")]
        [SerializeField] float focalOverWidth = 0.75f;
        [Tooltip("Seconds between the moment a frame is taken and the moment it arrives.")]
        [SerializeField] float frameLatency = 0.05f;
        [Tooltip("How fast the shown box follows the measured one (1/s). Higher is snappier, lower is steadier.")]
        [SerializeField] float smoothing = 25f;
        [SerializeField] float lostAfter = 0.3f;
        [SerializeField] float maxReprojectionError = 4f; // pixels
        [Tooltip("Every 5 s, writes the camera image to persistentDataPath/tekkyu_camera.jpg (for checking what the camera sees).")]
        [SerializeField] bool saveSnapshots = false; // debug: writes the camera image every few seconds

        const string ModelKey = "TekkyuAR.BoxModel";
        const float MinMarkerDiagonal = 35f; // pixels: a side of about 25 px
        const string MountKey = "TekkyuAR.CameraMount";
        const string LensKey = "TekkyuAR.Lens";

        WebCamTexture webcam;
        Color32[] pixels;
        Mat rgba, gray, cameraMatrix;
        MatOfDouble distortion;
        CameraIntrinsics intrinsics;
        CameraIntrinsics? savedLens;
        LensCalibrator lens;
        ArucoDetector detector;
        readonly List<Mat> corners = new List<Mat>();
        readonly Mat ids = new Mat();
        readonly float[] cornerBuffer = new float[8];
        int[] idBuffer = new int[64];

        Transform head;
        readonly PoseHistory headHistory = new PoseHistory();
        BoxModelBuilder builder;
        Pose rawWorld = Pose.identity;
        Pose shownWorld = Pose.identity;
        (int faces, int markers) progress;
        bool hasPose;
        float lastSeen = -1f;
        Pose latestBoxInCamera, latestHead;
        float latestTime = -1f;
        Mat rvecGuess, tvecGuess;
        bool hasGuess;
        float statsTime; int statsFrames; double statsMs;
        float lastMarkerTime = -1f;

        public BoxModel Model { get; private set; }
        // A box made by the fixed layout needs no learning: its markers switch to it as soon as one is seen
        static readonly BoxModel PresetModel = BoxLayout.Tissue.ToModel();
        static readonly HashSet<int> PresetIds = new HashSet<int>(BoxLayout.Tissue.Ids);
        BoxModel learnedModel; // the model learned for any other box, kept while the preset box is in use
        public bool IsTracking => hasPose && Time.time - lastSeen < lostAfter;
        public bool HasPose => hasPose;
        public string LearningHint { get; private set; } = "Bring the box to eye level, 30-40 cm";
        public Pose BoxInWorld => shownWorld;
        public bool IsLearning => builder != null;
        public (int faces, int markers) LearningProgress => builder == null ? (0, 0) : progress;
        /// <summary>Kept on the device: setting it (after a calibration) saves it.</summary>
        public CameraMount Mount
        {
            get => mount;
            set
            {
                mount = value;
                PlayerPrefs.SetString(MountKey, JsonUtility.ToJson(value));
                PlayerPrefs.Save();
                Debug.Log($"[TekkyuAR] Camera mount {value.position * 100f:F1} cm, {value.rotation.eulerAngles:F1}°, scale {value.scale:F3}");
            }
        }
        CameraMount mount = CameraMount.Default;
        public event Action<BoxModel> ModelLearned;

        public bool IsMeasuringLens => lens != null;
        public string LensStatus { get; private set; } = "";

        /// <summary>Starts measuring the lens: the box is not followed until it ends.</summary>
        public void StartLensMeasurement()
        {
            if (detector == null) { LensStatus = "The camera is not ready yet"; return; }
            lens?.Dispose();
            lens = new LensCalibrator(webcam.width, webcam.height);
            LensStatus = "Hold the whole sheet 30-50 cm away";
            Debug.Log($"[TekkyuAR] Lens measurement started (now {intrinsics})");
        }

        public void StopLensMeasurement()
        {
            if (lens == null) return;
            lens.Dispose();
            lens = null;
            LensStatus = "Lens measurement stopped";
            Debug.Log("[TekkyuAR] Lens measurement stopped");
        }

        public bool TryGetLatestSighting(out Pose boxInCamera, out Pose headAtCapture, out float time)
        {
            boxInCamera = latestBoxInCamera; headAtCapture = latestHead; time = latestTime;
            return latestTime >= 0f;
        }

        public void StartLearning()
        {
            builder = new BoxModelBuilder(markerLength);
            progress = (0, 0);
            Debug.Log("[TekkyuAR] Learning the box: turn it so the camera sees every face");
        }

        public void ForgetModel()
        {
            Model = null;
            learnedModel = null;
            hasPose = false;
            hasGuess = false;
            PlayerPrefs.DeleteKey(ModelKey);
            StartLearning();
        }

        void Awake()
        {
            head = Camera.main != null ? Camera.main.transform : throw new InvalidOperationException("No MainCamera for the box tracker.");
            LoadSaved();
            if (Model == null) StartLearning();
        }

        System.Collections.IEnumerator Start()
        {
            if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                Permission.RequestUserPermission(Permission.Camera);
                while (!Permission.HasUserAuthorizedPermission(Permission.Camera)) yield return new WaitForSeconds(0.5f);
            }
            var device = PickCamera();
            if (device == null) { Debug.LogError("[TekkyuAR] No world-facing camera."); yield break; }
            webcam = new WebCamTexture(device, requestedWidth, requestedHeight, 30);
            webcam.Play();
            while (webcam.width <= 16) yield return null;
            SetUpOpenCv(webcam.width, webcam.height);
            Debug.Log($"[TekkyuAR] Camera '{device}' {webcam.width}x{webcam.height}, lens {intrinsics}, " +
                $"rotation {webcam.videoRotationAngle}, mirrored {webcam.videoVerticallyMirrored}");
        }

        static string PickCamera()
        {
            foreach (var d in WebCamTexture.devices) if (!d.isFrontFacing) return d.name;
            return WebCamTexture.devices.Length > 0 ? WebCamTexture.devices[0].name : null;
        }

        void SetUpOpenCv(int width, int height)
        {
            pixels = new Color32[width * height];
            rgba = new Mat(height, width, CvType.CV_8UC4);
            gray = new Mat(height, width, CvType.CV_8UC1);
            cameraMatrix = new Mat(3, 3, CvType.CV_64FC1);
            distortion = new MatOfDouble(0, 0, 0, 0, 0);
            // A measured lens only fits the image size it was measured at
            ApplyIntrinsics(savedLens is { } lensSaved && lensSaved.Fits(width, height)
                ? lensSaved : CameraIntrinsics.Guess(width, height, focalOverWidth));
            var parameters = new DetectorParameters();
            parameters.set_cornerRefinementMethod(Objdetect.CORNER_REFINE_SUBPIX);
            detector = new ArucoDetector(Objdetect.getPredefinedDictionary(Objdetect.DICT_4X4_50), parameters);
            rvecGuess = new Mat(3, 1, CvType.CV_64FC1);
            tvecGuess = new Mat(3, 1, CvType.CV_64FC1);
        }

        void ApplyIntrinsics(CameraIntrinsics value)
        {
            intrinsics = value;
            cameraMatrix.put(0, 0, value.fx, 0, value.cx, 0, value.fy, value.cy, 0, 0, 1);
            distortion.fromArray(value.distortion);
            hasGuess = false; // the last pose was found with the old lens
        }

        void Update()
        {
            headHistory.Add(Time.time, new Pose(head.position, head.rotation));
            if (webcam != null && detector != null && webcam.didUpdateThisFrame) ProcessFrame();
            if (builder != null && Time.time - lastMarkerTime > 0.5f) LearningHint = builder.Hint(progress.faces);
            Smooth();
        }

        void ProcessFrame()
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            var captureTime = Time.time - frameLatency;
            OpenCVMatUnityUtils.WebCamTextureToMat(webcam, rgba, pixels);
            Imgproc.cvtColor(rgba, gray, Imgproc.COLOR_RGBA2GRAY);
            if (lens != null) { MeasureLens(); return; }
            foreach (var c in corners) c.Dispose();
            corners.Clear();
            detector.detectMarkers(gray, corners, ids);

            var found = new Dictionary<int, Vector2[]>();
            // ids is one row or one column depending on the build; read it whole, in order
            if (idBuffer.Length < corners.Count) idBuffer = new int[Math.Max(corners.Count, idBuffer.Length * 2)];
            if (corners.Count > 0) ids.get(0, 0, idBuffer);
            for (var i = 0; i < corners.Count; i++)
            {
                corners[i].get(0, 0, cornerBuffer);
                var pts = new Vector2[4];
                for (var k = 0; k < 4; k++) pts[k] = new Vector2(cornerBuffer[2 * k], cornerBuffer[2 * k + 1]);
                // A tiny "marker" is a pattern in the background, and too small to give a pose anyway
                if ((pts[0] - pts[2]).magnitude < MinMarkerDiagonal) continue;
                found[idBuffer[i]] = pts;
            }

            if (found.Count > 0) lastMarkerTime = Time.time;
            ChooseModel(found);
            if (builder != null) Learn(found); // with no marker too: the hint says to bring the box into view
            else if (found.Count > 0 && headHistory.TrySample(captureTime, out var headPose))
            {
                if (Model != null) Track(found, headPose, captureTime);
            }
            LogStats(started.Elapsed.TotalMilliseconds, found);
        }

        void MeasureLens()
        {
            if (lens.Process(gray, cameraMatrix, distortion, Time.time))
                Debug.Log($"[TekkyuAR] Lens view {lens.Progress}");
            if (!lens.IsEnough)
            {
                LensStatus = $"{lens.Views}/{LensViewPicker.EnoughViews}: {(lens.LastCorners >= LensViewPicker.MinCorners ? lens.Hint : "Show the whole sheet")}";
                return;
            }
            var measured = lens.Solve();
            lens.Dispose();
            lens = null;
            if (!measured.IsPlausible(out var why))
            {
                LensStatus = $"Lens not saved: {why}";
                Debug.LogWarning($"[TekkyuAR] Lens not saved ({why}): {measured}");
                return;
            }
            ApplyIntrinsics(measured);
            savedLens = measured;
            PlayerPrefs.SetString(LensKey, JsonUtility.ToJson(new SavedLens(measured)));
            // The old mount made up for the old lens: it is wrong now
            Mount = CameraMount.Default;
            LensStatus = $"Lens saved (fx {measured.fx:F0}, {measured.rms:F2} px): now Calib";
            Debug.Log($"[TekkyuAR] Lens measured: {measured}");
        }

        /// <summary>JsonUtility does not keep a struct's array inside a nullable: a plain wrapper does.</summary>
        [Serializable]
        sealed class SavedLens
        {
            public CameraIntrinsics lens;
            public SavedLens(CameraIntrinsics value) { lens = value; }
        }

        void Learn(Dictionary<int, Vector2[]> found)
        {
            var poses = new Dictionary<int, IReadOnlyList<Pose>>();
            foreach (var (id, pts) in found)
            {
                var candidates = MarkerCandidates(pts);
                if (candidates.Count > 0) poses[id] = candidates;
            }
            builder.AddFrame(poses);
            var built = builder.TryBuild(out var model, out var faces);
            progress = (faces, builder.SeenMarkers.Count);
            LearningHint = builder.Hint(faces);
            if (!built) return;
            Model = model;
            learnedModel = model;
            var report = builder.LastFitReport;
            builder = null;
            hasGuess = false;
            PlayerPrefs.SetString(ModelKey, model.ToJson());
            PlayerPrefs.Save();
            Debug.Log($"[TekkyuAR] Box learned: {model.size * 100f:F1} cm, {model.markers.Count} markers; faces (id:mm from centre) {report}");
            ModelLearned?.Invoke(model);
        }

        /// <summary>The preset box when its markers are seen (learning stops); back to the learned box when only its markers are.</summary>
        void ChooseModel(Dictionary<int, Vector2[]> found)
        {
            var presetSeen = found.Keys.Any(PresetIds.Contains);
            if (presetSeen && Model != PresetModel)
            {
                builder = null;
                Switch(PresetModel, $"{BoxLayout.Tissue.name}: fixed layout, no learning");
            }
            else if (!presetSeen && Model == PresetModel && learnedModel != null && found.Keys.Any(id => learnedModel.TryGetMarker(id, out _)))
                Switch(learnedModel, "back to the learned box");
        }

        void Switch(BoxModel model, string why)
        {
            Model = model;
            hasPose = false;
            hasGuess = false;
            Debug.Log($"[TekkyuAR] Box {model.size * 100f:F1} cm: {why}");
            ModelLearned?.Invoke(model);
        }

        void Track(Dictionary<int, Vector2[]> found, Pose headPose, float captureTime)
        {
            var objectPoints = new List<Vector3>();
            var imagePoints = new List<Vector2>();
            foreach (var (id, pts) in found)
            {
                if (!Model.TryGetMarker(id, out var markerInBox, out var length)) continue;
                objectPoints.AddRange(Model.CornersInBox(markerInBox, length));
                imagePoints.AddRange(pts);
            }
            if (objectPoints.Count < 4) return;

            // One marker: IPPE for squares (no guess needed). Several: iterative from the last pose.
            var single = objectPoints.Count == 4;
            if (!TrySolve(objectPoints.ToArray(), imagePoints.ToArray(), single ? Objdetect_IppeSquareBox : Geometry.SOLVEPNP_ITERATIVE,
                    !single && hasGuess, out var boxInCamera, out var error)) { hasGuess = false; return; }
            // The single-marker solution is the marker's pose, not a guess for the whole box
            hasGuess = !single && error <= maxReprojectionError;
            if (error > maxReprojectionError) return;

            latestBoxInCamera = boxInCamera;
            latestHead = headPose;
            latestTime = captureTime;
            rawWorld = PoseMath.Multiply(headPose, Mount.ToHead(boxInCamera));
            if (!hasPose) { shownWorld = rawWorld; hasPose = true; }
            lastSeen = Time.time;
        }

        // IPPE_SQUARE wants the marker's own corner layout; for a single marker on the box we solve for the
        // marker and move to the box frame afterwards
        const int Objdetect_IppeSquare = -1;
        const int Objdetect_IppeSquareBox = -2;

        bool TrySolve(Vector3[] objectUnity, Vector2[] image, int method, bool useGuess, out Pose pose, out double error)
        {
            pose = default;
            error = double.MaxValue;
            var objectForSolve = objectUnity;
            Pose markerInBox = Pose.identity;
            if (method == Objdetect_IppeSquareBox)
            {
                // Which marker these corners belong to: the one whose box corners match
                var owner = MarkerOf(objectUnity[0]);
                markerInBox = owner.pose;
                objectForSolve = BoxModel.MarkerCorners(owner.length);
            }
            var flag = method < 0 ? Geometry.SOLVEPNP_IPPE_SQUARE : method;

            using var obj = new MatOfPoint3f(Array.ConvertAll(objectForSolve, p =>
            {
                var o = PoseMath.ToOpenCvObject(p);
                return new Point3(o.x, o.y, o.z);
            }));
            using var img = new MatOfPoint2f(Array.ConvertAll(image, p => new Point(p.x, p.y)));
            var rvec = useGuess ? rvecGuess : new Mat(3, 1, CvType.CV_64FC1);
            var tvec = useGuess ? tvecGuess : new Mat(3, 1, CvType.CV_64FC1);
            try
            {
                if (!Geometry.solvePnP(obj, img, cameraMatrix, distortion, rvec, tvec, useGuess, flag)) return false;
                error = ReprojectionError(obj, img, rvec, tvec);
                var r = new double[3]; var t = new double[3];
                rvec.get(0, 0, r); tvec.get(0, 0, t);
                pose = PoseMath.FromOpenCv(r, t);
                if (method == Objdetect_IppeSquareBox) pose = PoseMath.Multiply(pose, PoseMath.Inverse(markerInBox));
                if (method >= 0 && !useGuess) { rvec.copyTo(rvecGuess); tvec.copyTo(tvecGuess); }
                return true;
            }
            finally
            {
                if (!useGuess) { rvec.Dispose(); tvec.Dispose(); }
            }
        }

        /// <summary>Both poses IPPE finds for one marker (the second only when it fits the corners too).</summary>
        List<Pose> MarkerCandidates(Vector2[] image)
        {
            var result = new List<Pose>(2);
            using var obj = new MatOfPoint3f(Array.ConvertAll(BoxModel.MarkerCorners(markerLength), p =>
            {
                var o = PoseMath.ToOpenCvObject(p);
                return new Point3(o.x, o.y, o.z);
            }));
            using var img = new MatOfPoint2f(Array.ConvertAll(image, p => new Point(p.x, p.y)));
            var rvecs = new List<Mat>();
            var tvecs = new List<Mat>();
            using var errors = new Mat();
            using var rvec = new Mat();
            using var tvec = new Mat();
            var count = Geometry.solvePnPGeneric(obj, img, cameraMatrix, distortion, rvecs, tvecs, false,
                Geometry.SOLVEPNP_IPPE_SQUARE, rvec, tvec, errors);
            var error = new float[1]; // CV_32F
            for (var k = 0; k < count; k++)
            {
                errors.get(k, 0, error);
                if (error[0] > maxReprojectionError) continue;
                var r = new double[3]; var t = new double[3];
                rvecs[k].get(0, 0, r); tvecs[k].get(0, 0, t);
                result.Add(PoseMath.FromOpenCv(r, t));
            }
            foreach (var m in rvecs) m.Dispose();
            foreach (var m in tvecs) m.Dispose();
            return result;
        }

        (Pose pose, float length) MarkerOf(Vector3 firstCornerInBox)
        {
            foreach (var m in Model.markers)
            {
                var pose = new Pose(m.position, m.rotation);
                var length = Model.LengthOf(m);
                if ((Model.CornersInBox(pose, length)[0] - firstCornerInBox).sqrMagnitude < 1e-10f) return (pose, length);
            }
            return (Pose.identity, Model.markerLength);
        }

        double ReprojectionError(MatOfPoint3f obj, MatOfPoint2f img, Mat rvec, Mat tvec)
        {
            using var projected = new MatOfPoint2f();
            Geometry.projectPoints(obj, rvec, tvec, cameraMatrix, distortion, projected);
            var a = projected.toArray();
            var b = img.toArray();
            double sum = 0;
            for (var i = 0; i < a.Length; i++) { var dx = a[i].x - b[i].x; var dy = a[i].y - b[i].y; sum += dx * dx + dy * dy; }
            return Math.Sqrt(sum / a.Length);
        }

        void Smooth()
        {
            if (!hasPose) return;
            var k = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
            shownWorld = new Pose(Vector3.Lerp(shownWorld.position, rawWorld.position, k),
                Quaternion.Slerp(shownWorld.rotation, rawWorld.rotation, k));
        }

        void LoadSaved()
        {
            if (PlayerPrefs.HasKey(ModelKey))
            {
                var model = BoxModel.FromJson(PlayerPrefs.GetString(ModelKey));
                if (model != null && model.markers.Count > 0 && Mathf.Approximately(model.markerLength, markerLength)) Model = learnedModel = model;
            }
            if (PlayerPrefs.HasKey(LensKey))
            {
                var saved = JsonUtility.FromJson<SavedLens>(PlayerPrefs.GetString(LensKey));
                if (saved != null && saved.lens.IsPlausible(out _)) savedLens = saved.lens;
            }
            if (PlayerPrefs.HasKey(MountKey))
            {
                var saved = JsonUtility.FromJson<CameraMount>(PlayerPrefs.GetString(MountKey));
                if (saved.scale > 0f) mount = saved;
            }
        }

        void LogStats(double ms, Dictionary<int, Vector2[]> found)
        {
            statsFrames++; statsMs += ms;
            if (Time.time - statsTime < 5f) return;
            var seen = string.Join(",", found.Keys);
            var size = found.Count > 0 ? (found.Values.First()[0] - found.Values.First()[2]).magnitude / 1.414f : 0f;
            Debug.Log($"[TekkyuAR] camera {statsFrames / (Time.time - statsTime):F1} fps, detect {statsMs / statsFrames:F1} ms, " +
                $"markers [{seen}] ~{size:F0}px, learning {(IsLearning ? $"{progress.faces}/6 faces {progress.markers} seen" : "no")}, tracking {IsTracking}");
            if (saveSnapshots)
            {
                var path = System.IO.Path.Combine(Application.persistentDataPath, "tekkyu_camera.jpg");
                OpenCVForUnity.ImgcodecsModule.Imgcodecs.imwrite(path, gray);
            }
            statsTime = Time.time; statsFrames = 0; statsMs = 0;
        }

        void OnDestroy()
        {
            if (webcam != null) { webcam.Stop(); Destroy(webcam); }
            foreach (var c in corners) c.Dispose();
            ids.Dispose();
            lens?.Dispose();
            rgba?.Dispose(); gray?.Dispose(); cameraMatrix?.Dispose(); distortion?.Dispose();
            rvecGuess?.Dispose(); tvecGuess?.Dispose();
            detector?.Dispose();
        }
    }
}
