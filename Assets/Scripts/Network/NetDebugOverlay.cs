using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AncientTree.Network
{
    /// <summary>
    /// On-screen network panel for the project videos: architecture and role, RTT, the 150 ms latency test,
    /// time until the server confirms an action, and the authority demos.
    /// Keys: F1 panel, F8 admin +5 points, F9 illegal move, Shift+F9 act as the other player, F10 150 ms latency.
    /// </summary>
    public class NetDebugOverlay : MonoBehaviour
    {
        private const int SimulatedLatencyMs = 150;
        private const float MessageSeconds = 6f;

        private struct Message { public string Text; public Color Color; public float Until; }
        private readonly List<Message> _messages = new List<Message>();

        private bool _visible = true;
        private GUIStyle _box, _label, _title, _msg;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (Application.isBatchMode) return; // a headless server has no screen
            var go = new GameObject("[NetDebugOverlay]");
            DontDestroyOnLoad(go);
            go.AddComponent<NetDebugOverlay>();
        }

        private void OnEnable()
        {
            NetworkTurnManager.OnActionRejected += HandleRejected;
        }

        private void OnDisable()
        {
            NetworkTurnManager.OnActionRejected -= HandleRejected;
            var mgr = FogfieldNetworkManager.Instance;
            if (mgr != null) { mgr.OnRoomDisbanded -= HandleInfo; mgr.OnConnectionFailed -= HandleInfo; }
        }

        private bool _hooked;
        private void HookManagerEvents()
        {
            var mgr = FogfieldNetworkManager.Instance;
            if (_hooked || mgr == null) return;
            mgr.OnRoomDisbanded += HandleInfo;
            mgr.OnConnectionFailed += HandleInfo;
            _hooked = true;
        }

        private void HandleRejected(string reason) => Push("SUNUCU REDDETTİ: " + reason, new Color(1f, 0.35f, 0.35f));
        private void HandleInfo(string text) => Push(text, new Color(1f, 0.85f, 0.3f));

        private void Push(string text, Color color)
        {
            _messages.Add(new Message { Text = text, Color = color, Until = Time.unscaledTime + MessageSeconds });
            if (_messages.Count > 4) _messages.RemoveAt(0);
        }

        private void Update()
        {
            HookManagerEvents();
            _messages.RemoveAll(m => m.Until < Time.unscaledTime);

            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.f1Key.wasPressedThisFrame) _visible = !_visible;
            if (kb.f10Key.wasPressedThisFrame) ToggleLatency();

            var ntm = NetworkTurnManager.Instance;
            if (ntm == null || !ntm.IsOnlineMatchActive) return;
            bool shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            if (kb.f9Key.wasPressedThisFrame)
            {
                if (shift) { Push("Hile denemesi: rakip oyuncu adına zar atma isteği gönderildi.", Color.white); ntm.DemoCheatSpoof(); }
                else { Push("Hile denemesi: 3 kare öteye tek adımda gitme isteği gönderildi.", Color.white); ntm.DemoCheatTeleport(); }
            }
            if (kb.f8Key.wasPressedThisFrame)
            {
                bool isServer = FogfieldNetworkManager.Instance != null && FogfieldNetworkManager.Instance.IsHost;
                Push(isServer ? "Admin: +5 puan (bu makine sunucu olduğu için doğrudan uygulandı)." : "Admin isteği: +5 puan gönderildi.", Color.white);
                ntm.RequestAdminScore(5);
            }
        }

        private void ToggleLatency()
        {
            var nm = FogfieldNetworkManager.Instance != null ? FogfieldNetworkManager.Instance.NetworkManager : null;
            var sim = nm != null && nm.TransportManager != null ? nm.TransportManager.LatencySimulator : null;
            if (sim == null) return;
            bool on = !sim.GetEnabled();
            sim.SetLatency(SimulatedLatencyMs);
            sim.SetEnabled(on);
            Push(on ? $"Gecikme testi AÇIK: her pakete +{SimulatedLatencyMs} ms." : "Gecikme testi KAPALI.", Color.cyan);
        }

        private void EnsureStyles()
        {
            if (_box != null) return;
            var bg = new Texture2D(1, 1);
            bg.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.62f));
            bg.Apply();
            _box = new GUIStyle(GUI.skin.box) { normal = { background = bg }, padding = new RectOffset(10, 10, 8, 8) };
            _title = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.55f, 0.9f, 1f) } };
            _label = new GUIStyle(GUI.skin.label) { fontSize = 14, normal = { textColor = Color.white } };
            _msg = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold, wordWrap = true, alignment = TextAnchor.MiddleCenter };
        }

        private void OnGUI()
        {
            EnsureStyles();
            var mgr = FogfieldNetworkManager.Instance;
            var nm = mgr != null ? mgr.NetworkManager : null;

            // Messages: big and centred at the top, so they read in the video.
            float y = 12f;
            foreach (var m in _messages)
            {
                var r = new Rect(Screen.width * 0.5f - 330f, y, 660f, 44f);
                GUI.Box(r, GUIContent.none, _box);
                _msg.normal.textColor = m.Color;
                GUI.Label(r, m.Text, _msg);
                y += 48f;
            }

            if (!_visible || mgr == null || nm == null) return;

            string arch = NetArchitecture.IsDedicated ? "DEDICATED SERVER" : "LISTEN SERVER";
            string role;
            if (mgr.IsDedicatedServer) role = "Dedicated server (oyuncu yok)";
            else if (nm.IsServerStarted) role = $"HOST = sunucu + oyuncu {mgr.LocalPlayerSlotIndex + 1}";
            else if (nm.IsClientStarted) role = (NetArchitecture.IsDedicated ? "Client" : "Guest") + (mgr.LocalPlayerSlotIndex >= 0 ? $" · oyuncu {mgr.LocalPlayerSlotIndex + 1}" : "");
            else role = "Bağlı değil";

            string rtt = "—";
            if (nm.IsServerStarted && nm.IsClientStarted) rtt = $"{nm.TimeManager.RoundTripTime} ms (host kendi sunucusu)";
            else if (nm.IsClientStarted) rtt = $"{nm.TimeManager.RoundTripTime} ms";

            var sim = nm.TransportManager != null ? nm.TransportManager.LatencySimulator : null;
            bool lagOn = sim != null && sim.GetEnabled();
            var ntm = NetworkTurnManager.Instance;
            string confirm = ntm != null && ntm.IsWaitingForServer ? "sunucu onayı bekleniyor…"
                : NetworkTurnManager.LastConfirmMs >= 0 ? $"{NetworkTurnManager.LastConfirmMs} ms" : "—";

            var panel = new Rect(12f, Screen.height - 196f, 430f, 184f);
            GUILayout.BeginArea(panel, _box);
            GUILayout.Label(arch, _title);
            GUILayout.Label("Rol: " + role, _label);
            GUILayout.Label("RTT: " + rtt, _label);
            GUILayout.Label($"Gecikme testi (F10): {(lagOn ? $"AÇIK +{SimulatedLatencyMs} ms" : "kapalı")}", _label);
            GUILayout.Label("Son isteğin sunucu onayı: " + confirm, _label);
            GUILayout.Label("F9 hile: 3 kare zıpla · Shift+F9 rakip adına · F8 admin +5 · F1 gizle", _label);
            GUILayout.EndArea();
        }
    }
}
