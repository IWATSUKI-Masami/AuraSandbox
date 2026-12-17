using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace TekkyuAR.Editor
{
    /// <summary>
    /// Builds TekkyuAR as its own app (com.smdlab.tekkyuar), so it installs next to Rehere on AURA
    /// instead of replacing it. The project's package name, product name and scene list are put
    /// back after the build.
    /// Menu: Tools > TekkyuAR > Build APK
    /// </summary>
    public static class TekkyuARBuild
    {
        public const string ApplicationId = "com.smdlab.tekkyuar";
        public const string ProductName = "TekkyuAR";
        public const string OutputPath = "Builds/TekkyuAR.apk";
        const string ProfilePath = "Assets/Settings/Build Profiles/Android XR.asset";

        [MenuItem("Tools/TekkyuAR/Build APK")]
        public static void BuildMenu() => Build();

        /// <param name="rebuildScene">False keeps the scene as it is on disk (for a test build that added something to it).</param>
        public static string Build(bool rebuildScene = true)
        {
            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(ProfilePath)
                ?? throw new FileNotFoundException("The Android XR build profile is missing.", ProfilePath);
            if (BuildProfile.GetActiveBuildProfile() != profile)
                throw new System.InvalidOperationException("Switch to the Android XR build profile first (File > Build Profiles).");

            if (rebuildScene) TekkyuARSceneBuilder.Build();

            var target = NamedBuildTarget.Android;
            var savedId = PlayerSettings.GetApplicationIdentifier(target);
            var savedName = PlayerSettings.productName;
            var savedScenes = EditorBuildSettings.scenes;
            try
            {
                PlayerSettings.SetApplicationIdentifier(target, ApplicationId);
                PlayerSettings.productName = ProductName;
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(TekkyuARSceneBuilder.ScenePath, true) };
                TekkyuARManifest.IsActive = true;
                var report = BuildPipeline.BuildPlayer(new BuildPlayerWithProfileOptions
                {
                    buildProfile = profile,
                    locationPathName = OutputPath,
                    options = BuildOptions.None,
                });
                var summary = report.summary;
                var message = $"[TekkyuAR] Build {summary.result}: {OutputPath}, {summary.totalSize / (1024 * 1024)} MB, {summary.totalErrors} errors, {summary.totalTime.TotalSeconds:F0}s";
                if (summary.result == BuildResult.Succeeded) Debug.Log(message); else Debug.LogError(message);
                return message;
            }
            finally
            {
                TekkyuARManifest.IsActive = false;
                PlayerSettings.SetApplicationIdentifier(target, savedId);
                PlayerSettings.productName = savedName;
                EditorBuildSettings.scenes = savedScenes;
                AssetDatabase.SaveAssets();
            }
        }
    }
}
