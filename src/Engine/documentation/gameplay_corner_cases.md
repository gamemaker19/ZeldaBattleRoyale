When adding or changing gameplay functionality, especially involving character states and items, consult this checklist to make sure you address corner cases and bugs.

----------------------------------------------------------------

CharState change - how does the feature interact with the player changing their CharState? There are many: hurt, die, various status effects, win, swim, etc. Consult the full list of CharStates in code as there are too many to list here. Ask the following questions:
  - Should this prevent certain state transitions altogether from happening?
  - Should this use an existing CharState attribute or get a new one created (or hard-code if its the only one with a new "property" need?)
  - Is there cleanup needed on state exit?
  - Death is a special case since the character is no longer in play, and should be considered carefully for the feature
  - Swimming is another special case since movement is completely different

Pseudo-states - non-CharStates like burn, bunny transformation, invisible, and any more not listed, that can co-exist with different CharStates. Should this feature undo or be invalid for any of these?

Player owned actors - lifted objects, bryana ring, thrown boomerang, somaria projectiles, etc. Should this clean up any of them? If the feature is adding a new one of these, when should it be cleaned up/invalid? Consider death (most of the time these should be cleaned up), section change (sometimes cleaned up), etc. Also consider the reverse: the actor can be destroyed or moved out from under its owner (thrown into water or a pit, blown up, dropped through a fall entrance). Any reference the owner keeps must check isDestroyed or be cleared, and shouldn't assume the actor is in the owner's section.

Section change - if the player goes to a new map section, will this feature break? Should it do some cleanup? Should it be prevented from entering new sections altogether?

Item tossing - what if the player tosses an item? Should the effect be cancelled or cleaned up? Should the item not be tossable at all in specific states? Players can toss items in the idle state, but say if an ability affects the idle state, cleanup may be required on toss, or the toss should be prevented

Item switch - if the feature creates or transforms an item (i.e. magic powder, upgrade zones, the smithy, catching with the net), it should respect the item switch: don't turn an item into one players switched off (Items.IsSwitchedOff). Players switch items off because they find them overpowered or buggy, and expect them gone entirely. Only matters for player-switched-off items, not ones absent by default.

Storm - how does this feature interact with the storm? Should it work in the storm? What if the player is carrying a moon pearl? The pearl can be lost or tossed at any time.

Sounds - sounds that aren't brief should be cancelled whenever the relevant state/effect/etc is cancelled

Effects - consider cancelling long running anims/effects as well if it makes sense or is tied to the sound

Z-Index rendering - states that involve actors rendering at certain z-indices should strive to use the z-index component wherever possible to ensure things like burn, wadable sprites, etc. are drawn accurately. In addition, states that AFFECT actors need to carefully consider whether they should affect the render position or the actual position, especially if not using the shared collision detection logic which accounts for this

Z-Index rendering (HUD) - if drawing HUD elements, whether in world space or in the HUD screen coordinates, make sure the z-index rendering makes sense. Important stuff should generally go higher. Key indicators should not be hidden under other things or by higher z-index tiles or actors. If unsure, ask the prompter.

Other players - consider how the feature will manifest from another player's perspective, whether it's a different player or a spectator of the current player. It should be reasonable and not broken or missing functionality.

Frame-perfect bugs - this is the nastiest and a rabbit hole as these can be quite complex to detect and understand, yet can lead to game-breaking exploits. Ask yourself, if someone presses buttons with perfect frame timing (i.e. on an exact frame of a transition, multiple actions in one frame, etc), does the game break?

Shield interactions - how does this projectile or attack interact with a player's shield? Is it shieldable?

Landing in water or pits - if the feature moves the player while suppressing the usual water/pit checks (disabled wall collider, airborne, mid-pull, etc), what happens when it ends over water or a pit? The generic water check jumps the player back to their previous position, which may also be water, so they can loop jumping back and forth. Like ledge jumps and the hookshot pull, it should drop them straight in and return them to where the movement started

Respawn spots - water and pit respawns return the player to a saved spot (lastLandPos, lastNonPitPos) with brief invulnerability. If the feature moves the player (teleports, MoveToSection), it must never save a spot inside the hazard: respawning back into it, still invulnerable, loops for good. For example, a whirlpool's exit saved as lastLandPos made a player who turned bunny in the storm there (or just tossed their pearl) unkillable, a cheap win

Ledge jump state - should the player be able to ledge jump in this state? If so it needs both canLedgeJump and an entry in LedgeJumpState.CanChangeFrom, since the flag alone silently can't jump (intentional for some, i.e. LiftHeavyState). The jump suspends the state rather than exiting it and resumes it on landing, so consider anything the state shows or tracks that should carry through the jump, i.e. held items, flips and charge timers

Bots - should bots be aware of this feature for their behavior? Would it require a complex new abstraction or else it would break them? Sometimes this work should be deferred to improving the entire bot "behavior tree/node" system first if it can't accomidate it elegantly yet. However, if some mechanic lets you "cheese" bots for an easy win because they react to it poorly or not at all, it may be higher pri to address than something that gives a bot extra embellished behavior.