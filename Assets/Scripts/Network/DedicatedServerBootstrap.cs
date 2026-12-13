using System;
using System.Collections;
using UnityEngine;

namespace AncientTree.Network
{
    /// <summary>
    /// Starts the game as a dedicated server when the program is launched with <c>-server</c>
    /// (or headless with <c>-batchmode</c>). Only in the Dedicated version of the project.
    /// Optional arguments: <c>-port 7790</c>, <c>-target 30</c> (score needed to win).
    /// </summary>
    public class DedicatedServerBootstrap : MonoBehaviour
    {
        /// <summary>True when this process was launched as the dedicated server.</summary>
        public static bool LaunchedAsServer { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
            if (!NetArchitecture.IsDedicated) return;
            bool wantServer = HasArg("-server") || Application.isBatchMode;
#if FOGFIELD_SERVER
            wantServer = true;
#endif
            if (!wantServer) return;

            LaunchedAsServer = true;
            var go = new GameObject("[DedicatedServerBootstrap]");
            DontDestroyOnLoad(go);
            go.AddComponent<DedicatedServerBootstrap>();
        }

        private IEnumerator Start()
        {
            // A server has nobody watching it: no need to burn the CPU on frames.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 30;
            AudioListener.volume = 0f;

            ushort port = (ushort)Mathf.Clamp(IntArg("-port", NetArchitecture.DefaultPort), 1, 65535);
            int target = Mathf.Clamp(IntArg("-target", 30), 5, 500);

            // FogfieldNetworkManager lives in the scene; wait until it has woken up.
            float waited = 0f;
            while (FogfieldNetworkManager.Instance == null && waited < 10f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            yield return null;

            var mgr = FogfieldNetworkManager.Instance;
            if (mgr == null)
            {
                Debug.LogError("[Server] FogfieldNetworkManager not found in the scene. Server cannot start.");
                yield break;
            }

            if (mgr.StartDedicatedServer(port, NetArchitecture.DedicatedPlayers, target))
                Debug.Log($"[Server] Dedicated server listening on 0.0.0.0:{port}. Waiting for {NetArchitecture.DedicatedPlayers} players.");
            else
                Debug.LogError($"[Server] Could not start on port {port}. Is the port already in use?");
        }

        private static bool HasArg(string name)
        {
            foreach (var a in Environment.GetCommandLineArgs())
                if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static int IntArg(string name, int fallback)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase) && int.TryParse(args[i + 1], out int v))
                    return v;
            return fallback;
        }
    }
}
