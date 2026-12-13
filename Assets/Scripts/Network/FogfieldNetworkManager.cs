using System;
using System.Collections.Generic;
using UnityEngine;
using FishNet;
using FishNet.Managing;
using FishNet.Connection;
using FishNet.Transporting;
using FishNet.Transporting.Tugboat;
using AncientTree.Core;
using AncientTree.Board;
using AncientTree.UI;

namespace AncientTree.Network
{
    /// <summary>
    /// Manages FishNet Server & Client life cycles, room discovery,
    /// dynamic room codes, lobby slot synchronization, and Tugboat configuration.
    /// Conforms to .antigravity/skills (Architecture, Networking/FishNet, State Sync).
    /// </summary>
    public class FogfieldNetworkManager : MonoBehaviour
    {
        public static FogfieldNetworkManager Instance { get; private set; }

        [Header("FishNet Core")]
        [SerializeField] private NetworkManager _networkManager;
        public NetworkManager NetworkManager => _networkManager;

        [Header("Network Config")]
        [SerializeField] private string _defaultHostAddress = "127.0.0.1";

        // Current Room State
        public RoomInfo CurrentRoom { get; private set; }
        private bool _isHostMode = false;
        private int _localPlayerSlotIndex = -1;

        /// <summary>True on the machine that runs the server (listen host or dedicated server). Name kept from the listen-only version.</summary>
        public bool IsHost => _isHostMode || (_networkManager != null && _networkManager.IsServerStarted);
        public bool IsClient => _networkManager != null && _networkManager.IsClientStarted;
        public bool IsOnline => IsHost || IsClient;
        public int LocalClientId => _networkManager != null && _networkManager.ClientManager != null && _networkManager.ClientManager.Connection != null ? _networkManager.ClientManager.Connection.ClientId : -1;
        /// <summary>Seat this machine plays. A dedicated server plays no seat (-1).</summary>
        public int LocalPlayerSlotIndex => _isDedicated ? -1 : IsHost ? 0 : _localPlayerSlotIndex;

        /// <summary>True when this process is a dedicated server: it runs the game but has no local player.</summary>
        public bool IsDedicatedServer => _isDedicated;
        private bool _isDedicated;

        // A listen host owns seat 0; on a dedicated server every seat is for a remote client.
        private int FirstGuestSlot => _isDedicated ? 0 : 1;

        // Seats whose player dropped mid-match (a bot plays them). A player who joins late takes one back.
        private readonly Dictionary<int, string> _reconnectSeats = new Dictionary<int, string>();

        // Kept so a late joiner can rebuild the same board.
        private ServerMatchStartBroadcast _lastMatch;

        public NetworkPlayerSlotInfo[] PlayerSlots { get; } = new NetworkPlayerSlotInfo[4];

        // Events for UI & Gameplay
        public event Action<List<RoomInfo>> OnRoomListUpdated;
        public event Action<NetworkPlayerSlotInfo[]> OnPlayerSlotsChanged;
        public event Action<string> OnConnectionFailed;
        public event Action<string> OnKickedFromRoom;
        public event Action<string> OnRoomDisbanded;
        public event Action<int> OnCountdownStarted;
        public event Action OnCountdownCancelled;
        public event Action OnJoinedLobby;
        public event Action OnLeftLobby;
        public event Action<NetworkMatchSeedData> OnMatchStartTriggered;

        // Pending client credentials
        private string _pendingRoomCode = "";
        private string _pendingPassword = "";

        // Discovered active rooms (no mock rooms)
        private readonly List<RoomInfo> _discoveredRooms = new List<RoomInfo>();

        // LAN discovery (UDP broadcast). Without it, joining by room code only worked on the host's own PC.
        private LanRoomDiscovery _discovery;

        // Set while WE are deliberately disconnecting, so "Stopped" isn't reported as a connection error.
        private bool _leavingIntentionally;
        private bool _exitingMatch;

        private bool IsMatchActive => NetworkTurnManager.Instance != null && NetworkTurnManager.Instance.IsOnlineMatchActive;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;

            if (_networkManager == null)
                _networkManager = InstanceFinder.NetworkManager;

            ResetSlots();
            _discoveredRooms.Clear();
        }

        // Latency: messages leave on the network tick, so a 30 Hz tick adds up to ~33 ms per direction on top of
        // the real delay. 60 Hz halves that waiting; this is a turn-based game, so the extra bandwidth is tiny.
        private const ushort NetworkTickRate = 60;

        private void Start()
        {
            if (_networkManager != null && _networkManager.TimeManager != null &&
                !_networkManager.IsServerStarted && !_networkManager.IsClientStarted)
                _networkManager.TimeManager.SetTickRate(NetworkTickRate);
            RegisterFishNetEvents();

            _discovery = new LanRoomDiscovery();
            _discovery.RoomFound += HandleDiscoveryServerFound;
            _discovery.RoomLost += HandleDiscoveryServerLost;
            _discovery.StartListening();
        }

        private void Update()
        {
            if (_discovery == null) return;
            if (_isHostMode && _networkManager != null && _networkManager.IsServerStarted)
                _discovery.SetAdvert(BuildAdvert());
            else
                _discovery.SetAdvert(null);
            _discovery.Tick(Time.unscaledTime);
        }

        private LanRoomAdvert BuildAdvert()
        {
            var r = CurrentRoom;
            return new LanRoomAdvert
            {
                RoomId = r.RoomId,
                RoomCode = r.RoomCode,
                RoomName = r.RoomName,
                HostName = r.HostName,
                Port = r.Port,
                CurrentPlayers = r.CurrentPlayers,
                MaxPlayers = r.MaxPlayers,
                TargetScore = r.TargetScore,
                IsPasswordProtected = r.IsPasswordProtected,
                InMatch = IsMatchActive
            };
        }

        /// <summary>
        /// Server-side authority check: may this remote connection act for this player index?
        /// (Host-local actions never come through here; they call the Process* methods directly.)
        /// </summary>
        public bool ConnectionControlsPlayer(int clientId, int playerIndex)
        {
            if (playerIndex < 0 || playerIndex >= PlayerSlots.Length) return false;
            var slot = PlayerSlots[playerIndex];
            return slot.IsOccupied && !slot.IsBot && slot.ClientId == clientId;
        }

        /// <summary>Leaves an in-progress online match and lands the player in the room browser with a message.</summary>
        private void ExitMatchToLobby()
        {
            if (_exitingMatch) return;
            var gm = GameManager.Instance;
            if (gm == null || (gm.CurrentState != GameState.Gameplay && gm.CurrentState != GameState.GameOver)) return;
            _exitingMatch = true;
            try
            {
                gm.ReturnToMainMenu();
                LobbyMenuController.Instance?.OpenLobby();
            }
            finally { _exitingMatch = false; }
        }

