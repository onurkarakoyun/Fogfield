using System;
using System.Collections;
using UnityEngine;

namespace AncientTree.Network
{
    /// <summary>
    /// Optional launch arguments for quick tests: <c>-join 192.168.1.20:7777</c> joins a server,
    /// <c>-host</c> starts a listen host (listen version only), <c>-name Ayse</c> sets the player name.
    /// Without arguments the game starts normally at the menu.
    /// </summary>
    public class CommandLineConnect : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoStart()
        {
            if (DedicatedServerBootstrap.LaunchedAsServer) return;
            if (Arg("-join") == null && !HasArg("-host")) return;
            var go = new GameObject("[CommandLineConnect]");
            DontDestroyOnLoad(go);
            go.AddComponent<CommandLineConnect>();
        }

        private IEnumerator Start()
        {
            string name = Arg("-name");
            if (!string.IsNullOrEmpty(name)) PlayerPrefs.SetString("PlayerName", name);

            float waited = 0f;
            while (FogfieldNetworkManager.Instance == null && waited < 10f) { waited += Time.unscaledDeltaTime; yield return null; }
            yield return new WaitForSecondsRealtime(1f); // let the menu finish starting
            var mgr = FogfieldNetworkManager.Instance;
            if (mgr == null) yield break;

            string join = Arg("-join");
            if (join != null)
            {
                Debug.Log($"[CommandLine] Joining {join}");
                mgr.JoinByRoomCode(join);
                if (HasArg("-ready"))
                {
                    yield return new WaitForSecondsRealtime(2f);
                    mgr.SetLocalReady(true);
                }
            }
            else if (HasArg("-host"))
            {
                Debug.Log("[CommandLine] Starting listen host");
                mgr.StartHostRoom("Fogfield", 2, 30);
            }
        }

        private static bool HasArg(string name)
        {
            foreach (var a in Environment.GetCommandLineArgs())
                if (string.Equals(a, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }
    }
}
