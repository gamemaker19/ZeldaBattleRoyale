# Netcode Rationale

Why the netcode syncs inputs with delay (deterministic lockstep) instead of rollback or state syncing. See overview.md for how it works.

## Why Not Rollback

Rollback was considered, but introduced many problems. This isn't a fighting game with 2-4 max players in a map that's basically one small empty hall. There is a huge map with a ton of persistent state with 16 human players and a lot more bots. This makes rollback incredibly complex and error-prone, performance intensive, and in the end the amount of rollbacks triggered could make the experience even worse than laggy delay.

Under very laggy conditions at least, rollback can also result in artifacts like teleporting players, hits you thought landed being rewound, and getting hit by attacks you never saw coming (though as a counterargument, with delay-based netcode, the same amount of input lag could also make the game unplayable.)

That being said, a fork of the game that introduces rollback and reduces player count to 4 and/or game mode to gladiator only, could be interesting, and might work well. But it would require large architectural changes.

## Why Not Server-Authoritative State Sync

This one is more contentious. We could have had a single server run the authoritative game (or even the host's computer acting as the server), with players sending their inputs to it and it sending game state back. This is how games like Fortnite work.

There are several pros of server-authoritative state:
- It scales better from a bandwidth perspective, as payload sizes (with the server sending each client only nearby state) don't grow nearly as much per player count as an input system where everyone's inputs go to everyone else. This approach would have made 100 human matches more feasible.
- Cheating is harder, because the game could send each client only the state it should know about, not entire game/map data.
- One slow player doesn't lag everyone. Each client's latency is only its own connection to the server. 
   - However, if the server doesn't wait for a laggy player (e.g. client-side predicting, lag compensation, interpolation, etc), the laggy player will see rubber banding and get hit by attacks that looked like misses, and with lag compensation, others can get hit by the laggy player from where they used to be
   - If it DOES wait for a laggy player, like our input syncing lockstep does, everyone feels the lag but there are no unfair hits (this is the fundamental netcode tradeoff of getting hit from a screen away vs input lag). Server-authoritative doesn't require prediction/interpolation, so this is an option for it too
   - Note that rollback would not have this problem either (one slow player lagging everyone) but comes with its own drawbacks mentioned above, so it's not like server-authoritative is the only way to avoid this
- No determinism requirement and no desyncs, because the server is the sole source of truth, meaning no netcode safety to worry about
- Late joins and reconnects are easier, since the server can just send a snapshot (but this pro is less important for a one-life Battle Royale game where a match starting is a commitment and late joining isn't really a thing anyway)

However, input syncing has its own set of pros:
- It scales better from a server CPU cost perspective, because it just relays inputs, making server compute less expensive
   - The cost moves to clients though, since each one simulates the whole world
   - An authoritative server could get around this by hosting locally, but this would give the host an unfair advantage with zero lag. With lockstep inputs, everyone has a similar delay
- Replays come almost free
- Lockstep and replays actually help debugging too, making debugging bots and other issues easier, especially with AI agents that can watch and analyze replays for buggy behavior
- Lockstep is a natural first step to fighting-game style (GGPO) rollback, since that also syncs inputs and needs determinism. Mods of the game could explore it for Gladiator mode.
- Aside from determinism/netcode safety requirements, it's actually very simple, arguably a lot simpler than server state syncing, letting you write most complex gameplay logic as if it were an offline game

Both approaches have cons, and the cons are basically the inverse of the other's pros, so I'm not going to list those out as they'd be redundant.

So why was the verdict input syncing? Truth be told, it was a very tight, sharply balanced tradeoff, and either could have worked. Certainly if someone wanted to do a fun 100 human player experiment, server-authoritative would have made bandwidth and input lag less of an issue. But I saw this game as being played with a smaller group of friends and less for big pubs, as it's open source with no company running servers, and lends to decentralization. That IMO fits the input sync vision better. (Most maps aren't big enough for 100 players, anyaway.) Aside from the occasional pesky netcode safety/desync problem, it becomes very easy to write any gameplay feature as if it were an offline game. Replays being supported easily is also a perk. Overall, I felt this game plays a lot like a MOBA/RTS over a twitch shooter, with slower paced strategic planning, which lends more to this netcode style.