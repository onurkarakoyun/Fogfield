# DGD0005 Multiplayer Programming — Final Project Report (draft)

> Fill in the parts in [brackets], then export this page to PDF.

## Student

| Name | School number |
|---|---|
| Onur Karakoyun | [school number] |

## Links

- Repository: https://github.com/onurkarakoyun/Fogfield
  - Dedicated version: branch `dedicated`
  - Listen version: branch `listen`
- Video A (dedicated server): [link]
- Video B (listen server): [link]
- Trailer (1 minute): [link]

## Versions

- Unity 6000.3.13f1
- FishNet 4.7.3 [the course project uses 4.7.2 — see the note below]

## Part A — Dedicated server

- **Connect:** `FogfieldServer.exe` runs without graphics (`-batchmode -nographics -server -port 7790`).
  Two clients join with the server's IP:port. The server starts the match when two players are in.
- **Replicate:** the server sends the map seed, so both clients build the same board. Every roll and move
  is decided by the server and sent to all. A player who joins late (after a disconnect) gets back their
  seat and a full snapshot: revealed tiles, settlements, pawns, scores, turn and phase.
- **Authority:** clients only send requests. The server checks turn, seat, adjacency, map bounds,
  mountains and movement points. Cheat shown in the video: F9 asks to jump 3 tiles; the server refuses
  ("not adjacent") and the pawn does not move. Shift+F9 sends a move as the other player; refused.
- **Latency:** the panel shows RTT. F10 adds 150 ms with the FishNet latency simulator (RTT about 170 ms).
  Only the active player feels it, as a delay between the click and the move. Improvement: tick rate
  raised from 30 to 60 Hz; messages are small (a tile, not the whole board).
- **Weak point:** every client has the map seed, so a modified client could see tiles under the fog.

## Part B — Listen server

- **Connect:** the host clicks Host (port 7790). The guest joins by IP from another computer.
- **Host-only action:** F8 gives +5 points. It works on the host. On the guest the server refuses it.
- **Host leaves:** the server was inside the host's game, so the match ends. The guest sees
  "Host ile bağlantı koptu… maç bitti" and returns to the main menu.
- **Authority and latency:** same checks as Part A, but the host has 0 ms latency and the guest does not.
  This is unfair in a fast game; in a turn-based game it only means the guest waits a little longer.
- **Weak point:** the host is the referee. A host can change their own game and cheat; the guest cannot stop it.

## Part C

See `docs/final/PartC-PeerToPeer.md` (paste the page here).

## AI tools used

- Claude Code (Anthropic, model Claude Opus) — helped write network code (dedicated server mode,
  late-join snapshot, server checks and refusal messages, network panel, build menu), test the builds and
  draft the README, this report and Part C. I reviewed, ran and tested everything.
- [add any other tool you used, e.g. ChatGPT, Copilot]

## Note on the FishNet version

[Either: "We use FishNet 4.7.3, one patch version above the course's 4.7.2; the API we use is the same."
Or, if you downgrade: "FishNet 4.7.2, same as the course."]
