# Game mode settings: defaults, overrides and saved settings

`GameModeSettings` (src/Shared/Models/GameMode/GameModeSettings.cs) holds a match's gameplay rules (spawn items, item and pickup switches, start hearts, etc). This doc explains where a match's settings come from, since several layers stack on top of each other.

## Why it's this complex

Each layer exists because of a real case:
- **Maps have their own defaults** so a map can set a theme. Dark World turns moon pearl mode on because it fits the setting, while other maps leave it off. A map could also spawn everyone with a themed item. This could also be for balance - a custom map could have balance tweaks in its defaults to suit it in a streamlined fashion.
- **Maps of a game mode share saved settings** because players hop between maps while messing around. Settings carefully tuned on one map shouldn't vanish on switching to the next.
- **Settings a map has its own default for are saved per map**, since they're part of its identity. If shared, tweaking anything in Light World would turn off Dark World's moon pearl mode, and Dark World (no pedestal, so never Default master sword mode) would take away Light World's pedestal sword.
- **Offline and online can have different defaults** because offline matches are mostly against bots:
  - Choosing your own spawn items offline is a bit unfair when bots can't choose well or coherently, short of building them a complex system of ranked item pools. So offline gladiator gives everyone the same fixed items, and online lets players choose.
  - Other settings may also want to differ for bots' sake, e.g. if bots play moon pearl mode badly, it could default off offline.

## The layers, lowest to highest

When a create match menu needs settings for a map, it calls `Assets.GetLastGameModeSettings(mapName, isOnline)`. That returns the **saved custom settings** if there are any, otherwise the **defaults**. The defaults are built in this order, each layer overriding the one before:

1. **Field initializers** in `GameModeSettings`. Enum fields without one default to the enum's first value.
2. **The map's `map.json`** `defaultGameModeSettings`, if it has one. Only the fields it sets change, e.g. Dark World turns on `moonPearlMode`. The map editor's Map Properties only edits `moonPearlMode`; the rest is hand-edited in `map.json`.
3. **Game mode rules in code** (`MapModel.GetDefaultGameModeSettings(isOnline)`), which win over `map.json`:
   - Some fields always come from the game mode, like max choice items and Gladiator's spawn items.
   - Gladiator's spawn item mode is **Fixed offline** and **Player Choice online**. This is the only place offline and online defaults differ.
4. **Map invariant** (`Assets.GetDefaultGameModeSettings`): a map without a master sword pedestal is moved from Default master sword mode to Randomized, or Default would leave it with no master sword. Disabled is kept. The menus don't offer Default on those maps.

Once a match is created, its settings are copied into `MatchSettings` and sent to clients. Nothing below affects a match that's already running.

## Saved custom settings

When the player leaves the Custom Settings menu with changes, the **whole** settings object is saved to `Options.main.lastCustomSettings` (in the options file), not just the changed fields. The keys are picked in `Assets`, next to `GetLastGameModeSettings`:
- Battle Royale: one entry shared by every map, offline and online.
- Gladiator: one entry shared by every gladiator map, with offline and online kept as separate entries.
- Training (offline only, see `MatchSettings.isTraining`): keyed the same way by the map's own game mode, but separate from the real match entries. Training is for experimenting, so changes there shouldn't carry into the next real match. Its defaults are the map's offline defaults. To use the same settings in both, save a preset in one and load it in the other.

On top of the shared entry, a map has its own entry for the settings whose default on that map differs from the game mode's usual one (`Assets.GetUsualGameModeSettings`). Those are never taken from or saved to the shared entry. This is worked out by comparing the defaults, so a new map, setting or custom map needs no list updated. Only the map with the special default is kept apart: a camera zoom set in Light World carries to Dark World, but not to Ocarina of Time, which has its own.

Gladiator's offline and online entries have to be separate because their defaults differ. Since the whole object is saved, one shared entry would carry offline's Fixed into online (or the reverse) the moment anything else was changed, and the other side's default would never apply again.

Rules for when an entry is written or removed (`Assets.SaveLastGameModeSettings` and `ResetLastGameModeSettings`):
- The shared entry is saved whenever something changed. The map's own entry is removed instead if it matches the map's defaults, so a later change to them reaches the player.
- Answering No to the enable rolling prompt (asked once, before the first match a player creates) turns roll off in every shared entry but training's, creating the entries that don't exist yet from the game mode's usual defaults.
- Reset to Default deletes the shared entry and the current map's own entry right away. Other maps keep theirs.
- On load, saved settings are normalized (clamped, empty slots dropped) and the master sword invariant from layer 4 is applied again.

