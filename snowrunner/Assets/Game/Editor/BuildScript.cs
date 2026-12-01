using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Offroad.EditorTools
{
    /// <summary>
    /// macOS player build into ../Build/Bezdorozhye.app. Runs from the Offroad menu or in batch mode:
    /// Unity -batchmode -projectPath snowrunner -executeMethod Offroad.EditorTools.BuildScript.BuildMac
    /// </summary>
    public static class BuildScript
    {
        const string Scene = "Assets/Game/Scenes/CedarCreek.unity";

        [MenuItem("Offroad/Build macOS")]
        public static void BuildMac()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Build"));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = Path.Combine(dir, "Bezdorozhye.app"),
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.None,
            });
            var s = report.summary;
            Debug.Log($"[Offroad] build {s.result}: {s.totalSize / 1048576} MB in {s.totalTime:mm\\:ss}, errors {s.totalErrors}, output {s.outputPath}");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
