# Bandwidth

It's important to analyze bandwidth usage to see how the game will behave with varying internet speeds and caps.

> **F = frames per input message**: how many frames of input each message carries, i.e. the frames the recipient hasn't acknowledged yet. It's about the round trip time in frames plus 2. Higher F means a slower or more backed up connection, and every message gets bigger with it.

## FrameInput

`FrameInput` (src/Engine/Netcode/FrameInput.cs) is one player's input for one frame, and what input messages are made of. Here is the bit anatomy of an input (everything containing actual data of an input in one frame):

| Bits | What |
|---|---|
| 0 - 7 | Held: up, down, left, right, attack, action, item, roll |
| 8 - 15 | Pressed: the same 8 controls |
| 16 - 21 | Special action id, 0 for none. Press only controls with no bit of their own (item select, emote, tosses, bot takeover) and menu only ones (swap items, drops, voice commands). Only one fits per frame |
| 22 - 31 | Special action argument, i.e. which slots to swap or how many rupees to drop |

The above works out to be 4 bytes in size. However, the protobuf code and optimization is complex so this number can vary. Here are some ways the byte size can vary:

| Input | Bytes |
|---|---|
| Nothing held | 1 |
| Held controls, presses of up to action | 1 - 2 |
| Item or roll pressed | 3 |
| A special action | 3, 4 with an argument under 64, 5 with a bigger one (i.e. dropping 64+ rupees) |

Why would they vary so, instead of being 4 bytes always? Protobuf doesn't send the bits as a fixed 4 byte int. It sends them as a varint. This means smaller numbers take fewer bytes but larger ones can take more. This is fine since special actions are rare and pressed is uncommon. The common case, only held inputs, is usually 1 byte.

An input message sends every frame's bits in one packed list (`PeerToPeerInputUM.frameBits`), so the list's 2 byte header is only paid once per message, not once per frame. Bot inputs are packed the same way. Sending each frame as its own `FrameInput` instead would add about 3 bytes of headers per frame.

## How input traffic adds up

