using System.Linq;
using Rehere.Editor;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace AuraSandbox.Rehere.Editor
{
    /// <summary>
    /// Builds the Rehere demo scene for XREAL AURA (Android XR). It starts from the test scene, which
    /// already has what AURA needs (transparent camera, AR Session, hand rig with far rays, the hand
    /// tracking permission request), removes the demo objects and adds the shared Rehere part.
    /// Menu: Tools > Rehere > Build AURA Scene
    /// </summary>
    public static class RehereAuraSceneBuilder
    {
        public const string ScenePath = "Assets/Rehere/Scenes/RehereAura.unity";
        const string BaseScenePath = "Assets/Scenes/SampleScene.unity";
        const string BundledScenesFolder = "Assets/Rehere/Scenes";
        const string PlanePermission = "android.permission.SCENE_UNDERSTANDING_COARSE";
        // Demo objects of the test scene that Rehere does not use (the stray root camera is not the rig's)
        static readonly string[] RemovedRoots = { "Interactables Sample", "Push Button", "Table", "Main Camera" };
        // glTFast creates its materials at runtime, so the build has to contain the shaders
        static readonly string[] RuntimeShaders = { "Shader Graphs/glTF-pbrMetallicRoughness", "Shader Graphs/glTF-unlit" };
        // Where the panel shows in the Editor; at runtime it follows the head
        static readonly Vector3 PanelPosition = new Vector3(-0.2f, 1.4f, 0.6f);

        [MenuItem("Tools/Rehere/Build AURA Scene")]
        public static void Build()
        {
            AssetDatabase.DeleteAsset(ScenePath);
            if (!AssetDatabase.CopyAsset(BaseScenePath, ScenePath))
                throw new System.InvalidOperationException($"Could not copy {BaseScenePath} to {ScenePath}");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            foreach (var root in scene.GetRootGameObjects().Where(g => RemovedRoots.Contains(g.name)))
                Object.DestroyImmediate(root);

            var origin = Object.FindAnyObjectByType<XROrigin>()
                ?? throw new System.InvalidOperationException("The base scene has no XR Origin.");
            var head = origin.Camera
                ?? throw new System.InvalidOperationException("The XR Origin has no camera.");
            var planes = origin.gameObject.AddComponent<ARPlaneManager>();
            planes.requestedDetectionMode = PlaneDetectionMode.Horizontal;
            EnablePlaneFeature();
            RequestPlanePermission();
            CreateEventSystem();

            var recorder = new GameObject("Rehere Recorder").AddComponent<RehereAuraRecorder>();
            RehereSceneSetup.Create(head, planes, PanelPosition, LoadBundledScenes(),
                new (string, UnityAction)[] { (RecordLabel, recorder.Toggle) });
            ConnectRecordLabel(recorder);

            IncludeShaders(RuntimeShaders);
            EditorSceneManager.SaveScene(scene);
            AddSceneToBuild(ScenePath);
            Debug.Log($"[Rehere] AURA scene saved: {ScenePath}");
        }

        /// <summary>The panel is a uGUI canvas: the hand rays press its buttons through the XR UI input module.</summary>
        static void CreateEventSystem()
        {
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
        }

        /// <summary>The OpenXR plane feature: without it ARPlaneManager has no subsystem and the floor stays at the eye height.</summary>
        static void EnablePlaneFeature()
        {
            var settings = UnityEngine.XR.OpenXR.OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android)
                ?? throw new System.InvalidOperationException("No OpenXR settings for Android.");
            var feature = settings.GetFeature<UnityEngine.XR.OpenXR.Features.Android.ARPlaneFeature>()
                ?? throw new System.InvalidOperationException("The Android XR plane feature is missing.");
            if (feature.enabled) return;
            feature.enabled = true;
            EditorUtility.SetDirty(feature);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Plane detection (the real floor) needs a runtime permission on Android XR.</summary>
        static void RequestPlanePermission()
        {
            var manager = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include)
                .FirstOrDefault(c => c.GetType().Name == "PermissionsManager");
            if (manager == null) { Debug.LogWarning("[Rehere] No PermissionsManager: the floor falls back to the eye height."); return; }
            var so = new SerializedObject(manager);
            var groups = so.FindProperty("m_PermissionGroups");
            if (groups.arraySize == 0) { Debug.LogWarning("[Rehere] PermissionsManager has no group."); return; }
            var list = groups.GetArrayElementAtIndex(0).FindPropertyRelative("permissions");
            for (var i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).FindPropertyRelative("permissionId").stringValue == PlanePermission) return;
            list.InsertArrayElementAtIndex(list.arraySize);
            var entry = list.GetArrayElementAtIndex(list.arraySize - 1);
            entry.FindPropertyRelative("permissionId").stringValue = PlanePermission;
            entry.FindPropertyRelative("enabled").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void IncludeShaders(string[] names)
        {
            var settings = new SerializedObject(AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset"));
            var list = settings.FindProperty("m_AlwaysIncludedShaders");
            foreach (var name in names)
            {
                var shader = Shader.Find(name);
                if (shader == null) { Debug.LogWarning($"[Rehere] Shader not found: {name}"); continue; }
                var present = Enumerable.Range(0, list.arraySize).Any(i => list.GetArrayElementAtIndex(i).objectReferenceValue == shader);
                if (present) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }

        static TextAsset[] LoadBundledScenes() =>
            AssetDatabase.FindAssets("t:TextAsset", new[] { BundledScenesFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".bytes"))
                .Select(AssetDatabase.LoadAssetAtPath<TextAsset>)
                .ToArray();

        static void AddSceneToBuild(string path)
        {
            // The Rehere scene first (the start scene); the others stay
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(path, true) };
            scenes.AddRange(EditorBuildSettings.scenes.Where(s => s.path != path));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        const string RecordLabel = "● Rec";

        /// <summary>The recorder shows its state (● Rec / ■ Stop) on its button.</summary>
        static void ConnectRecordLabel(RehereAuraRecorder recorder)
        {
            var button = GameObject.Find($"{RecordLabel} Button")
                ?? throw new System.InvalidOperationException("The record button was not created.");
            var so = new SerializedObject(recorder);
            so.FindProperty("label").objectReferenceValue = button.GetComponentInChildren<Text>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
