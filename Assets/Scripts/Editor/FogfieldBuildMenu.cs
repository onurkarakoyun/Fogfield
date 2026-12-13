using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using AncientTree.Network;

namespace AncientTree.EditorTools
{
    /// <summary>
    /// Builds for the project hand-in (menu: Fogfield/Build).
    /// Client: the normal game. Dedicated server: the same game started headless as a server
    /// (FOGFIELD_SERVER define + StartServer.bat with -batchmode -nographics).
    /// </summary>
    public static class FogfieldBuildMenu
    {
        private const string Scene = "Assets/Scenes/SampleScene.unity";

        [MenuItem("Fogfield/Build/Game (Win64)")]
        public static void BuildClient()
        {
            Build("Builds/Game/Fogfield.exe", null);
        }

        [MenuItem("Fogfield/Build/Dedicated Server (Win64)")]
        public static void BuildServer()
        {
            if (!NetArchitecture.IsDedicated)
            {
                EditorUtility.DisplayDialog("Fogfield", "This is the listen version: it has no separate server program.\n" +
                    "Switch to the 'dedicated' branch to build the server.", "OK");
                return;
            }
            string exe = "Builds/Server/FogfieldServer.exe";
            if (!Build(exe, new[] { "FOGFIELD_SERVER" })) return;
            File.WriteAllText("Builds/Server/StartServer.bat",
                "@echo off\r\n" +
                "rem Fogfield dedicated server. Players join with this PC's IP address and port 7790.\r\n" +
                "FogfieldServer.exe -batchmode -nographics -server -port 7790 -logFile -\r\n" +
                "pause\r\n");
            Debug.Log("[Build] Server ready: Builds/Server/StartServer.bat");
        }

        [MenuItem("Fogfield/Start Dedicated Server (Play Mode)")]
        private static void StartServerInPlayMode()
        {
            var mgr = FogfieldNetworkManager.Instance;
            if (!Application.isPlaying || mgr == null) { Debug.LogWarning("Enter Play Mode first."); return; }
            if (mgr.StartDedicatedServer(NetArchitecture.DefaultPort, NetArchitecture.DedicatedPlayers, 30))
                Debug.Log($"[Server] Dedicated server running in the editor on port {NetArchitecture.DefaultPort}.");
        }

        [MenuItem("Fogfield/Start Dedicated Server (Play Mode)", true)]
        private static bool StartServerInPlayModeValid() => Application.isPlaying && NetArchitecture.IsDedicated;

        private static bool Build(string path, string[] defines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var options = new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = path,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                extraScriptingDefines = defines,
                // FishNet 4.7.2 runs the LatencySimulator (F10 test) only in the Editor or a Development build.
                options = BuildOptions.Development
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            bool ok = report.summary.result == BuildResult.Succeeded;
            Debug.Log($"[Build] {path}: {report.summary.result} ({report.summary.totalTime.TotalSeconds:F0} s)");
            return ok;
        }
    }
}
