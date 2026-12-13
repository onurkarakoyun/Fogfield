# Part C — Fogfield as a peer-to-peer game

**Connect / NAT.** In peer-to-peer, the two players connect directly to each other. Most home players are
behind a router with NAT, so neither of them can simply receive a connection. We would need a small
matchmaking server that tells each player the other's public address, and then NAT punch-through: both
send packets at the same time so the routers open a path. Some NAT types (symmetric NAT, mobile networks)
do not allow this, so we would still need a relay server as a fallback, like Unity Relay.

**Trust.** Nobody is the referee. Each player runs the full game and checks the other player's messages
with the same rules. Fogfield is turn-based, so this is possible: a move is valid only if it is that
player's turn, the tile is next to the pawn and is not a mountain. If the two games ever disagree, there is
no one to decide who is right; the match has to stop.

**Cheating.** The die is the biggest problem. Today the server rolls it. In P2P the active player would
roll it and could lie. A fix is commit-reveal: both players pick a secret random number, send a hash first,
then reveal it, and the roll comes from both numbers. A second problem is the fog: every peer has the map
seed, so a cheater can read hidden tiles. A server can hide them; P2P cannot.

**Latency.** With two players, P2P can be faster than a server, because the message goes directly and does
not travel to a server and back. In a turn-based game the difference is small; only the active player
waits for the other side to accept the move. The commit-reveal die adds one extra round trip per roll.

**A player leaves.** With two peers, if one leaves, the match has no opponent. We would give the seat to a
bot on the remaining peer (Fogfield already has bots) and let the player come back. Because there is no
server, the remaining peer must keep the full state and send it to the returning player.

**Weak point.** The weakest part is that the remaining player's game becomes the only authority. If one
player drops on purpose, the other player's copy decides everything, and nobody can check it afterwards.

**Our choice.** For Fogfield we would keep a server: the dedicated server for fair matches between
strangers, and the listen server for friends who trust each other. P2P saves server costs, but the die, the
hidden fog and the missing referee are the core of our game, and a server protects all three.
