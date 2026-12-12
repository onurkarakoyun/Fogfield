using System;
using System.Collections.Generic;
using UnityEngine;
using FishNet;
using FishNet.Managing;
using FishNet.Connection;
using FishNet.Transporting;
using AncientTree.Core;
using AncientTree.Board;
using AncientTree.UI;

namespace AncientTree.Network
{
    /// <summary>
    /// Host-Authoritative Turn & Map Synchronizer using FishNet broadcast messages.
    /// Eliminates network object spawning prerequisites and guarantees turn actions
    /// (dice rolls, tile stepping, settlements, end turn) work seamlessly for Host,
    /// remote clients, and bots.
    /// </summary>
    public class NetworkTurnManager : MonoBehaviour
    {
        public static NetworkTurnManager Instance { get; private set; }

        [Header("State")]
        [SerializeField] private bool _isOnlineMatchActive = false;
        [SerializeField] private int _currentNetworkPlayerIndex = 0;
        [SerializeField] private int _currentRound = 1;

        public bool IsOnlineMatchActive => _isOnlineMatchActive;
        public int CurrentNetworkPlayerIndex => _currentNetworkPlayerIndex;

        [SerializeField] private NetworkManager _networkManager;

        private bool IsServer => _networkManager != null && _networkManager.IsServerStarted;
        private bool IsClient => _networkManager != null && _networkManager.IsClientStarted;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            EnsureNetworkManager();
            RegisterBroadcasts();
        }

        private void OnEnable()
        {
            EnsureNetworkManager();
            RegisterBroadcasts();

            if (FogfieldNetworkManager.Instance != null)
            {
                FogfieldNetworkManager.Instance.OnMatchStartTriggered += HandleHostMatchStart;
                FogfieldNetworkManager.Instance.OnLeftLobby += HandleLeftLobby;
            }
        }

        private void OnDisable()
        {
            if (FogfieldNetworkManager.Instance != null)
            {
                FogfieldNetworkManager.Instance.OnMatchStartTriggered -= HandleHostMatchStart;
                FogfieldNetworkManager.Instance.OnLeftLobby -= HandleLeftLobby;
            }
            UnregisterBroadcasts();
        }

        private void OnDestroy()
        {
            UnregisterBroadcasts();
            if (Instance == this) Instance = null;
        }

        private void EnsureNetworkManager()
        {
            if (_networkManager == null)
            {
                _networkManager = (FogfieldNetworkManager.Instance != null ? FogfieldNetworkManager.Instance.NetworkManager : null) ?? InstanceFinder.NetworkManager ?? FindFirstObjectByType<NetworkManager>();
            }
        }

        private bool _broadcastsRegistered = false;

