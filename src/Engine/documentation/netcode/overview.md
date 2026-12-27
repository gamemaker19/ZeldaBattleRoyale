# Netcode Overview

## Input Syncing

The game's netcode is based on syncing inputs (deterministic lockstep). It is delay-based, not rollback. For why, and the tradeoffs involved, see netcode_rationale.md.

Game state must be deterministic per the same set of player inputs, which puts strict requirements on all input/gameplay code. See netcode_safety.md for more details. Replays are simply the inputs for each player.

## Relay Server and P2P

A separate entity called the Relay Server is responsible for doing its namesake (relaying input and other packets across clients) as well as acting as a centralized server for hosting matches. It runs embedded in the hoster's game client, on its own thread, and all of its traffic goes over one UDP port.

Note that clients can and will try to connect directly to each other (P2P) in online matches to send/receive inputs, instead of going through the relay, which can greatly reduce input lag, as it doesn't have to make a trip to the relay, then to the outbound client. It can just go straight to the outbound client, cutting input lag by half or more. So why is there still a relay server? Because P2P is unreliable - it relies on IPv6 and/or Nat Punchthrough, both of which won't always work, so the relay is a fallback. However if playing on a VPN, it should generally always work, so this is more for internet matches. The consolidated match hosting also greatly simplifies things. Direct connections don't help between the host and anyone else, since the relay is already on the host's machine.

## Master Server

Internet matches run on the host's machine like LAN ones, usually behind a router that drops packets from anyone the host hasn't sent to. The master server (`src/Engine/MasterServer`) lists the matches and gets joiners through that router. No match traffic goes through it. Its messages are in `MasterServerProtocol.cs`:

1. The host sends `MasterRegister` from the match's own socket for as long as the match runs. This keeps the match listed, tells the master the match's public address, and keeps the router's mapping for it open. The match is only listed once the host echoes a key sent to that address, so no one can list a match at someone else's.
2. A joiner sends `MasterJoinRequest` from the socket it will connect with. The master introduces the two with Lidgren's `NetPeer.Introduce`, and also sends a `MasterJoinReply`, since Lidgren only ever reports success. Lidgren then makes both sides send packets to each other ("punch"), which makes their routers let the other in. The joiner repeats this step until a punch gets through.
3. Lidgren gives the joiner the address that got through (`NatIntroductionSuccess`), with the token from its request to prove it's from this introduction. The joiner connects to that with the normal netcode.

The socket for direct P2P connections is introduced to the host in the same way, but already knows the host's address, so it only needs the host's punches and ignores its own side of the introduction. The relay sees its public address, and gives it to the other players so they can punch through to each other. After a restart, players rejoin from a new socket, so they go through the master again.

Everything is sent unconnected, which skips Lidgren's app identifier check, so one master server can serve every game version. Matches are filtered by `BackCompatId` instead. Any message can get lost, so senders repeat them. A list reply is never bigger than its request, so the master can't be used to flood someone with a forged address.

Hole punching fails when a router uses a different public port for each destination (symmetric NAT, common on mobile networks) and the other side's router is strict too. There's no fallback for joining the host. Two players behind the same public IP are introduced by both their local and public addresses. If they aren't on the same local network (CGNAT), only the public ones can work, and only if the provider's router supports hairpinning.

Lidgren handles introductions by itself and can't check that they're from the master server. Anyone who knows a host's address can therefore make it send a few small packets to addresses of their choice while it hosts an internet match.

## Message Delivery

Inputs are NOT sent reliable ordered, for performance reasons, even though it would save us from resending lost inputs ourselves. Inputs go out every frame and any delay is felt right away, and with reliable ordered, one lost packet holds up every input behind it until Lidgren's resend arrives, at least a full round trip later. Instead, input messages are unreliable and each one repeats every frame the recipient hasn't acknowledged yet, so a lost packet is covered by the next one, a frame later.

Likewise, input messages are split into chunks below the MTU instead of letting Lidgren fragment them, since losing one fragment loses the whole message. Reliable delivery is fine for rare messages that can wait, like chat and the lobby sync.

## Bandwidth

It's important to understand bandwidth budgets to make the game work well for a wide audience and not hog data plans or shared bandwidth. For bandwidth usage analysis and optimization, see bandwidth.md.

## Trusting Clients

The game is open source, so assume any client can be modified. The relay server never trusts a player id a client claims on its own. A request or connection proves which player it's from with that player's join token (OnlineMatch.JoinToken, never sent to other clients), or by coming from that player's own relay connection. Host-only actions (start, settings, teams, restart, pause, kick, mute) also check that the player is the current host. Likewise, clients never trust a sender id inside a message: the relay stamps relayed inputs with the player of the connection they came from, and a direct P2P connection only accepts input messages, taking the sender from the connection. A direct P2P connect must give the key the relay made for that pair of players at match start and sent only to those two, so no one else can connect as either of them.

This only stops impersonation. Players in a match can still cheat or grief through their own inputs, since lockstep netcode trusts every client's simulation. The host's remedy for that is kick and mute.

Overall, the security model is a best effort, but deliberately doesn't try to go too far in fixing everything. Because there are no official servers and this project is expected to survive "underground", the most common hosting model will probably be an organizer with a group of friends/followers in a small community. Thus a rogue host is less likely, but rouge clients could sometimes slip in, which the security is more geared towards.