**Gotcha:** saved settings are a snapshot. If you change a default in code or `map.json`, players with a saved entry keep their old values until they Reset to Default. This includes the dev's own options file.

## Switch overrides are relative to the charts, not the map

`itemFrequencyOverrides` and `pickupFrequencyOverrides` are sparse: they only list items that differ from the **global rarity charts** (`ItemRarityChart`, `PickupRarityChart`), not from the map's defaults. Picking an item's chart frequency again removes its override. The menus' "modified" markers compare against the map's defaults instead, so a row can show as modified with no override stored, or the other way round, when `map.json` sets overrides.

Some frequencies are forced by other settings regardless of overrides, e.g. master swords are Off unless master sword mode is Randomized, since in Default the only one comes from the pedestal, and Disabled has none. In Default, `masterSwordUpgrade` decides whether the tempered and golden swords count as switched off instead of their overrides (`Items.IsSwitchedOff`). See `ItemRarityChart.GetFrequency`.

## Spawn items

- **Fixed**: everyone, bots included, gets `spawnItems`. Item switch and rarity limit don't apply.
- **Player Choice**: each human picks up to `maxChoiceItems` from the items allowed by the item switch and rarity limit (Spawn Only items are always allowed, Off never). Their last picks are saved globally in `Options.main.lastPlayerChoiceItems`, shared by every map, offline and online. Bots take a random preset from the Randomized pool for the rarity limit, keeping only items they can pick (a left out one becomes a lower tier of its line, i.e. the fighter's sword for a master sword) and trimmed by priority past `maxChoiceItems`: a melee weapon first, then by bot value. See `World.GetBotSpawnItems`.
- **Randomized** (Gladiator only): everyone, bots included, gets one of the curated presets in `RandomSpawnItemPresets` at random, each player rolled separately. The rarity limit picks which pool of presets, each sticking to items at or under it. Presets with more heart containers than the spawn max hearts leave room for are skipped, unless none fit. Like Fixed, the item switch doesn't apply, but with master sword mode Disabled, master swords become the fighter's sword.

## Storm presets

`stormConfigName` picks one of the map's storm (twilight) presets, which live in `map.json` `stormConfigs` (edited in Map Properties) rather than in code. A map must have one named `Default`, which export enforces. The setting stores the name rather than an index, so a gladiator save of `Fast` carries to other arenas that also have a `Fast`. A map without that name uses its `Default`, and the menu shows it as `Default` while keeping the saved name. Moon pearl mode ignores the preset, since its storm covers the whole map from the start.

`stormStartCircle` (Battle Royale only) starts the storm on a later circle of the preset, as if the earlier ones had already closed in, so the battle bus already shows it. It's stored as is and capped at the preset's circle count where it's used, the menu included. Players can still land in the storm, but bots don't unless the safe zone has too few landable tiles for them all (`BattleBusScreen.MinSafeDropTilesPerBot`), in which case they land anywhere, so a tiny final circle doesn't cram every bot into it at once.

## Presets

Custom settings presets (`Presets.customSettings`) are files in the presets folder, global across maps and offline/online. Loading one copies the whole object over the current settings, then applies the master sword invariant for the current map. A Fixed preset loaded online stays Fixed.

## Online specifics

- Only the host's settings matter. Clients receive them in `MatchSettings` and never look at their own defaults or saved settings.
- When the host edits settings in the lobby, the menu starts from the match's current settings if the map is unchanged, otherwise from the saved or default settings for the new map.

## Where to change things

| To change | Edit |
|---|---|
| A default for every map | the field initializer in `GameModeSettings` |
| A default for one map | that map's `map.json` `defaultGameModeSettings` |
| A map's storm timings | that map's `map.json` `stormConfigs` (Map Properties in the map editor) |
| A default for a whole game mode, or offline vs online | `MapModel.GetDefaultGameModeSettings` |
| Which maps share saved settings | `Assets.GetSharedCustomSettingsKey` |
| Default item/pickup spawn odds | `ItemRarityChart` / `PickupRarityChart` |

When adding a field to `GameModeSettings`, keep `CopyFrom`, `Clone`, `ValueEquals` and `Normalize` in sync, and give it a new `ProtoMember` number.
