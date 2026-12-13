# Fogfield — DGD0005 Multiplayer Final Project

Fogfield is a turn-based board game for 2 players. The board is covered in fog.
Players roll a die (1–4), move their pawn, reveal tiles, build settlements and race to the target score.

| | |
|---|---|
| Unity | **6000.3.13f1** (Unity 6.3 LTS) |
| FishNet | **4.7.2** (in `Assets/Plugins/FishNet`, same files as the course project) |
| Transport | Tugboat (UDP), default port **7790** |
| Scene | `Assets/Scenes/SampleScene.unity` |

## The two versions

The repository has two branches. The game rules are the same in both; only the network roles differ.
The switch is one line: `NetArchitecture.Mode` in `Assets/Scripts/Network/NetArchitecture.cs`.

| Branch | Architecture | Who decides |
|---|---|---|
| `dedicated` | A separate server program (no graphics, no player). Two clients join it by IP:port. | The server program |
| `listen` | One player clicks Host. That player's game is also the server. The other player joins by IP. | The host's game |

`onur` is the shared development branch (it equals `listen`).

## Build

Open the project with Unity 6000.3.13f1, then use the menu **Fogfield → Build**:

- **Game (Win64)** → `Builds/Game/Fogfield.exe`
- **Dedicated Server (Win64)** (only on the `dedicated` branch) → `Builds/Server/FogfieldServer.exe` and `Builds/Server/StartServer.bat`

`Builds/` is not in the repository. Build it once on each computer, or copy the folder.

## Run the dedicated version (branch `dedicated`)

1. On the server computer, run `Builds/Server/StartServer.bat`.
   It starts `FogfieldServer.exe -batchmode -nographics -server -port 7790`.
   The console shows `Dedicated server listening on 0.0.0.0:7790. Waiting for 2 players.`
2. Find the server computer's IP address: run `ipconfig` and read the IPv4 address (for example `192.168.1.20`).
3. On each player computer, start `Fogfield.exe`, open online play, type `192.168.1.20:7790` in the
   "Katılım kodu veya IP" field and join.
4. When two players are in, the server starts the match by itself.

Server options: `-port 7790` (port), `-target 30` (score needed to win).
For a test on one computer, start the server and use `127.0.0.1:7790` in both clients.

Late join: if a player drops during a match, a bot plays that seat. When the player joins again with the
same IP:port, the server gives the seat back and sends the full game state (revealed tiles, settlements,
pawn positions, scores, whose turn).

## Run the listen version (branch `listen`)

1. Player 1 starts `Fogfield.exe`, opens online play and creates a room (Host). Port 7790.
2. Player 1 runs `ipconfig` and tells the IPv4 address to player 2.
3. Player 2 starts `Fogfield.exe` and joins with `192.168.1.20:7790` (or the room code if both are on the same LAN).
4. Both are ready, the host starts the match.

If the host closes the game, the match ends for the guest, because the host was also the server.
The guest sees a message and goes back to the main menu.

**Firewall:** the first time, Windows asks to allow `Fogfield.exe` / `FogfieldServer.exe`. Allow it on
private networks. Over the internet the server or host must forward UDP port 7790 on the router.

## Network panel and demo keys

A panel in the top-left corner of every game shows the architecture, your role, the round-trip time
(RTT) and how long the last action took to be confirmed by the server.

| Key | What it does | What should happen |
|---|---|---|
| **F1** | Show / hide the network panel | |
| **F9** | Cheat: ask to jump 3 tiles at once | Server refuses ("Geçersiz hamle: … adım uzakta"), the pawn does not move. Roll first, so it is your move. |
| **Shift+F9** | Cheat: send a move as the other player | Server refuses: "unauthorized request" |
| **F8** | Admin: +5 points | Listen: works only on the host. Guest and dedicated clients are refused. |
| **F10** | Turn on / off 150 ms simulated latency (FishNet LatencySimulator) | RTT goes from about 10 ms to about 170 ms |

Refusals appear in the middle of the screen in red.

## Authority (who decides)

Clients only send requests ("I want to roll", "I want to move to tile x,y"). The server checks every request:
is it your turn, is it your seat, is the tile next to you, is it on the map, is it a mountain, do you have
movement points left. Only then does it roll the die and send the result to everyone.
Every game applies only results that came from the server. The code is in
`Assets/Scripts/Network/NetworkTurnManager.cs` (`Process…` methods and `Reject`).

## Latency

- The tick rate was raised from 30 to 60 Hz, so the server answers sooner.
- Moves are small messages (a tile coordinate), not full state.
- In a turn-based game only the active player feels latency: the time between the click and the pawn moving.
  The panel shows this as "last confirmation".

## Folder guide

- `Assets/Scripts/Network/` — all network code
- `Assets/Scripts/Editor/FogfieldBuildMenu.cs` — the build menu
- `docs/final/` — Part C page, report draft and video scripts
