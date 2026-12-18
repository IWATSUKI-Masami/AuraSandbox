using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace TekkyuAR.Editor
{
    /// <summary>
    /// Builds the TekkyuAR scene for XREAL AURA. It starts from the test scene, which already has
    /// what AURA needs (transparent camera, AR Session, hand rig with near grab and far rays, the
    /// hand tracking permission request), removes the demo objects and adds the game.
    /// Menu: Tools > TekkyuAR > Build AURA Scene
    /// </summary>
    public static class TekkyuARSceneBuilder
    {
        public const string ScenePath = "Assets/TekkyuAR/Scenes/TekkyuAR.unity";
        const string BaseScenePath = "Assets/Scenes/SampleScene.unity";
        const string MaterialsFolder = "Assets/TekkyuAR/Materials";
        static readonly string[] RemovedRoots = { "Interactables Sample", "Push Button", "Table", "Main Camera" };

        [MenuItem("Tools/TekkyuAR/Build AURA Scene")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new System.InvalidOperationException("Leave Play Mode before building the TekkyuAR scene.");
            // The scene is rebuilt in place of the open scenes: unsaved changes are saved or the build stops
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new System.OperationCanceledException("The TekkyuAR scene build was cancelled.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); // never delete the open scene
            var materials = CreateMaterials();

            AssetDatabase.DeleteAsset(ScenePath);
            if (!AssetDatabase.CopyAsset(BaseScenePath, ScenePath))
                throw new System.InvalidOperationException($"Could not copy {BaseScenePath} to {ScenePath}");
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects().Where(g => RemovedRoots.Contains(g.name)))
                Object.DestroyImmediate(root);
            if (Camera.main == null)
                throw new System.InvalidOperationException("The base scene has no camera tagged MainCamera.");

            CreateEventSystem();
            var game = new GameObject("TekkyuAR").AddComponent<TekkyuGame>();
            var so = new SerializedObject(game);
            so.FindProperty("font").objectReferenceValue = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var m = so.FindProperty("materials");
            m.FindPropertyRelative("innerWall").objectReferenceValue = materials.innerWall;
            m.FindPropertyRelative("outerWall").objectReferenceValue = materials.outerWall;
            m.FindPropertyRelative("edge").objectReferenceValue = materials.edge;
            m.FindPropertyRelative("ball").objectReferenceValue = materials.ball;
            m.FindPropertyRelative("start").objectReferenceValue = materials.start;
            m.FindPropertyRelative("goal").objectReferenceValue = materials.goal;
            m.FindPropertyRelative("wallEdge").objectReferenceValue = materials.wallEdge;
            m.FindPropertyRelative("star").objectReferenceValue = materials.star;
            m.FindPropertyRelative("stone").objectReferenceValue = materials.stone;
            m.FindPropertyRelative("ramp").objectReferenceValue = materials.ramp;
            so.FindProperty("boxTrackerSource").objectReferenceValue = AddBoxTracker(game.gameObject);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[TekkyuAR] AURA scene saved: {ScenePath}");
        }

        /// <summary>
        /// The camera tracker needs OpenCV for Unity (a paid asset, not in the repository). It is found by
        /// name, so the scene still builds, with the virtual cube only, where the asset is missing.
        /// </summary>
        static MonoBehaviour AddBoxTracker(GameObject host)
        {
            var type = System.Type.GetType("TekkyuAR.Vision.ArucoBoxTracker, TekkyuAR.Vision");
            if (type == null)
            {
                Debug.LogWarning("[TekkyuAR] OpenCV for Unity is not imported: the real-box mode is left out.");
                return null;
            }
            return (MonoBehaviour)host.AddComponent(type);
        }

        /// <summary>The HUD is a uGUI canvas: the hand rays press its buttons through the XR UI input module.</summary>
        static void CreateEventSystem()
        {
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
        }

        /// <summary>
        /// Light, partly emissive colours: on see-through glasses dark means invisible. The materials
        /// are assets, so the build keeps the transparent shader variants they use.
        /// </summary>
        static MazeMaterials CreateMaterials()
        {
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
                AssetDatabase.CreateFolder("Assets/TekkyuAR", "Materials");
            var result = new MazeMaterials
            {
                // Inner walls are what the player steers around: clearly coloured, with a bright outline.
                // Outer walls are the real box: barely there, so the maze inside shows through.
                innerWall = Lit("Inner Wall", new Color(0.45f, 0.8f, 1f, 0.5f), new Color(0.15f, 0.35f, 0.5f), 0f, 0.6f),
                outerWall = Lit("Outer Wall", new Color(0.7f, 0.9f, 1f, 0.06f), new Color(0.03f, 0.06f, 0.08f), 0f, 0.6f),
                edge = Unlit("Edge", new Color(0.85f, 0.95f, 1f)),
                ball = Lit("Steel Ball", new Color(0.9f, 0.9f, 0.92f, 1f), new Color(0.5f, 0.5f, 0.52f), 0.5f, 0.85f),
                start = Lit("Start", new Color(0.35f, 0.6f, 1f, 0.45f), new Color(0.1f, 0.25f, 0.6f), 0f, 0.5f),
                goal = Unlit("Goal", new Color(0.3f, 1f, 0.35f)),
                wallEdge = Unlit("Wall Edge", new Color(0.45f, 0.9f, 1f)),
                star = Additive("Impact Star"),
                // Sandstone that stands on the box; the slopes up it a warmer orange
                stone = Lit("Stone", new Color(1f, 0.85f, 0.55f, 0.6f), new Color(0.35f, 0.26f, 0.1f), 0f, 0.4f),
                ramp = Lit("Ramp", new Color(1f, 0.6f, 0.2f, 0.75f), new Color(0.45f, 0.2f, 0.03f), 0f, 0.4f),
            };
            AssetDatabase.SaveAssets();
            return result;
        }

        static Material Lit(string name, Color color, Color emission, float metallic, float smoothness)
        {
            var material = LoadOrCreate(name, "Universal Render Pipeline/Lit");
            var transparent = color.a < 1f;
            material.SetFloat("_Surface", transparent ? 1f : 0f);
            material.SetFloat("_Blend", 0f); // alpha
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            material.SetColor("_EmissionColor", emission);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            BaseShaderGUI.SetMaterialKeywords(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Particles added to the view: bright on see-through glasses, and black is clear. The star picture is set at run time.</summary>
        static Material Additive(string name)
        {
            var material = LoadOrCreate(name, "Universal Render Pipeline/Particles/Unlit");
            material.SetFloat("_Surface", 1f); // transparent
            material.SetFloat("_Blend", 2f);   // additive
            material.SetColor("_BaseColor", Color.white);
            BaseShaderGUI.SetMaterialKeywords(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material Unlit(string name, Color color)
        {
            var material = LoadOrCreate(name, "Universal Render Pipeline/Unlit");
            material.SetFloat("_Surface", 0f);
            material.SetColor("_BaseColor", color);
            BaseShaderGUI.SetMaterialKeywords(material);
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material LoadOrCreate(string name, string shaderName)
        {
            var shader = Shader.Find(shaderName)
                ?? throw new System.InvalidOperationException($"Shader not found: {shaderName}");
            var path = $"{MaterialsFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) { material.shader = shader; return material; }
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
