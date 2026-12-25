# Polish Mode

## Philosophy

- Polishing certain values (arc heights, offsets, frame timings, fade distances, per-direction tables) takes taste and lots of quick iterations. Agents lack the taste, but are great at the mechanical part: pulling hardcoded values out into a hot reloadable JSON, and later burning the final values back into code.
- Since agents make both conversions cheap, polish values don't need to live in JSON permanently. Code is always the source of truth. JSON only exists temporarily, while a dev is actively polishing something.
- The loop:
  1. Dev asks to polish something. The agent puts it in "polish mode": moves the values into a JSON that the game hot reloads
  2. Dev edits the JSON (or uses PolishTweaker), presses R in game and repeats until it looks right. The agent helps with structural asks ("add a delay value", "make it per direction"), but the dev judges how it looks
  3. Dev commits (JSON included is fine) and asks the agent to "burn in". The agent writes the final values back into code as constants and deletes the JSON and its PolishData field and class
- Never leave polish data lingering after polishing is done. If the same thing needs polishing again later, put it back in polish mode. That's cheap
- Why not keep polish data contracts around permanently? Today's set of polish values could be completely different tomorrow, or even later in the same session. i.e. fairy revive could start as oscillating ellipses, then pivot to a different animation algorithm, each needing a different set of values. One hardcoded, permanent set of polish values doesn't hold up to the biggest constant: change

## When to Use It

- It's a heavy power tool for complex polish asks. Often just prompting the agent or tweaking the code yourself is faster, and a few iterations is surprisingly often all it takes. Reach for polish mode when the iterations stop converging quickly or the rebuild/relaunch time starts to dominate
- It's meant for things that demand rapid, iterative feedback: menus, animations, effects, controls. Slower-term tuning like game balance or difficulty should go through other systems (i.e. realtime balance configs, agentic loops of match runs), not polish mode
- Polish mode is for values in code. Sprite data (hitboxes, drawbox offsets, frame durations) is already hot reloadable through the sprite editor

## Polishing Tips

- Keep the set of values small. Every extra value multiplies the combinations to try, and polish gets messy fast. Prefer one value that drives several things (i.e. one arc height the others derive from) over many independent ones, and leave out values that don't visibly matter
- Binary search is often a great way to find a value: try a clearly too low and too high value, then halve the gap until it looks right
- Polish one value (or a small linked group) at a time where possible

## Files and Code

- JSON: <field name>.json next to PolishData.cs, in Royale2D/Debugging. There are none when nothing is being polished
- Saved prompts: saved_polish_prompts/, next to this doc. Some polish tasks are complex enough to warrant keeping their setup as a prompt rather than code, i.e. a temporary debug mode that measures something. Paste it to an agent to recreate the setup, then revert it once done. Prefer this over keeping one-off polish tooling in the codebase
- Royale2D/Debugging/PolishData.cs: one field per thing being polished, loaded in Load(). Gameplay code reads PolishData.main.someThing. The infrastructure (loading, hot reload, PolishTweaker) stays even when there are no fields
- Debug builds read the JSON directly from the repo, so edits are picked up without a rebuild. In debug, the R hotkey (Debug.cs) calls PolishData.Reload(). A JSON that fails to load (i.e. a typo mid-edit) logs the error and keeps the last good values
- Release builds never read polish data and throw on launch if PolishData has any fields. Burn in before a release build. This is also why polish data isn't covered by versioning: it never reaches a release

## Entering Polish Mode

1. Add a class next to the code it tunes (or at the bottom of PolishData.cs), i.e. MasterSwordPullPolish, with public fields named like the values they replace
2. Add a field to PolishData named in camelCase and load it in Load(): mswordPull = LoadJson<MasterSwordPullPolish>(nameof(mswordPull))
3. Write Royale2D/Debugging/mswordPull.json with the current values, so nothing changes until the dev edits it
4. Replace the hardcoded values with PolishData.main.mswordPull.xyz. Read through PolishData.main at the point of use, not a reference cached on creation, so a reload applies to objects that already exist
5. Tell the dev the JSON path, what each value does, and that R hot reloads

- Shape the JSON to how the dev thinks about the values. Per-direction or per-tier tables can be keyed objects ("up": {...}, "down": {...}). Flat numbers are easiest to edit by hand. Use Point or float fields if the dev wants PolishTweaker
- Netcode safety still applies (netcode_safety.md). JSON floats are fine as storage, but convert them to Fd at the point of use, never do float math in game logic
- Changing values mid match only affects your local client, so it desyncs online matches with other machines and replays. Keep polishing offline/local

## Burning In

1. Read the final values from the JSON (the dev's latest edits, not the values from when polish mode started)
2. Write them back into the gameplay code as constants (const, or static readonly Fd for fractional values), in the style of the surrounding code. Keep the exact values: i.e. a JSON 0.75 read through Fd.New(float) burns in as static readonly Fd X = Fd.New(0.75f)
3. Delete the JSON, the PolishData field and its Load() line, the polish class, and any PolishTweakable setups in AdHocDebugScenarios.cs that use it
4. Grep for the field name to make sure nothing still references it, and build
- Burning in is a refactor: it must not change behavior. A replay or online match on values identical to the JSON's plays out the same

## Polish Tweaker

- Debug-only tool to adjust polish data values live with keys instead of editing JSON, then save them back to the JSON
- Only Point and float fields are tweakable. Floats are one-dimensional and only move vertically
- Set up the values in an ad-hoc debug scenario (AdHocDebugScenarios.cs), i.e.
    polishTweaker.SetActive(true);
    polishTweaker.tweakables =
    [
        new PolishTweakable(nameof(PolishData.mswordPull), nameof(MasterSwordPullPolish.rayOffset)),
    ];
- Keys (num lock must be on):
  - Ctrl+T: toggle tweak mode
  - Numpad 3/9: next/previous value
  - Numpad 8/2/4/6: move up/down/left/right (hold Ctrl for 10x)
  - Ctrl+S: save changed values to the JSON. This reserializes the whole file, so formatting may change
- An overlay in the top left shows the selected value and whether there are unsaved changes. Hot reloading (R) discards unsaved changes
- While tweak mode is on it takes over the numpad, so numpad debug hotkeys (i.e. bot control) are disabled
