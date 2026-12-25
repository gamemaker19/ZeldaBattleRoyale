When adding or changing gameplay, especially attacks, items and anything that hides, moves or protects a character, check it against these guidelines. They describe design intent, not current numbers, so read the code for exact values.

----------------------------------------------------------------

**NON-NEGOTIABLE - these must hold. A violation is a bug to fix, not a tradeoff to weigh**

Reaction time before a hit - never allow a player to get a shot in on another player (that is in a controllable, movable state), especially a high damage one, without the recipient being able to react first. For example, the player should not be able to swing a sword out of a cape, or uncape and immediately swing it on the next frame. Prevent this with attack-preventing invuln frames, cooldowns, or similar.
  - Watch for anything that hides a character or moves them somewhere new: invisibility, hiding spots, map section changes, warps, landings, respawns. The moment they reappear is when a free hit is most likely
  - Attack-preventing invuln (DamagableComponent.StartAttackPreventingInvuln) is the usual tool. It's symmetric: the character can't be hit as they appear, and can't attack until it wears off. Use the standard DamagableComponent.RevealInvulnFrames unless there's a reason to differ
  - A visible or audible tell before the hit counts as reaction time, i.e. a windup animation, a projectile's travel time, or a fuse. Instant hitboxes like melee swings need it the most
  - Cooldowns that stop invuln from being chained shouldn't also drop the attack prevention, or the cooldown window becomes the exploit
  - Attacks already in progress (charges, dashes) shouldn't carry through a reveal or transition, so cancel them instead

Online fairness - reaction windows must account for online input delay, not just offline play.
  - A window that's fair offline can be impossible to react to with real latency, so judge invuln frames, tells and timing windows (i.e. shield timing) at realistic online delay
  - This is the concrete test for the reaction time section: could a player on a typical connection actually react?

Frame perfect input sequences, such as switching items in one frame, or using an item and then switching to and using another on the next, must not reset a cooldown or limit and allow spamming projectiles that the item alone wouldn't.
  - For example, bombs used to be placeable as fast as the button allowed, every frame. This allowed you to fill an entire battlefield of them in an instant. They're now capped to a couple active at a time
  - Keep cooldowns and limits on the character (or on what they apply to), not on a state or selected slot that switching away and back would reset
  - Watch for duplicate items, i.e. two of the same item in different slots, each with its own cooldown or limit
  - Watch for alternating between two items whose cooldowns don't share, so each covers the other's downtime. This is more acceptable if each item has its own resource cost or visible tell

Lockdown chains - no combination of disables should keep someone locked down indefinitely, especially in teams mode.
  - Freezes, stuns, quake, the boomerang and knockback into hazards can all chain. Make sure the target gets a real window to act or escape between them
  - Disables that grant no invuln (i.e. a no-damage boomerang stun) are the riskiest, since nothing stops them landing again. Boomerang and hookshot stuns used to restart a stun in progress, so they could chain indefinitely. Now a stun can't be restarted by another stun hit
  - The short cooldown between status effects is enough, since a target who holds a direction and moves out unpredictably is hard to disable again right away
  - Ice rod refreezing is a borderline case. The thaw invuln blocks a refreeze and the target can move during it, and the ice rod's projectile can be dodged, but one user can still freeze someone many times per magic meter
  - Unlike the teams synergy section, which is about a single burst of damage, this is about how long someone is kept unable to act

----------------------------------------------------------------

**DEBATABLE - judgement calls. Weigh them, discuss borderline cases, and record the reasoning here**

Projectile spam - in general, don't allow spamming large amounts of a projectile quickly without repercussions or limits. Use a cap on how many can be active at once, a cooldown, a resource cost, or a condition that's easy for opponents to break.
  - Sword beams are a borderline case. They're kept because swing fatigue slows down button mashing, only one can be out at a time, and they only fire at full health, so even small chip damage stops them cold
  - Boomerangs and cane blocks are capped at one out per item held, so having more out costs inventory slots
  - The lamp is a judgement call. It fires fast, but each flame costs magic, so a full meter is gone in a few seconds and it's short range
  - The bow is a judgement call too. It's only limited by its animation and arrow count, but arrows are low damage, shieldable and dodgeable since they travel
  - Consider the worst case of someone mashing or holding the button for the whole fight, not just normal use

Counterplay - items in general should have some form of counterplay. If no item or tactic counters another item, that may be a red flag worth investigating (though there may be exceptions to the rule - apply judgement and discuss for suggestions).
  - The "checks and counters" section of each item page should be a healthy sized list in most cases
  - Magic Mirror was a borderline case, so it now leaves behind a portal that both enemies (and allies in team modes, which helps it there) can use, giving it counterplay (you can pursue someone) and improving its team mode usefulness
  - Watch for one item quietly breaking another's counter, i.e. Cane of Bryana's ring used to make every potion uninterruptible (see the synergy section)

Information fairness - be deliberate about what a mechanic reveals to or hides from opponents, since information is power.
  - Examples: the cape hides health bars and shows the shadow only to allies, the Pendant of Wisdom shows health, the flute map shows player markers, and bushes hide characters from the minimap
  - Hiding information from opponents should come at a cost, like the cape's magic drain
  - Spectators should see what the followed player would see, so nothing leaks through spectating

Item synergy - watch out for item synergy that is oppressive.
  - Cane of Bryana into Hurricane Spin or a Medallion spell is a borderline case, but kept due to the heavy magic drain and the ability to move out of the spell or counterattack in most cases
  - Cane of Bryana with potions that refill magic (green and blue) was oppressive, so starting to drink one drops the ring. Otherwise the drink couldn't be interrupted and each one refueled the ring for several more seconds, working around the magic drain that justifies Bryana's other synergies and the "wait for their magic to run out" counter. Red potions keep the ring, since the magic drain still limits it

Teams synergy - watch out for oppressive synergy in teams mode.
  - This is a bit debatable since sometimes a tactic takes good teamwork and coordination and should be rewarded. But if a combo is disproportionately easy to pull off for how strong it is, re-consider
  - A Quake stun into a powerful move like a high sword tier spin attack is a borderline case
  - Allies alternating Quakes could keep an enemy stunned, and bunnied after, for a long stretch. Borderline: each cast is long, costs a lot of magic, and leaves the caster vulnerable before the quake lands, so the victim's allies can punish it

Teams usefulness - when adding or changing an item, at least consider how it plays in teams mode and whether it could support teammates there.
  - Not every item needs a teams use, but ask whether it could have one, i.e. Magic Mirror's portal that allies can follow through
  - If an item has a cool or notable teams usage, mention it in the item's page in docs/items too

Item stacking - watch out for stacking many of the same item and consider if it's oppressive.
  - Moon pearls already guard against this, draining all at once to prevent storm camping forever
  - Many bottled fairies, used to outlast the enemy, is a borderline case. A fix could be to make the revive use up all your bottled fairies at once, which is being debated
  - Many bottled bees is a minor borderline case. Releasing one isn't a state change, so switching slots and releasing every frame can swarm a target within a few frames. It's bounded by bottle slots, each bee is single use and low damage, and a sword, net or cape counters them
  - Consider item tossing when designing a stacking limit. A player can toss extras before they're consumed and pick them back up after, i.e. dropping spare fairies before a revive so it can't use them all up. That doesn't make a limit worthless, since it still helps in many cases, like mid-fight when there's no time to toss and pick back up. For moon pearl, it was handled by making the pearls drain in the storm even if dropped in them.