        private void RegisterBroadcasts()
        {
            EnsureNetworkManager();
            if (_networkManager == null || _broadcastsRegistered) return;

            // Server-side handlers
            if (_networkManager.ServerManager != null)
            {
                _networkManager.ServerManager.RegisterBroadcast<ClientDiceRollRequestBroadcast>(HandleClientDiceRollRequestReceived);
                _networkManager.ServerManager.RegisterBroadcast<ClientTileClickRequestBroadcast>(HandleClientTileClickRequestReceived);
                _networkManager.ServerManager.RegisterBroadcast<ClientBuildSettlementRequestBroadcast>(HandleClientBuildSettlementRequestReceived);
                _networkManager.ServerManager.RegisterBroadcast<ClientEndTurnRequestBroadcast>(HandleClientEndTurnRequestReceived);
                _networkManager.ServerManager.RegisterBroadcast<ClientRelocateRequestBroadcast>(HandleClientRelocateRequestReceived);
                _networkManager.ServerManager.RegisterBroadcast<ClientAdminScoreRequestBroadcast>(HandleClientAdminScoreRequestReceived);
            }

            // Client-side handlers
            if (_networkManager.ClientManager != null)
            {
                _networkManager.ClientManager.RegisterBroadcast<ServerDiceRollBroadcast>(HandleServerDiceRollReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerMoveBroadcast>(HandleServerMoveReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerSettlementBuiltBroadcast>(HandleServerSettlementBuiltReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerTurnChangeBroadcast>(HandleServerTurnChangeReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerVictoryBroadcast>(HandleServerVictoryReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerSettlementRelocatedBroadcast>(HandleServerRelocatedReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerActionRejectedBroadcast>(HandleServerActionRejectedReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerAdminScoreBroadcast>(HandleServerAdminScoreReceived);
                _networkManager.ClientManager.RegisterBroadcast<ServerFullStateBroadcast>(HandleServerFullStateReceived);
            }

            _broadcastsRegistered = true;
        }

        private void UnregisterBroadcasts()
        {
            if (_networkManager == null || !_broadcastsRegistered) return;

            if (_networkManager.ServerManager != null)
            {
                _networkManager.ServerManager.UnregisterBroadcast<ClientDiceRollRequestBroadcast>(HandleClientDiceRollRequestReceived);
                _networkManager.ServerManager.UnregisterBroadcast<ClientTileClickRequestBroadcast>(HandleClientTileClickRequestReceived);
                _networkManager.ServerManager.UnregisterBroadcast<ClientBuildSettlementRequestBroadcast>(HandleClientBuildSettlementRequestReceived);
                _networkManager.ServerManager.UnregisterBroadcast<ClientEndTurnRequestBroadcast>(HandleClientEndTurnRequestReceived);
                _networkManager.ServerManager.UnregisterBroadcast<ClientRelocateRequestBroadcast>(HandleClientRelocateRequestReceived);
                _networkManager.ServerManager.UnregisterBroadcast<ClientAdminScoreRequestBroadcast>(HandleClientAdminScoreRequestReceived);
            }

            if (_networkManager.ClientManager != null)
            {
                _networkManager.ClientManager.UnregisterBroadcast<ServerDiceRollBroadcast>(HandleServerDiceRollReceived);
                _networkManager.ClientManager.UnregisterBroadcast<ServerMoveBroadcast>(HandleServerMoveReceived);
                _networkManager.ClientManager.UnregisterBroadcast<ServerSettlementBuiltBroadcast>(HandleServerSettlementBuiltReceived);
                _networkManager.ClientManager.UnregisterBroadcast<ServerTurnChangeBroadcast>(HandleServerTurnChangeReceived);
                _networkManager.ClientManager.UnregisterBroadcast<ServerVictoryBroadcast>(HandleServerVictoryReceived);
                _networkManager.ClientManager.UnregisterBroadcast<ServerSettlementRelocatedBroadcast>(HandleServerRelocatedReceived);
                _networkManager.ClientManager.UnregisterBroadcast<ServerActionRejectedBroadcast>(HandleServerActionRejectedReceived);
                _networkManager.ClientManager.UnregisterBroadcast<ServerAdminScoreBroadcast>(HandleServerAdminScoreReceived);
                _networkManager.ClientManager.UnregisterBroadcast<ServerFullStateBroadcast>(HandleServerFullStateReceived);
            }

            _broadcastsRegistered = false;
        }

        public void SetOnlineMatchActive(bool active)
        {
            _isOnlineMatchActive = active;
            if (!active)
            {
                _currentNetworkPlayerIndex = 0;
                _currentRound = 1;
            }
        }

        private void HandleLeftLobby()
        {
            _isOnlineMatchActive = false;
        }

        private void HandleHostMatchStart(NetworkMatchSeedData seedData)
        {
            _isOnlineMatchActive = true;
            _currentNetworkPlayerIndex = 0;
            _currentRound = 1;
        }

        // ====================================================================
        // 1. DICE ROLLING (Host Authoritative)
        // ====================================================================

        public void CmdRequestDiceRoll(int playerIndex, NetworkConnection sender = null)
        {
            EnsureNetworkManager();
            if (IsServer)
            {
                ProcessServerDiceRoll(playerIndex, null);
            }
            else if (IsClient)
            {
                MarkRequestSent();
                _networkManager.ClientManager.Broadcast(new ClientDiceRollRequestBroadcast { PlayerIndex = playerIndex });
            }
        }

        /// <summary>A remote client may only act for the seat it owns (prevents spoofing another player's turn).</summary>
        private bool IsAuthorized(NetworkConnection conn, int playerIndex)
        {
            var mgr = FogfieldNetworkManager.Instance;
            bool ok = mgr != null && conn != null && mgr.ConnectionControlsPlayer(conn.ClientId, playerIndex);
            if (!ok) Reject(conn, $"Yetkisiz istek: client {conn?.ClientId} oyuncu {playerIndex + 1} adına oynayamaz (o koltuk senin değil).");
            return ok;
        }

        private void HandleClientDiceRollRequestReceived(NetworkConnection conn, ClientDiceRollRequestBroadcast b, Channel channel)
        {
            if (!IsAuthorized(conn, b.PlayerIndex)) return;
            ProcessServerDiceRoll(b.PlayerIndex, conn);
        }

        private void ProcessServerDiceRoll(int playerIndex, NetworkConnection sender)
        {
            if (!IsServer || !_isOnlineMatchActive) return;
            if (TurnManager.Instance == null) return;

            int activeIndex = TurnManager.Instance.ActivePlayerIndex;
            if (playerIndex != activeIndex)
            {
                Reject(sender, $"Sıra sende değil: oyuncu {playerIndex + 1} zar atamaz (sıra oyuncu {activeIndex + 1}'de).");
                return;
            }
            if (TurnManager.Instance.CurrentPhase != TurnPhase.WaitingForRoll)
            {
                Reject(sender, "Bu tur zaten zar atıldı. İkinci zar reddedildi.");
                return;
            }

            int roll = UnityEngine.Random.Range(1, 5);
            SendAll(new ServerDiceRollBroadcast
            {
                RollResult = roll,
                PlayerIndex = playerIndex
            }, HandleServerDiceRollReceived);
        }

        private void HandleServerDiceRollReceived(ServerDiceRollBroadcast b, Channel channel)
        {
            MarkConfirmed();
            if (TurnManager.Instance != null)
            {
                TurnManager.Instance.ExecuteNetworkDiceRoll(b.RollResult, b.PlayerIndex);
            }
        }

        // ====================================================================
        // 2. PAWN MOVEMENT & TILE INTERACTION (Host Authoritative)
        // ====================================================================

        public void CmdRequestTileClick(int targetX, int targetY, int playerIndex, NetworkConnection sender = null)
        {
            EnsureNetworkManager();
            if (IsServer)
            {
                ProcessServerTileClick(targetX, targetY, playerIndex, null);
            }
            else if (IsClient)
            {
                MarkRequestSent();
                _networkManager.ClientManager.Broadcast(new ClientTileClickRequestBroadcast
                {
                    TargetX = targetX,
                    TargetY = targetY,
                    PlayerIndex = playerIndex
                });
            }
        }

        private void HandleClientTileClickRequestReceived(NetworkConnection conn, ClientTileClickRequestBroadcast b, Channel channel)
        {
            if (!IsAuthorized(conn, b.PlayerIndex)) return;
            ProcessServerTileClick(b.TargetX, b.TargetY, b.PlayerIndex, conn);
        }

        private void ProcessServerTileClick(int targetX, int targetY, int playerIndex, NetworkConnection sender)
        {
            if (!IsServer || !_isOnlineMatchActive) return;
            if (TurnManager.Instance == null) return;

            int activeIndex = TurnManager.Instance.ActivePlayerIndex;
            if (playerIndex != activeIndex)
            {
                Reject(sender, $"Sıra sende değil: oyuncu {playerIndex + 1} hareket edemez.");
                return;
            }

            var pawn = TurnManager.Instance.ActivePawn;
            if (pawn == null) return;

            Vector2Int current = pawn.CurrentCoords;
            Vector2Int target = new Vector2Int(targetX, targetY);

            // Orthogonal neighbor check
            int manhattan = Mathf.Abs(current.x - target.x) + Mathf.Abs(current.y - target.y);
            if (manhattan != 1)
            {
                Reject(sender, $"Geçersiz hamle: ({target.x},{target.y}) karesi {manhattan} adım uzakta. Sadece komşu kareye 1 adım gidilebilir.");
                return;
            }

            var tile = MapGenerator.Instance != null ? MapGenerator.Instance.GetTile(target) : null;
            if (tile == null) { Reject(sender, "Geçersiz hamle: harita dışı kare."); return; }

            if (tile.IsRevealed && tile.Type == TileType.Mountain) { Reject(sender, "Geçersiz hamle: dağa çıkılamaz."); return; }

            int remainingSteps = TurnManager.Instance.RemainingMovementPoints;
            if (TurnManager.Instance.CurrentPhase != TurnPhase.Moving || remainingSteps <= 0)
            {
                Reject(sender, "Geçersiz hamle: hareket puanın yok (önce zar at).");
                return;
            }
            if (remainingSteps == 1 && TurnManager.Instance.IsTileOccupiedByOtherPawn(target, playerIndex)) { Reject(sender, "Geçersiz hamle: başka piyonun üstünde bitirilemez."); return; }

            bool wasFogged = !tile.IsRevealed;
            bool isMountain = tile.Type == TileType.Mountain;
            int newRemainingSteps = Mathf.Max(0, remainingSteps - 1);

            SendAll(new ServerMoveBroadcast
            {
                FromX = current.x,
                FromY = current.y,
                ToX = target.x,
                ToY = target.y,
                PlayerIndex = playerIndex,
                WasFogged = wasFogged,
                TileTypeInt = (int)tile.Type,
                IsMountain = isMountain,
                NewRemainingSteps = newRemainingSteps
            }, HandleServerMoveReceived);
        }

        private void HandleServerMoveReceived(ServerMoveBroadcast b, Channel channel)
        {
            MarkConfirmed();
            if (TurnManager.Instance != null)
            {
                TurnManager.Instance.ExecuteNetworkMove(
                    new Vector2Int(b.FromX, b.FromY),
                    new Vector2Int(b.ToX, b.ToY),
                    b.PlayerIndex,
                    b.WasFogged,
                    (TileType)b.TileTypeInt,
                    b.IsMountain,
                    b.NewRemainingSteps
                );
            }
        }

        // ====================================================================
        // 3. SETTLEMENT CLAIM / BORDER HIGHLIGHT (Host Authoritative)
        // ====================================================================

        public void CmdRequestBuildSettlement(int playerIndex, NetworkConnection sender = null)
        {
            EnsureNetworkManager();
            if (IsServer)
            {
                ProcessServerBuildSettlement(playerIndex, null);
            }
            else if (IsClient)
            {
                MarkRequestSent();
                _networkManager.ClientManager.Broadcast(new ClientBuildSettlementRequestBroadcast { PlayerIndex = playerIndex });
            }
        }

        private void HandleClientBuildSettlementRequestReceived(NetworkConnection conn, ClientBuildSettlementRequestBroadcast b, Channel channel)
        {
            if (!IsAuthorized(conn, b.PlayerIndex)) return;
            ProcessServerBuildSettlement(b.PlayerIndex, conn);
        }

        private void ProcessServerBuildSettlement(int playerIndex, NetworkConnection sender)
        {
            if (!IsServer || !_isOnlineMatchActive) return;
            if (TurnManager.Instance == null) return;

            int activeIndex = TurnManager.Instance.ActivePlayerIndex;
            if (playerIndex != activeIndex)
            {
                Reject(sender, $"Sıra sende değil: oyuncu {playerIndex + 1} yerleşim kuramaz.");
                return;
            }

            var pawn = TurnManager.Instance.ActivePawn;
            if (pawn == null) return;

            var tile = MapGenerator.Instance != null ? MapGenerator.Instance.GetTile(pawn.CurrentCoords) : null;
            if (tile == null) return;

            if (SettlementManager.Instance != null && SettlementManager.Instance.CanPlaceSettlement(playerIndex, tile))
            {
                SendAll(new ServerSettlementBuiltBroadcast
                {
                    X = tile.GridCoords.x,
                    Y = tile.GridCoords.y,
                    PlayerIndex = playerIndex
                }, HandleServerSettlementBuiltReceived);
            }
            else
            {
                Reject(sender, "Bu kareye yerleşim kurulamaz.");
            }
        }

        private void HandleServerSettlementBuiltReceived(ServerSettlementBuiltBroadcast b, Channel channel)
        {
            MarkConfirmed();
            if (TurnManager.Instance != null)
            {
                TurnManager.Instance.ExecuteNetworkSettlementBuilt(new Vector2Int(b.X, b.Y), b.PlayerIndex);
            }
        }

        // ====================================================================
        // 3b. SETTLEMENT RELOCATION (Host Authoritative) — previously local-only, which desynced boards
        // ====================================================================

        public void CmdRequestRelocate(int playerIndex, Vector2Int from)
        {
            EnsureNetworkManager();
            if (IsServer)
            {
                ProcessServerRelocate(playerIndex, from, null);
            }
            else if (IsClient)
            {
                MarkRequestSent();
                _networkManager.ClientManager.Broadcast(new ClientRelocateRequestBroadcast
                {
                    PlayerIndex = playerIndex,
                    FromX = from.x,
                    FromY = from.y
                });
            }
        }

        private void HandleClientRelocateRequestReceived(NetworkConnection conn, ClientRelocateRequestBroadcast b, Channel channel)
        {
            if (!IsAuthorized(conn, b.PlayerIndex)) return;
            ProcessServerRelocate(b.PlayerIndex, new Vector2Int(b.FromX, b.FromY), conn);
        }

        private void ProcessServerRelocate(int playerIndex, Vector2Int from, NetworkConnection sender)
        {
            if (!IsServer || !_isOnlineMatchActive) return;
            var tm = TurnManager.Instance;
            if (tm == null) return;
            if (tm.ActivePlayerIndex != playerIndex) { Reject(sender, "Sıra sende değil: yerleşim taşınamaz."); return; }

            var pawn = tm.ActivePawn;
            var map = MapGenerator.Instance;
            if (pawn == null || map == null || SettlementManager.Instance == null) return;

            var fromTile = map.GetTile(from);
            var toTile = map.GetTile(pawn.CurrentCoords);
            if (fromTile == null || toTile == null) return;
            if (!SettlementManager.Instance.CanRelocateSettlement(playerIndex, toTile)) { Reject(sender, "Bu kareye yerleşim taşınamaz."); return; }
            if (!SettlementManager.Instance.GetPlayerSettlements(playerIndex).Contains(fromTile)) { Reject(sender, "O yerleşim senin değil."); return; }

            SendAll(new ServerSettlementRelocatedBroadcast
            {
                PlayerIndex = playerIndex,
                FromX = from.x,
                FromY = from.y,
                ToX = toTile.GridCoords.x,
                ToY = toTile.GridCoords.y
            }, HandleServerRelocatedReceived);
        }

        private void HandleServerRelocatedReceived(ServerSettlementRelocatedBroadcast b, Channel channel)
        {
            TurnManager.Instance?.ExecuteNetworkRelocation(new Vector2Int(b.FromX, b.FromY), new Vector2Int(b.ToX, b.ToY), b.PlayerIndex);
        }

        // ====================================================================
        // 4. END TURN & TURN CHANGING (Host Authoritative)
        // ====================================================================

        public void CmdRequestEndTurn(int playerIndex, NetworkConnection sender = null)
        {
            EnsureNetworkManager();
            if (IsServer)
            {
                ProcessServerEndTurn(playerIndex, null);
            }
            else if (IsClient)
            {
                MarkRequestSent();
                _networkManager.ClientManager.Broadcast(new ClientEndTurnRequestBroadcast { PlayerIndex = playerIndex });
            }
        }

        private void HandleClientEndTurnRequestReceived(NetworkConnection conn, ClientEndTurnRequestBroadcast b, Channel channel)
        {
            if (!IsAuthorized(conn, b.PlayerIndex)) return;
            ProcessServerEndTurn(b.PlayerIndex, conn);
        }

        private void ProcessServerEndTurn(int playerIndex, NetworkConnection sender)
        {
            if (!IsServer || !_isOnlineMatchActive) return;
            if (TurnManager.Instance == null) return;

            int activeIndex = TurnManager.Instance.ActivePlayerIndex;
            if (playerIndex != activeIndex)
            {
                Reject(sender, $"Sıra sende değil: oyuncu {playerIndex + 1} turu bitiremez.");
                return;
            }

            TurnManager.Instance.ProcessHostEndTurn(playerIndex);
        }

        public void BroadcastTurnChange(int nextPlayerIndex, int currentRound, string playerName, Color playerColor)
        {
            EnsureNetworkManager();
            if (!IsServer) return;

            _currentNetworkPlayerIndex = nextPlayerIndex;
            _currentRound = currentRound;

            RestoreRejoinedHumans();
            SendAll(new ServerTurnChangeBroadcast
            {
                NextPlayerIndex = nextPlayerIndex,
                CurrentRound = currentRound,
                PlayerName = playerName,
                R = playerColor.r,
                G = playerColor.g,
                B = playerColor.b
            }, HandleServerTurnChangeReceived);
        }

        private void HandleServerTurnChangeReceived(ServerTurnChangeBroadcast b, Channel channel)
        {
            MarkConfirmed();
            _currentNetworkPlayerIndex = b.NextPlayerIndex;
            _currentRound = b.CurrentRound;
            if (TurnManager.Instance != null)
            {
                TurnManager.Instance.ExecuteNetworkTurnChange(b.NextPlayerIndex, b.CurrentRound);
            }
        }

        public void BroadcastVictory(int winnerIndex, int winnerScore, string winnerName, Color winnerColor)
        {
            EnsureNetworkManager();
            if (!IsServer) return;

            SendAll(new ServerVictoryBroadcast
            {
                WinnerIndex = winnerIndex,
                WinnerScore = winnerScore,
                WinnerName = winnerName,
                R = winnerColor.r,
                G = winnerColor.g,
                B = winnerColor.b
            }, HandleServerVictoryReceived);
        }

        private void HandleServerVictoryReceived(ServerVictoryBroadcast b, Channel channel)
        {
            if (TurnManager.Instance != null)
            {
                Color col = new Color(b.R, b.G, b.B, 1f);
                TurnManager.Instance.ExecuteNetworkVictory(b.WinnerIndex, b.WinnerScore, b.WinnerName, col);
            }
        }

        // ====================================================================
        // 5. NETWORK HELPERS: local apply, rejections, latency readout
        // ====================================================================

        /// <summary>
        /// Server sends a confirmed event to every client. A listen host gets it through its own local client;
        /// a dedicated server has no local client, so it applies the event itself to keep its board in step.
        /// </summary>
        private void SendAll<T>(T msg, Action<T, Channel> localApply) where T : struct, FishNet.Broadcast.IBroadcast
        {
            _networkManager.ServerManager.Broadcast(msg, true);
            if (!IsClient) localApply(msg, Channel.Reliable);
        }

        /// <summary>Raised on a client when the server refuses one of its requests (or locally on a listen host).</summary>
        public static event Action<string> OnActionRejected;

        /// <summary>Server refuses a request: log it, and tell the player who sent it why.</summary>
        private void Reject(NetworkConnection sender, string reason)
        {
            Debug.LogWarning($"[Server] REDDEDİLDİ (client {(sender != null ? sender.ClientId.ToString() : "host")}): {reason}");
            if (sender != null && IsServer)
                _networkManager.ServerManager.Broadcast(sender, new ServerActionRejectedBroadcast { Reason = reason }, true);
            else
                OnActionRejected?.Invoke(reason); // the request came from this machine (listen host)
        }

        private void HandleServerActionRejectedReceived(ServerActionRejectedBroadcast b, Channel channel)
        {
            MarkConfirmed();
            OnActionRejected?.Invoke(b.Reason);
        }

        private float _requestSentAt = -1f;

        /// <summary>Milliseconds between this client's last request and the server's answer (-1 = none yet).</summary>
        public static int LastConfirmMs { get; private set; } = -1;

        /// <summary>True while a request is on its way and the server has not answered yet.</summary>
        public bool IsWaitingForServer => _requestSentAt >= 0f;

        private void MarkRequestSent() => _requestSentAt = Time.realtimeSinceStartup;

        private void MarkConfirmed()
        {
            if (_requestSentAt < 0f) return;
            LastConfirmMs = Mathf.RoundToInt((Time.realtimeSinceStartup - _requestSentAt) * 1000f);
            _requestSentAt = -1f;
        }

        // ====================================================================
        // 6. AUTHORITY DEMOS (keys in NetDebugOverlay)
        // ====================================================================

        /// <summary>
        /// Cheat demo: ask the server to move our pawn 3 tiles away in one step (a hacked client could send this).
        /// The server checks the distance and refuses it.
        /// </summary>
        public void DemoCheatTeleport()
        {
            var tm = TurnManager.Instance;
            var net = FogfieldNetworkManager.Instance;
            if (tm == null || net == null || !_isOnlineMatchActive) return;
            int me = net.LocalPlayerSlotIndex;
            var pawn = tm.GetPawn(me);
            if (me < 0 || pawn == null) return;
            Vector2Int c = pawn.CurrentCoords;
            int tx = c.x <= 5 ? c.x + 3 : c.x - 3;
            Debug.Log($"[Cheat] Sending illegal move: ({c.x},{c.y}) -> ({tx},{c.y})");
            SendRawTileClick(tx, c.y, me);
        }

        /// <summary>Cheat demo: ask the server to roll the dice for the OTHER player (spoofed player index).</summary>
        public void DemoCheatSpoof()
        {
            var tm = TurnManager.Instance;
            var net = FogfieldNetworkManager.Instance;
            if (tm == null || net == null || !_isOnlineMatchActive || tm.PlayerCount < 2) return;
            int me = net.LocalPlayerSlotIndex;
            int other = (Mathf.Max(me, 0) + 1) % tm.PlayerCount;
            Debug.Log($"[Cheat] Sending dice roll as player {other + 1}");
            if (IsServer) ProcessServerDiceRoll(other, null); // listen host: honest server code checks the turn too
            else { MarkRequestSent(); _networkManager.ClientManager.Broadcast(new ClientDiceRollRequestBroadcast { PlayerIndex = other }); }
        }

        private void SendRawTileClick(int x, int y, int playerIndex)
        {
            if (IsServer) ProcessServerTileClick(x, y, playerIndex, null);
            else
            {
                MarkRequestSent();
                _networkManager.ClientManager.Broadcast(new ClientTileClickRequestBroadcast { TargetX = x, TargetY = y, PlayerIndex = playerIndex });
            }
        }

        /// <summary>
        /// Admin action "+5 points". Only the server may change the score directly:
        /// a listen host can (it IS the server), a guest or a dedicated-server client is refused.
        /// </summary>
        public void RequestAdminScore(int amount)
        {
            var net = FogfieldNetworkManager.Instance;
            if (net == null || !_isOnlineMatchActive) return;
            int me = Mathf.Max(0, net.LocalPlayerSlotIndex);
            if (IsServer)
            {
                SendAll(new ServerAdminScoreBroadcast { PlayerIndex = me, Amount = amount }, HandleServerAdminScoreReceived);
                return;
            }
            MarkRequestSent();
            _networkManager.ClientManager.Broadcast(new ClientAdminScoreRequestBroadcast { PlayerIndex = me, Amount = amount });
        }

        private void HandleClientAdminScoreRequestReceived(NetworkConnection conn, ClientAdminScoreRequestBroadcast b, Channel channel)
        {
            // A remote client never gets to set the score, whatever it sends.
            Reject(conn, $"Yetkisiz: puanı sadece sunucu değiştirebilir. Client {conn.ClientId} kendine +{b.Amount} puan veremez.");
        }

        private void HandleServerAdminScoreReceived(ServerAdminScoreBroadcast b, Channel channel)
        {
            MarkConfirmed();
            TurnManager.Instance?.AddScoreFromServer(b.PlayerIndex, b.Amount);
        }

        // ====================================================================
        // 7. LATE JOIN: full state snapshot
        // ====================================================================

        private readonly HashSet<int> _pendingHumanSeats = new HashSet<int>();

        /// <summary>
        /// Server: a player took back a seat a bot was playing. The bot finishes the current turn if it is
        /// that seat's turn; the human plays from the next turn. The joiner gets the full game state now.
        /// </summary>
        public void HandlePlayerRejoined(int seat, NetworkConnection conn, ServerMatchStartBroadcast match)
        {
            if (!IsServer || TurnManager.Instance == null) return;
            var p = TurnManager.Instance.GetPlayer(seat);
            if (p != null)
            {
                if (TurnManager.Instance.ActivePlayerIndex == seat) _pendingHumanSeats.Add(seat);
                else p.IsBot = false;
            }
            _networkManager.ServerManager.Broadcast(conn, BuildSnapshot(match), true);
        }

        private void RestoreRejoinedHumans()
        {
            foreach (int seat in _pendingHumanSeats)
            {
                var p = TurnManager.Instance != null ? TurnManager.Instance.GetPlayer(seat) : null;
                if (p != null) p.IsBot = false;
            }
            _pendingHumanSeats.Clear();
        }

        private ServerFullStateBroadcast BuildSnapshot(ServerMatchStartBroadcast m)
        {
            var tm = TurnManager.Instance;
            int n = tm.PlayerCount;
            var s = new ServerFullStateBroadcast
            {
                Seed = m.Seed, TargetScore = m.TargetScore, MountainCount = m.MountainCount, GlimmerCount = m.GlimmerCount,
                PlayerCount = m.PlayerCount, BotMask = m.BotMask,
                ActivePlayer = tm.ActivePlayerIndex, Round = tm.CurrentRound, Phase = (int)tm.CurrentPhase,
                RemainingMovement = tm.RemainingMovementPoints, LastDiceRoll = tm.LastDiceRoll, Cartographer = tm.CartographerIndex,
                PlayerX = new int[n], PlayerY = new int[n], PlayerScore = new int[n], PlayerYield = new int[n], PlayerReveals = new int[n]
            };
            for (int i = 0; i < n; i++)
            {
                var p = tm.GetPlayer(i);
                var pawn = tm.GetPawn(i);
                if (p == null) continue;
                Vector2Int c = pawn != null ? pawn.CurrentCoords : p.CurrentCoordinates;
                s.PlayerX[i] = c.x; s.PlayerY[i] = c.y;
                s.PlayerScore[i] = p.TotalScore; s.PlayerYield[i] = p.RoundYield; s.PlayerReveals[i] = p.TilesRevealed;
            }

            var revealed = new List<int>();
            var sTiles = new List<int>(); var sOwner = new List<int>(); var sLevel = new List<int>(); var sSieged = new List<int>();
            var tiles = MapGenerator.Instance != null ? MapGenerator.Instance.GetAllTiles() : null;
            if (tiles != null)
            {
                foreach (var t in tiles)
                {
                    if (t == null) continue;
                    int key = t.GridCoords.x * 100 + t.GridCoords.y;
                    if (t.IsRevealed) revealed.Add(key);
                    if (t.HasSettlement)
                    {
                        sTiles.Add(key); sOwner.Add(t.SettlementOwnerIndex); sLevel.Add(t.SettlementLevel); sSieged.Add(t.LastSiegedRound);
                    }
                }
            }
            s.RevealedTiles = revealed.ToArray();
            s.SettlementTiles = sTiles.ToArray(); s.SettlementOwner = sOwner.ToArray();
            s.SettlementLevel = sLevel.ToArray(); s.SettlementSieged = sSieged.ToArray();
            return s;
        }

        /// <summary>Client: rebuild the running match from the server's snapshot.</summary>
        private void HandleServerFullStateReceived(ServerFullStateBroadcast s, Channel channel)
        {
            if (IsServer) return;
            var net = FogfieldNetworkManager.Instance;
            if (net == null) return;
            Debug.Log($"[Network] Full state received: round {s.Round}, turn of player {s.ActivePlayer + 1}, {s.RevealedTiles?.Length ?? 0} revealed tiles, {s.SettlementTiles?.Length ?? 0} settlements.");

            // Same path as a normal match start (board from the seed, players, Gameplay state)...
            net.ApplyMatchStart(new ServerMatchStartBroadcast
            {
                Seed = s.Seed, TargetScore = s.TargetScore, MountainCount = s.MountainCount, GlimmerCount = s.GlimmerCount,
                PlayerCount = s.PlayerCount, BotMask = s.BotMask
            });

            // ...then everything that happened since.
            var coords = new Vector2Int[s.PlayerCount];
            for (int i = 0; i < s.PlayerCount && i < (s.PlayerX?.Length ?? 0); i++) coords[i] = new Vector2Int(s.PlayerX[i], s.PlayerY[i]);
            TurnManager.Instance?.ApplyNetworkSnapshot(s.ActivePlayer, s.Round, s.Phase, s.RemainingMovement, s.LastDiceRoll, s.Cartographer,
                coords, s.PlayerScore, s.PlayerYield, s.PlayerReveals,
                s.RevealedTiles, s.SettlementTiles, s.SettlementOwner, s.SettlementLevel, s.SettlementSieged);
            _currentNetworkPlayerIndex = s.ActivePlayer;
            _currentRound = s.Round;
        }

        // ====================================================================
        // 8. DISCONNECT BOT TAKEOVER
        // ====================================================================

        public void HandlePlayerDisconnected(int disconnectedPlayerIndex)
        {
            if (!IsServer) return;

            Debug.LogWarning($"[Network] Oyuncu {disconnectedPlayerIndex + 1} bağlantısı koptu. Yapay zekaya (Bot) devrediliyor.");

            if (TurnManager.Instance != null)
            {
                var p = TurnManager.Instance.GetPlayer(disconnectedPlayerIndex);
                if (p != null)
                {
                    p.IsBot = true;
                    if (TurnManager.Instance.ActivePlayerIndex == disconnectedPlayerIndex)
                    {
                        TurnManager.Instance.TriggerBotTurn();
                    }
                }
            }
        }
    }
}
