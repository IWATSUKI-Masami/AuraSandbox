using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

namespace TekkyuAR.Editor
{
    /// <summary>
    /// Takes the eye tracking permissions out of the TekkyuAR app. The Foveated Rendering feature
    /// adds them (in xrmanifest.androidlib) and Android then asks for them at start, although
    /// AURA has no eye tracking. Without them foveated rendering stays fixed instead of following
    /// the gaze. Only TekkyuARBuild turns this on, so the other apps of the project keep their manifest.
    /// </summary>
    sealed class TekkyuARManifest : IPostGenerateGradleAndroidProject
    {
        const string AndroidNs = "http://schemas.android.com/apk/res/android";
        const string ToolsNs = "http://schemas.android.com/tools";
        static readonly string[] RemovedPermissions =
        {
            "android.permission.EYE_TRACKING_FINE",
            "android.permission.EYE_TRACKING_COARSE",
        };

        /// <summary>Set by TekkyuARBuild for the time of its build.</summary>
        public static bool IsActive { get; set; }

        public int callbackOrder => 100; // after the Android XR package has written its manifest

        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            if (!IsActive) return;
            var path = Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(path)) throw new FileNotFoundException("The unityLibrary manifest is missing.", path);

            var doc = new XmlDocument();
            doc.Load(path);
            var manifest = doc.DocumentElement;
            if (!manifest.HasAttribute("xmlns:tools")) manifest.SetAttribute("xmlns:tools", ToolsNs);

            // A library's own manifest wins over its dependencies: tools:node="remove" here drops
            // the permission that xrmanifest.androidlib declares, in the merged manifest of the app
            foreach (var permission in RemovedPermissions)
            {
                var element = doc.CreateElement("uses-permission");
                element.SetAttribute("name", AndroidNs, permission);
                element.SetAttribute("node", ToolsNs, "remove");
                manifest.AppendChild(element);
            }
            doc.Save(path);
            Debug.Log($"[TekkyuAR] Removed from the manifest: {string.Join(", ", RemovedPermissions)}");
        }
    }
}