        private void RegisterFishNetEvents()
        {
            if (_networkManager == null)
                _networkManager = InstanceFinder.NetworkManager;

            if (_networkManager == null) return;

            if (_networkManager.ServerManager != null)
            {
                _networkManager.ServerManager.OnRemoteConnectionState += HandleRemoteConnectionState;
                _networkManager.ServerManager.RegisterBroadcast<ClientReadyBroadcast>(HandleClientReadyReceived);
                _networkManager.ServerManager.RegisterBroadcast<ClientJoinRequestBroadcast>(HandleClientJoinRequestReceived);
                _networkManager.ServerManager.RegisterBroadcast<ClientSlotChangeRequestBroadcast>(HandleClientSlotChangeRequestReceived);
            }

            if (_networkManager.ClientManager != null)
            {
                _networkManager.ClientManager.OnClientConnectionState += HandleClientConnectionState;
                _networkManager.ClientManager.RegisterBroadcast<LobbyStateBroadcast>(HandleLobbyStateReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerJoinResultBroadcast>(HandleServerJoinResultReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerKickBroadcast>(HandleServerKickReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerRoomDisbandedBroadcast>(HandleServerRoomDisbandedReceived);
                _networkManager.ClientManager.RegisterBroadcast<LobbyCountdownBroadcast>(HandleCountdownBroadcastReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerMatchStartBroadcast>(HandleServerMatchStartReceived);
            }
        }

        private void OnDestroy()
        {
            _discovery?.Dispose();
            _discovery = null;

            if (_networkManager != null)
            {
                if (_networkManager.ServerManager != null)
                {
                    _networkManager.ServerManager.OnRemoteConnectionState -= HandleRemoteConnectionState;
                    _networkManager.ServerManager.UnregisterBroadcast<ClientReadyBroadcast>(HandleClientReadyReceived);
                    _networkManager.ServerManager.UnregisterBroadcast<ClientJoinRequestBroadcast>(HandleClientJoinRequestReceived);
                    _networkManager.ServerManager.UnregisterBroadcast<ClientSlotChangeRequestBroadcast>(HandleClientSlotChangeRequestReceived);
                }
                if (_networkManager.ClientManager != null)
                {
                    _networkManager.ClientManager.OnClientConnectionState -= HandleClientConnectionState;
                    _networkManager.ClientManager.UnregisterBroadcast<LobbyStateBroadcast>(HandleLobbyStateReceived);
                    _networkManager.ClientManager.UnregisterBroadcast<ServerJoinResultBroadcast>(HandleServerJoinResultReceived);
                    _networkManager.ClientManager.UnregisterBroadcast<ServerKickBroadcast>(HandleServerKickReceived);
                    _networkManager.ClientManager.UnregisterBroadcast<ServerRoomDisbandedBroadcast>(HandleServerRoomDisbandedReceived);
                    _networkManager.ClientManager.UnregisterBroadcast<LobbyCountdownBroadcast>(HandleCountdownBroadcastReceived);
                    _networkManager.ClientManager.UnregisterBroadcast<ServerMatchStartBroadcast>(HandleServerMatchStartReceived);
                }
            }
        }

        private void HandleDiscoveryServerFound(RoomInfo room)
        {
            int idx = _discoveredRooms.FindIndex(r => r.RoomCode == room.RoomCode);
            if (idx >= 0)
            {
                _discoveredRooms[idx] = room;
            }
            else
            {
                _discoveredRooms.Add(room);
            }
            OnRoomListUpdated?.Invoke(GetAvailableRooms());
        }

        private void HandleDiscoveryServerLost(string roomCode)
        {
            _discoveredRooms.RemoveAll(r => r.RoomCode == roomCode);
            OnRoomListUpdated?.Invoke(GetAvailableRooms());
        }

        private void ResetSlots()
        {
            for (int i = 0; i < 4; i++)
            {
                PlayerSlots[i] = new NetworkPlayerSlotInfo(i, "Boş Koltuk", -1, false, false);
            }
        }

        public List<RoomInfo> GetAvailableRooms()
        {
            return new List<RoomInfo>(_discoveredRooms);
        }

        public void RefreshRooms()
        {
            OnRoomListUpdated?.Invoke(GetAvailableRooms());
        }

        public static string GenerateRoomCode()
        {
            const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            var rng = new System.Random();
            char[] code = new char[6];
            for (int i = 0; i < 6; i++)
            {
                code[i] = chars[rng.Next(chars.Length)];
            }
            return new string(code);
        }

        // --- Dedicated Server (no local player) ---
        /// <summary>
        /// Starts only the server side: no local client, no seat for this machine.
        /// Players join with this machine's IP and <paramref name="port"/>; the match starts when the room is full.
        /// </summary>
        public bool StartDedicatedServer(ushort port, int maxPlayers, int targetScore)
        {
            if (_networkManager == null) _networkManager = InstanceFinder.NetworkManager;
            if (_networkManager == null) return false;

            ConfigureTugboat("127.0.0.1", port, asServer: true);
            _leavingIntentionally = false;
            if (!_networkManager.ServerManager.StartConnection()) return false;

            _isHostMode = true;
            _isDedicated = true;
            _localPlayerSlotIndex = -1;
            _reconnectSeats.Clear();

            maxPlayers = Mathf.Clamp(maxPlayers, 2, 4);
            CurrentRoom = new RoomInfo(Guid.NewGuid().ToString().Substring(0, 8), GenerateRoomCode(), "Dedicated Server",
                GetLocalIPv4(), port, 0, maxPlayers, targetScore, false, "", 5, "Server");
            ResetDedicatedSlots();
            return true;
        }

        private void ResetDedicatedSlots()
        {
            for (int i = 0; i < 4; i++)
                PlayerSlots[i] = new NetworkPlayerSlotInfo(i, i < CurrentRoom.MaxPlayers ? "Boş Koltuk" : "[KAPALI]", -1, false, false, isOccupied: false);
            UpdateOccupiedPlayerCount();
            OnPlayerSlotsChanged?.Invoke(PlayerSlots);
        }

        /// <summary>Dedicated server: everyone left, so drop the finished/abandoned match and wait for new players.</summary>
        private void ResetDedicatedRoom()
        {
            Debug.Log("[Server] All players left. Resetting the room and waiting for new players.");
            NetworkTurnManager.Instance?.SetOnlineMatchActive(false);
            _reconnectSeats.Clear();
            MapGenerator.Instance?.ClearExistingTiles();
            TurnManager.Instance?.CleanupGame();
            GameManager.Instance?.SetGameState(GameState.MainMenu);
            ResetDedicatedSlots();
        }

        private static string GetLocalIPv4()
        {
            try
            {
                foreach (var ip in System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName()).AddressList)
                    if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) return ip.ToString();
            }
            catch { }
            return "127.0.0.1";
        }

        // --- Host (Create Room) ---
        public bool StartHostRoom(string roomName, int maxPlayers, int targetScore, bool isPasswordProtected = false, string password = "", ushort port = 0)
        {
            if (NetArchitecture.IsDedicated)
            {
                // This version has no host: the game runs on a separate server program.
                OnConnectionFailed?.Invoke("Bu sürümde host yok. Dedicated server'a IP:port ile bağlanın (ör. 192.168.1.20:7790).");
                return false;
            }
            if (_networkManager == null) _networkManager = InstanceFinder.NetworkManager;
            if (_networkManager == null)
            {
                OnConnectionFailed?.Invoke("FishNet NetworkManager bulunamadı!");
                return false;
            }

            if (port == 0) port = NetArchitecture.DefaultPort;

            // Configure Tugboat as server (listen on all interfaces) and local client
            ConfigureTugboat("127.0.0.1", port, asServer: true);

            _leavingIntentionally = false;

            // Start Server & Client
            bool serverStarted = _networkManager.ServerManager.StartConnection();
            bool clientStarted = _networkManager.ClientManager.StartConnection();

            if (serverStarted && clientStarted)
            {
                _isHostMode = true;
                _localPlayerSlotIndex = 0;
                string code = GenerateRoomCode();
                string hostName = PlayerPrefs.GetString("PlayerName", "Host (Sen)");
                if (string.IsNullOrEmpty(hostName)) hostName = "Host (Sen)";
                string localIp = "127.0.0.1";
                try
                {
                    foreach (var ip in System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName()).AddressList)
                    {
                        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                        {
                            localIp = ip.ToString();
                            break;
                        }
                    }
                }
                catch { }

                CurrentRoom = new RoomInfo(Guid.NewGuid().ToString().Substring(0, 8), code, roomName, localIp, port, 1, maxPlayers, targetScore, isPasswordProtected, password, 5, hostName);

                ResetSlots();
                int hostClientId = 0;
                if (_networkManager != null && _networkManager.ClientManager != null && _networkManager.ClientManager.Connection != null)
                {
                    hostClientId = _networkManager.ClientManager.Connection.ClientId;
                }
                if (hostClientId < 0) hostClientId = 0;

                // Host takes slot 0 explicitly - guaranteed occupied, ready, host
                PlayerSlots[0] = new NetworkPlayerSlotInfo(0, hostName, hostClientId, true, true, isOccupied: true);

                // Strictly initialize remaining slots as Empty
                for (int i = 1; i < maxPlayers; i++)
                {
                    PlayerSlots[i] = new NetworkPlayerSlotInfo(i, "Boş Koltuk", -1, false, false, isOccupied: false);
                }
                // Mark unused slots beyond maxPlayers as Closed
                for (int i = maxPlayers; i < 4; i++)
                {
                    PlayerSlots[i] = new NetworkPlayerSlotInfo(i, "[KAPALI]", -1, false, false, isOccupied: false);
                }

                OnJoinedLobby?.Invoke();
                OnPlayerSlotsChanged?.Invoke(PlayerSlots);

                // Add to discovered rooms
                _discoveredRooms.RemoveAll(r => r.Port == port);
                _discoveredRooms.Insert(0, CurrentRoom);
                OnRoomListUpdated?.Invoke(GetAvailableRooms());

                return true;
            }
            else
            {
                OnConnectionFailed?.Invoke("Host başlatılamadı. Port meşgul olabilir.");
                return false;
            }
        }

        // --- Join Room with Room Code or IP ---
        public bool JoinByRoomCode(string inputCode, string password = "")
        {
            if (string.IsNullOrWhiteSpace(inputCode))
            {
                OnConnectionFailed?.Invoke("Lütfen geçerli bir oda kodu veya IP adresi girin!");
                return false;
            }

            string code = inputCode.Trim().ToUpperInvariant();

            // 1. Check in discovered rooms by RoomCode or HostAddress
            var found = _discoveredRooms.Find(r => (r.RoomCode != null && r.RoomCode.Equals(code, StringComparison.OrdinalIgnoreCase)) ||
                                                 (r.HostAddress != null && r.HostAddress.Equals(code, StringComparison.OrdinalIgnoreCase)));
            if (!string.IsNullOrEmpty(found.RoomCode))
            {
                return JoinRoom(found.HostAddress, found.Port, found.RoomCode, password);
            }

            // 2. Direct IP / IP:Port fallback (e.g. "192.168.1.35", "192.168.1.35:7770", "localhost")
            if (code.Contains(".") || code.Contains(":") || code.Equals("LOCALHOST", StringComparison.OrdinalIgnoreCase))
            {
                string ip = code.Equals("LOCALHOST", StringComparison.OrdinalIgnoreCase) ? "127.0.0.1" : code;
                ushort port = NetArchitecture.DefaultPort;
                if (ip.Contains(":"))
                {
                    var parts = ip.Split(':');
                    ip = parts[0];
                    if (parts.Length > 1 && ushort.TryParse(parts[1], out ushort p)) port = p;
                }
                return JoinRoom(ip, port, code, password);
            }

            // 3. Not found in discovered rooms
            OnConnectionFailed?.Invoke($"'{code}' kodlu oda bulunamadı.\nLütfen oda kodunu veya IP adresini kontrol edin.");
            return false;
        }

        // --- Join Room (Client) ---
        public bool JoinRoom(string address, ushort port = 0, string roomCode = null, string password = "")
        {
            if (_networkManager == null) _networkManager = InstanceFinder.NetworkManager;
            if (_networkManager == null)
            {
                OnConnectionFailed?.Invoke("FishNet NetworkManager bulunamadı!");
                return false;
            }

            if (string.IsNullOrEmpty(address)) address = _defaultHostAddress;
            if (port == 0) port = NetArchitecture.DefaultPort;

            _pendingRoomCode = !string.IsNullOrEmpty(roomCode) ? roomCode : "ONLINE";
            _pendingPassword = password ?? "";

            ConfigureTugboat(address, port, asServer: false);

            _leavingIntentionally = false;
            bool clientStarted = _networkManager.ClientManager.StartConnection();
            if (clientStarted)
            {
                string code = !string.IsNullOrEmpty(roomCode) ? roomCode : "ONLINE";
                CurrentRoom = new RoomInfo("client_room", code, $"Oda [{code}]", address, port, 1, 4, 50, false, "", 20);
                ResetSlots();
                OnJoinedLobby?.Invoke();
                return true;
            }
            else
            {
                OnConnectionFailed?.Invoke("Sunucuya bağlanılamadı.");
                return false;
            }
        }

        // --- Leave / Disconnect ---
        public void LeaveRoom()
        {
            _leavingIntentionally = true;
            if (_networkManager != null)
            {
                if (IsHost)
                {
                    if (_networkManager.ServerManager != null && _networkManager.IsServerStarted)
                    {
                        // Notify all clients that room is disbanded
                        _networkManager.ServerManager.Broadcast(new ServerRoomDisbandedBroadcast
                        {
                            Reason = "Oda kurucusu ayrıldığı için oda kapatıldı."
                        }, false);

                        _networkManager.ServerManager.StopConnection(true);
                    }
                    if (_networkManager.ClientManager != null && _networkManager.IsClientStarted)
                        _networkManager.ClientManager.StopConnection();
                }
                else
                {
                    if (_networkManager.ClientManager != null && _networkManager.IsClientStarted)
                        _networkManager.ClientManager.StopConnection();
                }
            }

            _discoveredRooms.RemoveAll(r => r.RoomCode == CurrentRoom.RoomCode);
            _isHostMode = false;
            _isDedicated = false;
            _reconnectSeats.Clear();
            _localPlayerSlotIndex = -1;
            NetworkTurnManager.Instance?.SetOnlineMatchActive(false);
            ResetSlots();
            OnLeftLobby?.Invoke();
            OnRoomListUpdated?.Invoke(GetAvailableRooms());
        }

        // --- Bot Management (Host Only) ---
        private static readonly string[] BotNames = new string[] { "Mekanik-1", "Kızıl Bot", "Orman Robotu", "Altın Bot" };

        private void UpdateOccupiedPlayerCount()
        {
            int occupied = 0;
            for (int i = 0; i < 4; i++)
            {
                if (PlayerSlots[i].IsOccupied) occupied++;
            }
            var room = CurrentRoom;
            room.CurrentPlayers = occupied;
            CurrentRoom = room;
        }

        public void AddBot(int slotIndex)
        {
            if (!IsHost || slotIndex <= 0 || slotIndex >= 4) return;
            if (slotIndex >= CurrentRoom.MaxPlayers) return;
            if (PlayerSlots[slotIndex].IsOccupied) return;

            string bName = BotNames[(slotIndex - 1) % BotNames.Length];
            PlayerSlots[slotIndex] = new NetworkPlayerSlotInfo(slotIndex, bName, -2, true, false);

            UpdateOccupiedPlayerCount();
            BroadcastLobbyState();
            OnPlayerSlotsChanged?.Invoke(PlayerSlots);
            CheckCountdownTrigger();
        }

        public void RemoveBot(int slotIndex)
        {
            if (!IsHost || slotIndex <= 0 || slotIndex >= 4) return;
            if (!PlayerSlots[slotIndex].IsBot) return;

            PlayerSlots[slotIndex] = new NetworkPlayerSlotInfo(slotIndex, "Boş Koltuk", -1, false, false);

            UpdateOccupiedPlayerCount();
            BroadcastLobbyState();
            OnPlayerSlotsChanged?.Invoke(PlayerSlots);
            CheckCountdownTrigger();
        }

        // --- Countdown Management (Synchronized 3-2-1) ---
        private bool _isCountdownActive = false;
        private Coroutine _countdownRoutine;

        public void CheckCountdownTrigger()
        {
            if (!IsHost) return;
            // BUGFIX: a player who drops mid-match leaves a ready bot seat behind; that must not start a second match.
            if (IsMatchActive) return;

            int occupied = 0;
            int ready = 0;
            for (int i = 0; i < CurrentRoom.MaxPlayers; i++)
            {
                if (PlayerSlots[i].IsOccupied)
                {
                    occupied++;
                    if (PlayerSlots[i].IsReady) ready++;
                }
            }

            if (occupied >= 2 && ready == occupied)
            {
                if (!_isCountdownActive)
                {
                    _isCountdownActive = true;
                    if (_networkManager != null && _networkManager.ServerManager != null && _networkManager.IsServerStarted)
                    {
                        _networkManager.ServerManager.Broadcast(new LobbyCountdownBroadcast
                        {
                            Action = CountdownAction.Start,
                            TotalSeconds = 3
                        }, false);
                    }
                    OnCountdownStarted?.Invoke(3);
                    _countdownRoutine = StartCoroutine(HostCountdownRoutine());
                }
            }
            else
            {
                if (_isCountdownActive)
                {
                    _isCountdownActive = false;
                    if (_countdownRoutine != null)
                    {
                        StopCoroutine(_countdownRoutine);
                        _countdownRoutine = null;
                    }
                    if (_networkManager != null && _networkManager.ServerManager != null && _networkManager.IsServerStarted)
                    {
                        _networkManager.ServerManager.Broadcast(new LobbyCountdownBroadcast
                        {
                            Action = CountdownAction.Cancel,
                            TotalSeconds = 0
                        }, false);
                    }
                    OnCountdownCancelled?.Invoke();
                }
            }
        }

        private System.Collections.IEnumerator HostCountdownRoutine()
        {
            yield return new WaitForSeconds(3.8f);
            if (_isCountdownActive && IsHost)
            {
                _isCountdownActive = false;
                _countdownRoutine = null;
                TriggerStartGame();
            }
        }

        // --- Host Kicks a Player ---
        public void KickPlayer(int slotIndex)
        {
            if (!IsHost || slotIndex <= 0 || slotIndex >= 4) return;
            if (!PlayerSlots[slotIndex].IsOccupied) return;

            int targetClientId = PlayerSlots[slotIndex].ClientId;
            if (_networkManager != null && _networkManager.ServerManager != null)
            {
                if (_networkManager.ServerManager.Clients.TryGetValue(targetClientId, out NetworkConnection conn))
                {
                    _networkManager.ServerManager.Broadcast(conn, new ServerKickBroadcast
                    {
                        Reason = "Oda kurucusu tarafından odadan atıldınız."
                    }, false);
                    conn.Disconnect(false); // graceful: flush the reason message first
                }
            }

            PlayerSlots[slotIndex] = new NetworkPlayerSlotInfo(slotIndex, "Boş Koltuk", -1, false, false);
            UpdateOccupiedPlayerCount();
            BroadcastLobbyState();
            OnPlayerSlotsChanged?.Invoke(PlayerSlots);
            CheckCountdownTrigger();
        }

        // --- Interactive Slot Change Request ---
        public void RequestSlotChange(int targetSlotIndex)
        {
            if (targetSlotIndex < 0 || targetSlotIndex >= 4) return;
            if (targetSlotIndex >= CurrentRoom.MaxPlayers) return;

            if (IsHost)
            {
                // Host swaps slots authoritatively
                if (PlayerSlots[targetSlotIndex].IsOccupied) return;
                int curHostSlot = -1;
                for (int i = 0; i < 4; i++)
                {
                    if (PlayerSlots[i].IsHost) { curHostSlot = i; break; }
                }
                if (curHostSlot != -1 && curHostSlot != targetSlotIndex)
                {
                    var old = PlayerSlots[curHostSlot];
                    PlayerSlots[targetSlotIndex] = new NetworkPlayerSlotInfo(targetSlotIndex, old.PlayerName, old.ClientId, old.IsReady, true);
                    PlayerSlots[curHostSlot] = new NetworkPlayerSlotInfo(curHostSlot, "Boş Koltuk", -1, false, false);
                    BroadcastLobbyState();
                    OnPlayerSlotsChanged?.Invoke(PlayerSlots);
                }
            }
            else if (IsClient)
            {
                if (_networkManager != null && _networkManager.ClientManager != null)
                {
                    _networkManager.ClientManager.Broadcast(new ClientSlotChangeRequestBroadcast
                    {
                        TargetSlotIndex = targetSlotIndex
                    });
                }
            }
        }

        // --- Toggle Ready ---
        public void SetLocalReady(bool isReady)
        {
            if (IsHost)
            {
                // Host sets their slot ready directly
                for (int i = 0; i < 4; i++)
                {
                    if (PlayerSlots[i].IsHost)
                    {
                        var slot = PlayerSlots[i];
                        slot.IsReady = isReady;
                        PlayerSlots[i] = slot;
                        break;
                    }
                }

                BroadcastLobbyState();
                OnPlayerSlotsChanged?.Invoke(PlayerSlots);
                CheckCountdownTrigger();
            }
            else if (IsClient)
            {
                if (_networkManager != null && _networkManager.ClientManager != null)
                {
                    _networkManager.ClientManager.Broadcast(new ClientReadyBroadcast { IsReady = isReady });
                }

                int myClientId = LocalClientId;
                for (int i = 0; i < 4; i++)
                {
                    if (PlayerSlots[i].ClientId == myClientId)
                    {
                        var slot = PlayerSlots[i];
                        slot.IsReady = isReady;
                        PlayerSlots[i] = slot;
                        break;
                    }
                }
                OnPlayerSlotsChanged?.Invoke(PlayerSlots);
            }
        }

        private void BroadcastLobbyState()
        {
            if (_networkManager != null && _networkManager.ServerManager != null && _networkManager.IsServerStarted)
            {
                var sanitized = CurrentRoom;
                sanitized.Password = ""; // Never leak host password over the network
                _networkManager.ServerManager.Broadcast(new LobbyStateBroadcast
                {
                    Slots = PlayerSlots,
                    Room = sanitized
                });
            }
        }

        private int AssignFirstAvailableSlot(int clientId, string playerName)
        {
            // 1. Check if this client already has an assigned slot
            for (int i = FirstGuestSlot; i < CurrentRoom.MaxPlayers; i++)
            {
                if (PlayerSlots[i].ClientId == clientId)
                {
                    if (!string.IsNullOrEmpty(playerName))
                    {
                        var cur = PlayerSlots[i];
                        cur.PlayerName = playerName;
                        PlayerSlots[i] = cur;
                    }
                    return i;
                }
            }

            // 2. Assign to first unoccupied, non-bot slot
            for (int i = FirstGuestSlot; i < CurrentRoom.MaxPlayers; i++)
            {
                if (!PlayerSlots[i].IsOccupied && !PlayerSlots[i].IsBot && PlayerSlots[i].ClientId == -1)
                {
                    string pName = !string.IsNullOrEmpty(playerName) ? playerName : $"Misafir #{clientId}";
                    // Dedicated: nobody sits at the server to press Ready, so a joined player is ready at once
                    // and the match starts as soon as the room is full.
                    PlayerSlots[i] = new NetworkPlayerSlotInfo(i, pName, clientId, _isDedicated, false);
                    return i;
                }
            }

            return -1; // Room full
        }

        // --- Server Receives ClientJoinRequestBroadcast ---
        private void HandleClientJoinRequestReceived(NetworkConnection conn, ClientJoinRequestBroadcast msg, Channel channel)
        {
            try
            {
                if (!IsHost) return;

                // Guard against Host connection sending join request (a dedicated server has no local client)
                if (_networkManager != null && _networkManager.IsClientStarted && _networkManager.ClientManager.Connection != null &&
                    conn.ClientId == _networkManager.ClientManager.Connection.ClientId)
                {
                    return;
                }

                // Password check
                if (CurrentRoom.IsPasswordProtected)
                {
                    if (string.IsNullOrEmpty(msg.Password) || msg.Password != CurrentRoom.Password)
                    {
                        if (_networkManager != null && _networkManager.ServerManager != null)
                        {
                            _networkManager.ServerManager.Broadcast(conn, new ServerJoinResultBroadcast
                            {
                                Success = false,
                                Message = "Hatalı Şifre! Odaya girilemedi."
                            }, false);
                        }
                        conn.Disconnect(false); // graceful: flush the reason message first
                        return;
                    }
                }

                // Match already running: the late joiner takes back a seat whose player dropped, and gets the full state.
                if (IsMatchActive)
                {
                    HandleLateJoin(conn, msg.PlayerName);
                    return;
                }

                int slot = AssignFirstAvailableSlot(conn.ClientId, msg.PlayerName);
                if (slot == -1)
                {
                    if (_networkManager != null && _networkManager.ServerManager != null)
                    {
                        _networkManager.ServerManager.Broadcast(conn, new ServerJoinResultBroadcast
                        {
                            Success = false,
                            Message = "Oda dolu! Katılınamadı.",
                            AssignedSlotIndex = -1
                        }, false);
                    }
                    conn.Disconnect(false); // graceful: flush the reason message first
                    return;
                }

                if (_networkManager != null && _networkManager.ServerManager != null)
                {
                    _networkManager.ServerManager.Broadcast(conn, new ServerJoinResultBroadcast
                    {
                        Success = true,
                        Message = "Bağlantı başarılı.",
                        AssignedSlotIndex = slot
                    }, false);
                }

                UpdateOccupiedPlayerCount();
                BroadcastLobbyState();
                OnPlayerSlotsChanged?.Invoke(PlayerSlots);
                CheckCountdownTrigger();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[NetworkManager] HandleClientJoinRequestReceived error: {ex}");
            }
        }

        /// <summary>
        /// Server: a player connects while a match runs. They take the first seat whose player dropped
        /// (a bot was playing it) and receive a full snapshot, so their screen shows the current game.
        /// </summary>
        private void HandleLateJoin(NetworkConnection conn, string playerName)
        {
            int seat = -1;
            foreach (var kv in _reconnectSeats) { seat = kv.Key; break; }

            if (seat < 0)
            {
                _networkManager.ServerManager.Broadcast(conn, new ServerJoinResultBroadcast
                {
                    Success = false,
                    Message = "Maç devam ediyor ve boş koltuk yok.",
                    AssignedSlotIndex = -1
                }, false);
                conn.Disconnect(false);
                return;
            }

            string name = !string.IsNullOrEmpty(playerName) ? playerName : _reconnectSeats[seat];
            _reconnectSeats.Remove(seat);
            PlayerSlots[seat] = new NetworkPlayerSlotInfo(seat, name, conn.ClientId, true, false);

            _networkManager.ServerManager.Broadcast(conn, new ServerJoinResultBroadcast
            {
                Success = true,
                Message = "Devam eden maça katıldın.",
                AssignedSlotIndex = seat
            }, false);
            BroadcastLobbyState();
            OnPlayerSlotsChanged?.Invoke(PlayerSlots);

            // Reliable + ordered: the snapshot arrives after the seat assignment above.
            NetworkTurnManager.Instance?.HandlePlayerRejoined(seat, conn, _lastMatch);
            Debug.Log($"[Network] Client {conn.ClientId} joined late and took seat {seat}.");
        }

        // --- Server Receives ClientSlotChangeRequestBroadcast ---
        private void HandleClientSlotChangeRequestReceived(NetworkConnection conn, ClientSlotChangeRequestBroadcast msg, Channel channel)
        {
            try
            {
                if (!IsHost) return;
                // Disallow slot 0 (Host reserved, listen only) and invalid slot bounds
                if (msg.TargetSlotIndex < FirstGuestSlot || msg.TargetSlotIndex >= CurrentRoom.MaxPlayers) return;
                if (PlayerSlots[msg.TargetSlotIndex].IsOccupied || PlayerSlots[msg.TargetSlotIndex].IsBot) return; // Slot already taken!

                int curSlot = -1;
                for (int i = FirstGuestSlot; i < 4; i++)
                {
                    if (PlayerSlots[i].ClientId == conn.ClientId)
                    {
                        curSlot = i;
                        break;
                    }
                }

                if (curSlot != -1 && curSlot != msg.TargetSlotIndex)
                {
                    var old = PlayerSlots[curSlot];
                    PlayerSlots[msg.TargetSlotIndex] = new NetworkPlayerSlotInfo(msg.TargetSlotIndex, old.PlayerName, old.ClientId, old.IsReady, false);
                    PlayerSlots[curSlot] = new NetworkPlayerSlotInfo(curSlot, "Boş Koltuk", -1, false, false);
                    BroadcastLobbyState();
                    OnPlayerSlotsChanged?.Invoke(PlayerSlots);

                    if (_networkManager != null && _networkManager.ServerManager != null)
                    {
                        _networkManager.ServerManager.Broadcast(conn, new ServerJoinResultBroadcast
                        {
                            Success = true,
                            Message = "Koltuk değiştirildi.",
                            AssignedSlotIndex = msg.TargetSlotIndex
                        }, false);
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[NetworkManager] HandleClientSlotChangeRequestReceived error: {ex}");
            }
        }

        // --- Server receives ClientReadyBroadcast ---
        private void HandleClientReadyReceived(NetworkConnection conn, ClientReadyBroadcast msg, Channel channel)
        {
            try
            {
                if (!IsHost) return;

                for (int i = 0; i < 4; i++)
                {
                    if (PlayerSlots[i].ClientId == conn.ClientId)
                    {
                        var slot = PlayerSlots[i];
                        slot.IsReady = msg.IsReady;
                        PlayerSlots[i] = slot;
                        break;
                    }
                }

                BroadcastLobbyState();
                OnPlayerSlotsChanged?.Invoke(PlayerSlots);
                CheckCountdownTrigger();
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[NetworkManager] HandleClientReadyReceived error: {ex}");
            }
        }

        // --- Client receives LobbyCountdownBroadcast ---
        private void HandleCountdownBroadcastReceived(LobbyCountdownBroadcast msg, Channel channel)
        {
            try
            {
                if (IsHost) return;

                if (msg.Action == CountdownAction.Start)
                {
                    OnCountdownStarted?.Invoke(msg.TotalSeconds);
                }
                else if (msg.Action == CountdownAction.Cancel)
                {
                    OnCountdownCancelled?.Invoke();
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[NetworkManager] HandleCountdownBroadcastReceived error: {ex}");
            }
        }

        // --- Client receives LobbyStateBroadcast ---
        private void HandleLobbyStateReceived(LobbyStateBroadcast msg, Channel channel)
        {
            try
            {
                if (IsHost) return;

                CurrentRoom = msg.Room;
                if (msg.Slots != null)
                {
                    int myId = LocalClientId;
                    for (int i = 0; i < 4 && i < msg.Slots.Length; i++)
                    {
                        PlayerSlots[i] = msg.Slots[i];
                        // the server's slot table is the source of truth for which seat is ours
                        if (myId >= 0 && msg.Slots[i].ClientId == myId && !msg.Slots[i].IsBot)
                            _localPlayerSlotIndex = i;
                    }
                }

                OnPlayerSlotsChanged?.Invoke(PlayerSlots);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[NetworkManager] HandleLobbyStateReceived error: {ex}");
            }
        }

        // --- Client receives ServerJoinResultBroadcast ---
        private void HandleServerJoinResultReceived(ServerJoinResultBroadcast msg, Channel channel)
        {
            try
            {
                if (IsHost) return;
                if (!msg.Success)
                {
                    LeaveRoom();
                    OnConnectionFailed?.Invoke(msg.Message);
                }
                else
                {
                    _localPlayerSlotIndex = msg.AssignedSlotIndex;
                    Debug.Log($"[NetworkManager] Odaya başarıyla bağlandık. Yerel Slot İndeksi: {_localPlayerSlotIndex}");
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[NetworkManager] HandleServerJoinResultReceived error: {ex}");
            }
        }

        // --- Client receives ServerKickBroadcast ---
        private void HandleServerKickReceived(ServerKickBroadcast msg, Channel channel)
        {
            try
            {
                if (IsHost) return;
                LeaveRoom();
                ExitMatchToLobby();
                OnKickedFromRoom?.Invoke(msg.Reason);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[NetworkManager] HandleServerKickReceived error: {ex}");
            }
        }

        // --- Client receives ServerRoomDisbandedBroadcast ---
        private void HandleServerRoomDisbandedReceived(ServerRoomDisbandedBroadcast msg, Channel channel)
        {
            try
            {
                if (IsHost) return;
                LeaveRoom();
                ExitMatchToLobby();
                OnRoomDisbanded?.Invoke(msg.Reason);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[NetworkManager] HandleServerRoomDisbandedReceived error: {ex}");
            }
        }

        // --- Start Online Game (Host Only) ---
        public void TriggerStartGame()
        {
            if (!IsHost) return;

            int readyCount = 0;
            int totalOccupied = 0;
            int botMask = 0;
            for (int i = 0; i < CurrentRoom.MaxPlayers; i++)
            {
                if (PlayerSlots[i].IsOccupied)
                {
                    totalOccupied++;
                    if (PlayerSlots[i].IsReady) readyCount++;
                    if (PlayerSlots[i].IsBot) botMask |= (1 << i);
                }
            }

            if (totalOccupied < 2)
            {
                Debug.LogWarning("[Network] En az 2 oyuncu gerekli!");
                return;
            }

            // BUGFIX: the match uses player indices 0..N-1, but lobby seats can have gaps (e.g. seats 0 and 2).
            // Compact occupied seats to the front and tell every moved client its new seat BEFORE the match starts.
            botMask = CompactSlotsForMatch();

            int seed = UnityEngine.Random.Range(10000, 999999);
            var preset = MatchConfig.Preset_Standard();
            var seedData = new NetworkMatchSeedData(seed, CurrentRoom.TargetScore, preset.MountainCount, preset.GlimmerCount, totalOccupied, botMask);

            _lastMatch = new ServerMatchStartBroadcast
            {
                Seed = seed,
                TargetScore = CurrentRoom.TargetScore,
                MountainCount = preset.MountainCount,
                GlimmerCount = preset.GlimmerCount,
                PlayerCount = totalOccupied,
                BotMask = botMask
            };
            _reconnectSeats.Clear();

            // Authoritative broadcast to all connected clients (a listen host receives it through its own local client)
            if (_networkManager != null && _networkManager.ServerManager != null)
            {
                _networkManager.ServerManager.Broadcast(_lastMatch, true);
            }

            OnMatchStartTriggered?.Invoke(seedData);

            // A dedicated server has no local client to receive the broadcast, but it must run the same
            // board to validate every request, so it applies the match start itself.
            if (_networkManager != null && !_networkManager.IsClientStarted)
                HandleServerMatchStartReceived(_lastMatch, Channel.Reliable);
        }

        private int CompactSlotsForMatch()
        {
            var occupied = new List<NetworkPlayerSlotInfo>();
            for (int i = 0; i < CurrentRoom.MaxPlayers && i < 4; i++)
                if (PlayerSlots[i].IsOccupied) occupied.Add(PlayerSlots[i]);

            int botMask = 0;
            for (int i = 0; i < 4; i++)
            {
                if (i < occupied.Count)
                {
                    var src = occupied[i];
                    int oldIndex = src.SlotIndex;
                    src.SlotIndex = i;
                    PlayerSlots[i] = src;
                    if (src.IsBot) botMask |= 1 << i;

                    // notify a remote human whose seat moved (host is always seat 0 and never moves)
                    if (oldIndex != i && !src.IsBot && !src.IsHost && _networkManager != null && _networkManager.IsServerStarted &&
                        _networkManager.ServerManager.Clients.TryGetValue(src.ClientId, out NetworkConnection conn))
                    {
                        _networkManager.ServerManager.Broadcast(conn, new ServerJoinResultBroadcast
                        {
                            Success = true,
                            Message = "Koltuk düzenlendi.",
                            AssignedSlotIndex = i
                        }, false);
                    }
                }
                else
                {
                    PlayerSlots[i] = new NetworkPlayerSlotInfo(i, i < CurrentRoom.MaxPlayers ? "Boş Koltuk" : "[KAPALI]", -1, false, false, isOccupied: false);
                }
            }

            BroadcastLobbyState(); // reliable + ordered: arrives before the match-start message
            OnPlayerSlotsChanged?.Invoke(PlayerSlots);
            return botMask;
        }

        /// <summary>Builds the board and players for a match (used by a normal start and by a late join snapshot).</summary>
        public void ApplyMatchStart(ServerMatchStartBroadcast b) => HandleServerMatchStartReceived(b, Channel.Reliable);

        private void HandleServerMatchStartReceived(ServerMatchStartBroadcast b, Channel channel)
        {
            try
            {
                Debug.Log($"[Network] ServerMatchStartBroadcast Alındı: Seed={b.Seed}, Hedef={b.TargetScore}P, Oyuncular={b.PlayerCount}");

                // 1. Force close and fade out Online Lobby UI immediately
                LobbyMenuController.Instance?.CloseLobby();

                // 2. Configure match rules
                var cfg = MatchConfig.Current;
                if (cfg != null)
                {
                    cfg.TargetScore = b.TargetScore;
                    cfg.MountainCount = b.MountainCount;
                    cfg.GlimmerCount = b.GlimmerCount;
                }

                // 3. Generate identical procedural board from synchronized seed
                if (MapGenerator.Instance != null)
                {
                    MapGenerator.Instance.GenerateMap(b.Seed);
                }

                // 4. Gameplay state + online routing must be live BEFORE the first turn starts
                //    (TurnManager.StartTurn ignores calls outside Gameplay).
                GameManager.Instance?.SetGameState(GameState.Gameplay);
                NetworkTurnManager.Instance?.SetOnlineMatchActive(true);

                // 5. Initialize players in TurnManager (starts turn 0)
                if (TurnManager.Instance != null)
                {
                    var slots = new List<PlayerSlotConfig>();
                    for (int i = 0; i < b.PlayerCount; i++)
                    {
                        bool isBot = (b.BotMask & (1 << i)) != 0;
                        PlayerSlotType slotType = isBot ? PlayerSlotType.Bot : PlayerSlotType.Human;
                        Color pColor = i < TurnManager.PlayerColors.Length ? TurnManager.PlayerColors[i] : Color.white;
                        bool hasSlotName = PlayerSlots != null && i < PlayerSlots.Length && PlayerSlots[i].IsOccupied && !string.IsNullOrEmpty(PlayerSlots[i].PlayerName);
                        string name = hasSlotName ? PlayerSlots[i].PlayerName : (isBot ? $"Bot {i + 1}" : $"Oyuncu {i + 1}");
                        slots.Add(new PlayerSlotConfig(i, slotType, pColor, name));
                    }
                    TurnManager.Instance.InitializeGame(slots);
                }

            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[NetworkManager] HandleServerMatchStartReceived error: {ex}");
            }
        }



        private void ConfigureTugboat(string address, ushort port, bool asServer = false)
        {
            if (_networkManager != null && _networkManager.TransportManager != null)
            {
                var tugboat = _networkManager.TransportManager.GetTransport<Tugboat>();
                if (tugboat != null)
                {
                    tugboat.SetPort(port);
                    tugboat.SetClientAddress(address);
                    if (asServer)
                    {
                        tugboat.SetServerBindAddress("", IPAddressType.IPv4); // Binds to 0.0.0.0 (all network interfaces)
                    }
                }
            }
        }

        private void HandleRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            try
            {
                if (args.ConnectionState == RemoteConnectionState.Started)
                {
                    // Do NOT auto-assign slots here.
                    // All clients (including passwordless) send explicit ClientJoinRequestBroadcast upon connecting.
                    // This guarantees that the host's own local client connection is NEVER auto-assigned as a ghost guest.
                }
                else if (args.ConnectionState == RemoteConnectionState.Stopped)
                {
                    for (int i = FirstGuestSlot; i < 4; i++)
                    {
                        if (PlayerSlots[i].ClientId != conn.ClientId || PlayerSlots[i].IsBot) continue;

                        if (IsMatchActive)
                        {
                            // BUGFIX: mid-match the seat must stay a player, or the match stalls on their turn.
                            // A bot takes over (the server simulates it) until someone joins late and takes the seat back.
                            string name = PlayerSlots[i].PlayerName;
                            _reconnectSeats[i] = name;
                            PlayerSlots[i] = new NetworkPlayerSlotInfo(i, name + " (Bot)", -2, true, false);
                            NetworkTurnManager.Instance?.HandlePlayerDisconnected(i);
                        }
                        else
                        {
                            PlayerSlots[i] = new NetworkPlayerSlotInfo(i, "Boş Koltuk", -1, false, false);
                        }
                        break;
                    }
                    UpdateOccupiedPlayerCount();
                    BroadcastLobbyState();
                    OnPlayerSlotsChanged?.Invoke(PlayerSlots);
                    CheckCountdownTrigger();

                    if (_isDedicated && !AnyHumanSeated() &&
                        (IsMatchActive || GameManager.Instance?.CurrentState == GameState.GameOver))
                        ResetDedicatedRoom();
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[NetworkManager] HandleRemoteConnectionState error: {ex}");
            }
        }

        private bool AnyHumanSeated()
        {
            for (int i = 0; i < 4; i++)
                if (PlayerSlots[i].IsOccupied && !PlayerSlots[i].IsBot && PlayerSlots[i].ClientId >= 0) return true;
            return false;
        }

        /// <summary>
        /// Listen host closes the game window: tell the guests before the server goes away,
        /// so they see why the match ended instead of a bare timeout.
        /// </summary>
        private void OnApplicationQuit()
        {
            if (_isDedicated || _networkManager == null || !_networkManager.IsServerStarted) return;
            _networkManager.ServerManager.Broadcast(new ServerRoomDisbandedBroadcast
            {
                Reason = "Host oyunu kapattı. Host aynı zamanda sunucu olduğu için maç sona erdi."
            }, false);
        }

        private void HandleClientConnectionState(ClientConnectionStateArgs args)
        {
            try
            {
                if (args.ConnectionState == LocalConnectionState.Started)
                {
                    if (IsHost)
                    {
                        // Ensure Host slot 0 has the valid local client ID and is authoritative
                        int localId = (_networkManager != null && _networkManager.ClientManager != null && _networkManager.ClientManager.Connection != null)
                            ? _networkManager.ClientManager.Connection.ClientId : 0;
                        if (localId < 0) localId = 0;

                        var hostSlot = PlayerSlots[0];
                        hostSlot.ClientId = localId;
                        hostSlot.IsOccupied = true;
                        hostSlot.IsHost = true;
                        hostSlot.IsReady = true;
                        PlayerSlots[0] = hostSlot;

                        BroadcastLobbyState();
                        OnPlayerSlotsChanged?.Invoke(PlayerSlots);
                    }
                    else
                    {
                        // Send join request immediately
                        if (_networkManager != null && _networkManager.ClientManager != null)
                        {
                            string pName = PlayerPrefs.GetString("PlayerName", "");
                            if (string.IsNullOrEmpty(pName)) pName = "Misafir";
                            _networkManager.ClientManager.Broadcast(new ClientJoinRequestBroadcast
                            {
                                RoomCode = _pendingRoomCode,
                                Password = _pendingPassword,
                                PlayerName = pName
                            });
                        }
                        // Client awaits authoritative LobbyStateBroadcast from server before setting local slot display
                    }
                }
                else if (args.ConnectionState == LocalConnectionState.Stopped)
                {
                    bool wasIntentional = _leavingIntentionally;
                    _leavingIntentionally = false;
                    _isHostMode = false;
                    if (!IsHost && !wasIntentional)
                    {
                        // Unexpected drop (host vanished, Wi-Fi lost, wrong IP...)
                        bool wasInMatch = IsMatchActive;
                        NetworkTurnManager.Instance?.SetOnlineMatchActive(false);
                        _localPlayerSlotIndex = -1;
                        ResetSlots();
                        if (wasInMatch) ExitMatchToLobby();
                        OnLeftLobby?.Invoke();
                        if (wasInMatch) OnConnectionFailed?.Invoke(NetArchitecture.IsListen
                            ? "Host ile bağlantı koptu. Host aynı zamanda sunucu olduğu için maç bitti; ana menüye dönülüyor."
                            : "Dedicated server ile bağlantı koptu. Maç sunucuda; tekrar bağlanırsan koltuğuna dönersin.");
                        else OnConnectionFailed?.Invoke("Sunucuya bağlanılamadı veya bağlantı kesildi.\nKurucunun IP adresini ve güvenlik duvarını kontrol edin.");
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[NetworkManager] HandleClientConnectionState error: {ex}");
            }
        }
    }
}