- Every client sends one input message (PeerToPeerInputUM) to every other player it's directly connected to, every tick (60 a second), even with no new frames, since it also carries the ack. Players reached through the relay share one message instead (see Relayed inputs).
- A message repeats every frame the recipient hasn't acknowledged (F). The delay frames don't add to it, since the newest frame sent and the newest frame acked are both that many frames ahead. Roughly: F is 3 on a LAN, 8 at 100 ms round trip and 14 at 200 ms. Relayed inputs count the round trip through both players' connections to the relay.
- Under congestion, F grows with the round trip, but the send rate doesn't change and lost packets never trigger extra sends. Lockstep also caps F, since a player who stops getting your inputs stalls and stops sending theirs, and you stall soon after.
- A message costs about 66 bytes of overhead, plus 2 per frame (estimated, usually 1). The bot input owner (the host) also sends bot inputs (see below).
- When the direct connection to a player is stalling or slower than the relay, inputs to them go both ways (ShouldAlsoSendViaRelay): their own direct message, and in the relayed one.
- Everything else (chat, map markers, the lobby sync, Lidgren's pings and acks) is small next to inputs during a match.

## Relayed inputs

Each tick, a client sends one message for every player it reaches through the relay, instead of one per player. The packet header lists each recipient with its own ack and time sync slack (`PeerInputRecipients`, about 5 bytes each), and the relay sends each recipient the same payload with only its entry, without deserializing it. So relayed upload costs about one message plus 5 bytes per recipient, while what each recipient downloads, and so the relay's upload, is the same as a message of its own.

The shared message starts at the earliest frame any of its recipients still needs, so the others get a few frames again that they already have. A recipient 8 or more frames behind the median (lagging or losing packets) gets its own message instead, so one bad connection doesn't make everyone's bigger.

An embedded relay gets the upload saving only for the host's own inputs: everyone else's still go out through the host's connection when the relay passes them on.

These numbers are worked out by hand from the encoding, not measured. For real numbers, run the online match tests' bandwidth measurement (see agentic_loops.md).

## Bot inputs

Bot inputs only exist in the bot input owner's frames, which makes the host's upload the biggest cost in a match with many bots. They're packed at about 2 bytes each (estimated, measured about 1) and mostly repeat frame to frame, so a message only sends them in full for its first frame: about 5 + 2 × bots bytes (173 with 84 bots). Each later frame sends a bitmask of the bots whose input changed (one 32 bit word per 32 bots) and just those inputs (`PeerToPeerInputUM.botInputChanges`), about 2 + 2 × (mask words + changed bots) bytes, so 28 with 10 of 84 bots changing. Frames only reference earlier frames in the same message, so each message decodes on its own even if others were lost. Debug builds decode every message they send and compare it to what was encoded, since a bug here would desync bots.

So the bot owner's traffic still grows with F, but mostly by the small later frames, and a message fits about 27 of them under the 1000 byte target.

## Lag feedback loop

Lag and upload feed each other: more lag means a higher F, so bigger messages and more upload, and once that's more than the connection can upload, packets queue in the router, adding more lag. It's worst for the host with many bots, since every extra frame of F costs bot inputs times every other player. Lockstep caps it (players stop getting new frames, stall and stop sending), but only by freezing the match. Sending only changed bot inputs weakens the loop rather than removing it: in `StressFullMatch`, Moderate lag raised the host's upload 7x before it and 3x after (see Measured). Breaking it fully would mean not repeating every unacked frame every tick, i.e. repeating older frames less often, at the cost of slower recovery from lost packets.

## Estimates

Per other player, per direction, assuming 10 of 84 bots change input each frame:

| Case | LAN (F = 3) | 100 ms (F = 8) | 200 ms (F = 14) | Notes |
|---|---|---|---|---|
| Human's inputs | 0.035 Mbps | 0.039 Mbps | 0.045 Mbps | |
| Bot owner's inputs | 0.14 Mbps | 0.21 Mbps | 0.29 Mbps | 84 bots |

16 humans, no bots. Every player sends to and receives from 15 others, so the host is no different:

| Player | LAN | 100 ms | 200 ms |
|---|---|---|---|
| Any player, upload | 0.5 Mbps | 0.6 Mbps | 0.7 Mbps |
| Any player, download | 0.5 Mbps | 0.6 Mbps | 0.7 Mbps |

16 humans and 84 bots (100 players), all connected directly. The host also sends every bot's input to the 15 others:

| Player | LAN | 100 ms | 200 ms | Notes |
|---|---|---|---|---|
| Non-host, upload | 0.5 Mbps | 0.6 Mbps | 0.7 Mbps | Same as no bots |
| Non-host, download | 0.6 Mbps | 0.8 Mbps | 0.9 Mbps | 14 humans plus the host and its bots |
| Host, upload | 2.1 Mbps | 3.1 Mbps | 4.3 Mbps | Sending every bot input every frame instead: 4.2, 10.4 and 17.9 |
| Host, download | 0.5 Mbps | 0.6 Mbps | 0.7 Mbps | Same as no bots |

The same match with everyone relayed. Downloads are the same as above:

| Player | LAN | 100 ms | 200 ms | Notes |
|---|---|---|---|---|
| Non-host, upload | 0.07 Mbps | 0.07 Mbps | 0.08 Mbps | One message for all 15 |
| Host, upload | 0.17 Mbps | 0.24 Mbps | 0.32 Mbps | |
| Relay server, download | 1.2 Mbps | 1.3 Mbps | 1.5 Mbps | Every player's upload |
| Relay server, upload | 9.6 Mbps | 12.1 Mbps | 14.8 Mbps | Every player's download, the same as when each recipient got its own message |

Fewer humans scale these down by player count: with 2 humans and 98 bots, the host uploads to just one player.

## Packet rates

Weak network hardware usually runs out of packets per second before Mbps, Wi-Fi especially, since every packet costs a fixed amount of airtime however small it is. Lidgren packs the messages queued for one connection into as few packets as fit the MTU each flush, and clients flush once per update, so:

- Direct: each peer is its own connection, so one packet per peer per tick, even for the host's bot inputs (a message stays under the 1200 byte packet).
- Client to relay: one shared message a tick (see Relayed inputs), so one packet, two if a big lag spike makes it split.
- Relay to clients: the relay sends each recipient its copy and flushes about every loop (around 1 ms), so forwarded inputs mostly go out one packet each.

16 human match, estimated packets per second:

| Player | Out | In | Notes |
|---|---|---|---|
| Any player, direct | ~900 | ~900 | 15 peers × 60 |
| Any player, relayed | ~60 | ~900 | |
| While also sending via the relay | up to ~960 | up to ~1,800 | ShouldAlsoSendViaRelay, the receiver gets both copies |
| Relay server, everyone relayed | ~14,400 | ~960 | An embedded relay puts this on the host's machine |

- Wired network cards of any age handle these easily (even cheap ones do 100k+ packets a second), and so do typical home routers. Serious LAN parties are usually wired, so this is the common case.
- A home Wi-Fi player with a good 5 GHz signal should be fine. A weak 2.4 GHz signal or an old 802.11g/n adapter can spend much of its airtime on ~1,800 tiny packets a second, which shows up as jitter and stalls. Stalled direct connections also start sending via the relay, adding packets to the same weak link.
- Laptop Wi-Fi power saving adds jitter (10 - 100 ms) that delay based netcode feels, likely a bigger real world problem than raw capacity.
- Many Wi-Fi players on one access point would be the worst case, since direct traffic between them crosses the air twice, but it takes most of a 16 human match on one access point to matter, which is unusual.
- A self hosted internet relay forwarding a full match handles ~14,000 packets a second, more with several matches at once. A small VPS usually manages that, but it's the main place fewer packets would help without any Wi-Fi involved.

Two ways to cut packets, neither done since no real problem has been seen yet, so measure first:
- Flushing the relay every few ms instead of every loop would pack forwarded inputs to the same recipient together, at the cost of that much latency. The gain is uncertain since senders aren't in step.
- Clients nobody waits on (dead, won or spectating, and not the bot input owner) could send at ~15 Hz instead of 60, after a short grace period so a lost packet right at death can't stall peers. That cuts their packets by 75%, but only helps mid to late match, and makes messages to them repeat a few more frames since their acks come less often.

## Measured

On one machine, Nov 2026, from the match tests' STATS lines (see "Measuring bandwidth" in agentic_loops.md). Bytes are Lidgren's counts, which likely leave out the IP and UDP headers (about 28 bytes a packet). Repeat runs were within about 3%. Rows not marked "packed frame bits" were measured before input messages sent the frames' bits as one packed list, which saves about 3 bytes per frame.

`StressFullMatch`: a real 100 player match (8 windows on bot takeover, 92 bots, battle bus included), 120 game seconds. The host uploads to 7 other players:

| Case | Host upload | Client upload | Client download | Notes |
|---|---|---|---|---|
| No lag, every bot input sent every frame | 82.0 KB/s | 14.0 KB/s | 23.6 KB/s | |
| No lag | 61.0 KB/s | 14.7 KB/s | 21.2 KB/s | 26% less for the host. F is only about 1.6 on localhost, so most frames are a message's full first frame |
| `Moderate` lag, every bot input sent every frame | 570 KB/s | 34.7 KB/s | 113 KB/s | 102 ms ping to the relay each, so F about 14 |
| `Moderate` lag | 189 KB/s | 34.7 KB/s | 56.6 KB/s | 67% less for the host, 50% less client download |
| `Moderate` lag (Dec 2026) | 130 KB/s | 16.1 KB/s | 33.1 KB/s | Packed frame bits, direct connections up between every window |
| `Moderate` lag, relay only (Dec 2026) | 30.5 KB/s | 6.0 KB/s | 41.0 KB/s | `ROYALE2D_MATCH_TEST_RELAY_ONLY=1`, with one shared relayed message a tick: 77% less host upload, 63% less client upload. Client download is higher, likely since relayed inputs take both legs of the simulated lag, so F is bigger |

`PerfCrowdedMatch` (2 windows, 28 bots fighting with swords). All but the last two rows are from before sending only changed bot inputs:

| Case | Host upload | Client upload | Notes |
|---|---|---|---|
| No lag, before packing bot inputs | 7.9 KB/s | 2.1 KB/s | F about 1.6 on localhost |
| No lag | 5.3 KB/s | 2.1 KB/s | 33% less for the host |
| `ROYALE2D_MATCH_TEST_LAG=Moderate` | 29.6 KB/s | 4.9 KB/s | 101 ms ping to the relay each, so F about 14 for relayed inputs |
| `ROYALE2D_MATCH_TEST_LAG=Slow` | 54.2 KB/s | 7.9 KB/s | About twice Moderate's lag, so F about 25 |
| No lag, packed frame bits (Dec 2026) | 4.1 KB/s | 2.0 KB/s | Little change for the client, since few frames repeat on localhost |
| `ROYALE2D_MATCH_TEST_LAG=Moderate`, packed frame bits (Dec 2026) | 6.4 KB/s | 2.5 KB/s | Client upload half of Moderate's above. The host's drop is mostly from sending only changed bot inputs |

Traffic grows with F as described above. Working backwards from these, a packed bot input was about 1 byte here and a message's overhead about 33 bytes, so the estimates above (2 bytes a bot) likely overstate the real bot traffic. Bots that press more buttons or use special actions send bigger inputs, so measure a busier match before relying on that.

## Reference benchmarks

Looked up Nov 2026, rough.

| Reference | Download | Upload | Notes |
|---|---|---|---|
| Fortnite, played locally | ~0.07 - 0.2 Mbps | ~0.03 - 0.1 Mbps | From the commonly cited 50 - 150 MB per hour combined (consumer guides, not measured). Split inferred at about 2:1, since the server sends world state and the client sends inputs |
| Typical cloud gaming, 1080p 60 fps | ~20 Mbps | ~0.1 Mbps | Download averages the providers' recommendations: Xbox Cloud Gaming 10 - 20 (10 on mobile), GeForce NOW 25 (15 at 720p). Upload inferred, since only controller input goes up |
| Home cable plan | 300 - 1000 Mbps | 10 - 50 Mbps | Upload stays low even on pricier plans, a limit of the technology |
| Home fiber plan | 300 - 1000 Mbps | 300 - 1000 Mbps | Usually symmetric, so upload matches download |
| US median home connection | 316 Mbps | 68 Mbps | Ookla, Q1 2026 |
| Mexico median home connection | 94 Mbps | ~40 Mbps | Ookla, 2026. Upload inferred from Totalplay's 134 down / 53 up ratio. Typical to slow for Latin America: Chile, Peru, Brazil and Colombia are faster |

A non-host uses many times local Fortnite (1.1 - 1.6 Mbps up and down combined), since inputs go to every player instead of one server, but well under cloud streaming. A host with many bots uploads 2 - 4.3 Mbps to directly connected players (far less when relayed), within a typical cable upload, but home connections upload far less than they download, so it's still the tightest number here.

## 100 human match bandwidth

This is theoretical, since matches only support 16 humans. It assumes 100 humans and no bots, so every player sends only their own inputs to the 99 others.

| Case | LAN (F = 3) | 100 ms (F = 8) | 200 ms (F = 14) | Notes |
|---|---|---|---|---|
| Each player (per direction) | 3.4 Mbps | 3.9 Mbps | 4.5 Mbps | Upload and download are each this much, since every player sends to and receives from the 99 others |
| Each player, packets sent | 5,940 packets/s | 5,940 packets/s | 5,940 packets/s | Direct: one packet per player per tick, whatever the ping. Relayed, one shared message is about 60, but each player still receives about 5,940 |
| Relay server, upload | 342 Mbps | 390 Mbps | 447 Mbps | If every player is relayed. Its download is far less, about 27 - 28 Mbps, since each player sends it one shared message |
| Relay server, packets forwarded | 594,000 packets/s | 594,000 packets/s | 594,000 packets/s | If every player is relayed |

The per-player bandwidth would fit most home connections, though it's about as much upload as a 16 player host with 84 bots on a LAN. With direct connections off, every player's upload drops to one shared relayed message a tick, about 0.27 Mbps and 60 packets a second, but nothing else changes: each player still receives 99 messages a tick (about 5,940 packets a second and the same download), and the relay still sends all of them. The packet rate is the real wall: thousands of packets a second strains home routers, and a relay forwarding over half a million a second would need a server class machine and connection.

Looking at these numbers should explain why only 16 human players are supported. Near those limits, the packet rates would strain most home routers (even affluent ones), the relay server would need data center hardware, and this game was meant to be played with friends in private matches. 100 direct P2P connections to other players, if that's on, would also be quite unwieldy and risky.