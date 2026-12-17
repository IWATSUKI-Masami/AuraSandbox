using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TekkyuAR.Editor
{
    /// <summary>
    /// The real-box mode needs OpenCV for Unity, a paid asset kept out of the repository. Its assemblies
    /// compile only with TEKKYU_OPENCV, which this defines in Assets/csc.rsp (not in the repository)
    /// while Assets/OpenCVForUnity exists, so a clone without the asset still compiles.
    /// </summary>
    [InitializeOnLoad]
    static class OpenCvSwitch
    {
        const string Define = "-define:TEKKYU_OPENCV";
        const string RspPath = "Assets/csc.rsp";
        const string OpenCvFolder = "Assets/OpenCVForUnity";

        static OpenCvSwitch()
        {
            var lines = File.Exists(RspPath) ? File.ReadAllLines(RspPath).ToList() : new System.Collections.Generic.List<string>();
            var hasDefine = lines.Contains(Define);
            var hasOpenCv = Directory.Exists(OpenCvFolder);
            if (hasDefine == hasOpenCv) return;

            if (hasOpenCv) lines.Add(Define); else lines.Remove(Define);
            File.WriteAllLines(RspPath, lines);
            Debug.Log($"[TekkyuAR] OpenCV for Unity {(hasOpenCv ? "found: real-box mode on" : "missing: real-box mode off")}");
            AssetDatabase.ImportAsset(RspPath);
            UnityEditor.Compilation.CompilationPipeline.RequestScriptCompilation();
        }
    }
}
