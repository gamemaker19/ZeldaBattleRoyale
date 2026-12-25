---
name: polish-mode
description: Put gameplay/visual values into polish mode (a temporary hot reloadable JSON) so the dev can iterate on them without recompiling, and later "burn in" the final values back into code. Use for prompts like "I want to polish the master sword pull", "let me tune the bird's arc", "put X in polish mode", "make the sparkle offset hot reloadable", "burn in", "I'm done polishing X".
---

Read `src/Engine/documentation/local_dev/polish_mode.md` first and follow it. It has the philosophy, the code to touch, and the exact steps for entering polish mode and burning in.

The idea: polishing needs the dev's taste and fast iteration. Agents lack the taste but make the mechanical conversions cheap, so values only live in JSON while they're being polished and always end up back in code. Never leave polish data lingering, and don't hesitate to re-enter polish mode for something that was burned in before.

When to use it:
- It's a heavy tool. For a small or simple ask ("make it a bit higher"), just change the code, since a few iterations of plain prompting is often all it takes. Use polish mode when the dev asks for it, or when the polish clearly needs many rapid iterations (animations, effects, controls/feel). If you're unsure, do the quick change and mention polish mode is available.
- Not for game balance or difficulty. Those go through slower-term systems (balance configs, agentic loops of match runs, see the agentic-loops skill).

Entering polish mode:
- Figure out which hardcoded values the dev will want to iterate on, reading the relevant code. Keep the set small: each extra value multiplies the combinations the dev has to try. Include only the values that plausibly affect the look or feel they described (timings, offsets, distances, frame indices, speeds), and prefer one value that drives several things over many independent ones. Not every constant in the file.
- The set of values is disposable. If the approach changes mid-session (a different animation algorithm, say), replace the polish class and JSON with a new set rather than bolting new values onto the old one. If a value they'd obviously want doesn't exist yet (i.e. a delay that's currently implicit), add it with a default that keeps today's behavior.
- The JSON starts with the current values, so nothing changes until the dev edits it. Check the game still builds.
- Reply with the JSON's full path, a one-line meaning for each value (units: pixels, frames at 60fps, etc), and that R hot reloads in a Debug build. Offer PolishTweaker if some values are positions they'd rather nudge by eye.

While polishing:
- The dev judges the look. When they give feedback ("higher", "a bit later", "the rays look off"), prefer editing the JSON over code so they don't have to rebuild, and say what you changed.
- When the dev is hunting for a value, suggest binary search: a clearly too low and too high value, then halve the gap. Structural changes (a new value, per-direction split) are fine in code, keep the JSON in sync.
- Don't launch the game unless asked. The dev usually runs it with F5.

Burning in:
- Use the JSON's current values, which may differ from what you wrote. Burn in exactly those, delete the JSON/field/class/tweakables, grep for leftovers and build. Don't commit unless asked.
- If PolishData.cs has fields for other things, leave those alone unless the dev says to burn in everything.
