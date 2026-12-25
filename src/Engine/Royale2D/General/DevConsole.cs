namespace Royale2D
{
    // Text commands typed into local chat. Deliberately separate from Debug
    public static class DevConsole
    {
        // Off in release, and in Debug builds simulating release (ignoreDebugInDebug)
        public static bool enabled => Debug.main != null;

        // Skips the world drawer's render path only. HUD and menu drawing are unaffected
        public static bool disableRendering;

        // Each skips one section of WorldSection.Render
        public static bool disableTiles;
        public static bool disableActors;
        public static bool disableParticles;
        public static bool disableStorm;

        // Caps how many tile layers WorldSection.Render draws, lowest wins if both are set. No effect when disableTiles is also on
        public static bool renderOnlyLayer1;
        public static bool renderOnlyLayer2;

        // Limits which characters next/prev spectate target cycles through
        public static SpecFilter specFilter;

        static readonly Dictionary<string, Func<string[], bool>> commands = new()
        {
            #region Bots
            // Turns on bot stories and every bot debug overlay at once
            ["mbv"] = _ =>
            {
                if (Debug.main == null) return false;
                Debug.main.TemplateMaxBotVisibility();
                return true;
            },
            ["bz"] = _ =>
            {
                if (Debug.main == null) return false;
                Debug.main.showBotHitZones = !Debug.main.showBotHitZones;
                return true;
            },
            ["btn"] = _ => TrySetBotDebugTextMode(BotDebugTextMode.None),
            ["bts"] = _ => TrySetBotDebugTextMode(BotDebugTextMode.Spectated),
            ["bta"] = _ => TrySetBotDebugTextMode(BotDebugTextMode.All),
            // Toggles bot story recording (log lines and pathfinding results). Stories are saved next to saved replays
            ["bl"] = _ =>
            {
                if (Debug.main == null) return false;
                Debug.main.logBotStories = !Debug.main.logBotStories;
                Console.WriteLine(Debug.main.logBotStories ? "Bot story recording enabled" : "Bot story recording disabled");
                return true;
            },
            // blp full|summary|none: how much of each pathfinding query bot stories record
            ["blp"] = parts =>
            {
                if (Debug.main == null || parts.Length < 2 || !Enum.TryParse(parts[1], true, out BotStoryPathfinding detail)) return false;
                Debug.main.botStoryPathfinding = detail;
                Console.WriteLine($"Bot story pathfinding: {detail}");
                return true;
            },
            ["bbl"] = _ =>
            {
                if (Debug.main == null || Match.current?.world is not World world) return false;
                Debug.main.ToggleBreakOnBotLog(world);
                return true;
            },
            // Offline only since it changes world state outside the synced update
            ["chests"] = _ =>
            {
                if (Debug.main == null || Match.current is not OfflineMatch || Match.current.world is not World world) return false;
                Debug.main.OpenEveryChestNodeExceptHardCoded(world);
                return true;
            },
            ["sfs"] = _ => { specFilter = SpecFilter.SmartBots; return true; },
            ["sfd"] = _ => { specFilter = SpecFilter.DumbBots; return true; },
            ["sfa"] = _ => { specFilter = SpecFilter.All; return true; },
            #endregion

            #region Perf
            ["gpu"] = _ => { Debug.PrintGpuMemoryReport(); return true; },
            ["gc"] = _ =>
            {
                if (Debug.main == null) return false;
                Debug.main.PrintGcReport();
                return true;
            },
            ["dr"] = _ => { disableRendering = !disableRendering; return true; },
            ["dt"] = _ => { disableTiles = !disableTiles; return true; },
            ["da"] = _ => { disableActors = !disableActors; return true; },
            ["dpa"] = _ => { disableParticles = !disableParticles; return true; },
            ["ds"] = _ => { disableStorm = !disableStorm; return true; },
            ["rl1"] = _ => { renderOnlyLayer1 = !renderOnlyLayer1; return true; },
            ["rl2"] = _ => { renderOnlyLayer2 = !renderOnlyLayer2; return true; },
            #endregion

            #region Other
            ["hw"] = _ => { Console.WriteLine("hello world"); return true; },
            ["loot"] = _ => { (Match.current?.world?.itemRarityChart ?? ItemRarityChart.main).PrintOddsReport(); return true; },
            ["ofm"] = _ =>
            {
                if (Debug.main == null) return false;
                Debug.main.framePerfectWalk = !Debug.main.framePerfectWalk;
                return true;
            },
            ["mle"] = TryJumpMusicNearLoopEnd,
            ["desync"] = _ => TryForceDesync(),
            ["tp"] = _ => TryTeleportToClipboardSpot(),
            ["hurt"] = TryHurtMainCharacter,
            ["burn"] = TryBurnMainCharacter,
            ["heal"] = _ => TryFillMainCharacterStat(character => character.health),
            ["maxhp"] = _ => TryMaxMainCharacterHealth(),
            ["magic"] = _ => TryFillMainCharacterStat(character => character.magic),
            ["weak"] = _ => TryWeakenMainCharacter(),
            ["damage"] = TryDamageMainCharacter,
            ["killally"] = _ => TryKillAlly(),
            ["mma"] = _ =>
            {
                if (Debug.main == null) return false;
                Debug.main.showAllMinimapDots = !Debug.main.showAllMinimapDots;
                return true;
            },
            ["wh"] = _ =>
            {
                if (Debug.main == null) return false;
                Debug.main.debugWorldHotkeys = !Debug.main.debugWorldHotkeys;
                return true;
            },
            ["net"] = _ =>
            {
                if (Debug.main == null) return false;
                Debug.main.showNetDebugText = !Debug.main.showNetDebugText;
                return true;
            },
            ["sp"] = _ =>
            {
                if (Debug.main == null) return false;
                Debug.main.showStormPhaseDebugText = !Debug.main.showStormPhaseDebugText;
                if (!Debug.main.showStormPhaseDebugText) Debug.main.debugString1 = "";
                return true;
            },
            #endregion
        };

        // Returns true if the message was a valid command and ran, meaning it shouldn't be sent as a chat message
        public static bool TryRun(string message)
        {
            string[] parts = message.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                return false;
            }

            string? name = ResolveCommandName(parts[0].ToLowerInvariant());
            return name != null && commands[name](parts);
        }

        // An exact command name, or else the only command starting with what was typed, i.e. "mag" for "magic"
        static string? ResolveCommandName(string typed)
        {
            if (commands.ContainsKey(typed))
            {
                return typed;
            }

            string? match = null;
            foreach (string name in commands.Keys)
            {
                if (!name.StartsWith(typed, StringComparison.Ordinal)) continue;
                if (match != null) return null;
                match = name;
            }
            return match;
        }

        static bool TrySetBotDebugTextMode(BotDebugTextMode mode)
        {
            if (Debug.main == null) return false;
            Debug.main.botDebugTextMode = mode;
            return true;
        }

        // damage X: hits the main character for X hearts (same format as Damagers, i.e. "0.5" or "1.25") through the normal
        // damage path, so mail, flinching and dying all apply. Clears hit invulnerability first so repeated uses always land
        static bool TryDamageMainCharacter(string[] parts)
        {
            if (Match.current is not OfflineMatch || Match.current.world?.mainCharacter is not Character character) return false;
            if (parts.Length < 2) return false;

            Damager damager = Damagers.damagers[DamagerType.debug];
            try
            {
                damager.damage = Damager.GetDamageFromStr(parts[1]);
            }
            catch (Exception)
            {
                return false;
            }

            character.damagableComponent.ClearInvuln();
            character.damagableComponent.ApplyDamage(damager, null, null);
            return true;
        }

        // Kills one of the main character's allies still in the match through the normal damage path, so it dies like any other.
        // Offline only since it changes world state outside the synced update
        static bool TryKillAlly()
        {
            if (Match.current is not OfflineMatch || Match.current.world is not World world || world.mainCharacter is not Character mainChar) return false;

            Character? ally = world.characters.FirstOrDefault(c => c != mainChar && c.IsAlliedWith(mainChar) && c.IsCompeting());
            if (ally == null) return false;

            Damager damager = Damagers.damagers[DamagerType.debugKill];
            ally.damagableComponent.ClearInvuln();
            ally.damagableComponent.ApplyDamage(damager, null, null);
            return true;
        }

        // Fills a stat of the main character to max. Offline only since it changes world state outside the synced update
        static bool TryFillMainCharacterStat(Func<Character, Stat> getStat)
        {
            if (Match.current is not OfflineMatch || Match.current.world?.mainCharacter is not Character character) return false;

            Stat stat = getStat(character);
            stat.value = stat.maxValue;
            return true;
        }

        // Raises max health to the heart container cap and fills it. Offline only since it changes world state outside the synced update
        static bool TryMaxMainCharacterHealth()
        {
            if (Match.current is not OfflineMatch || Match.current.world?.mainCharacter is not Character character) return false;

            character.health.maxValue = character.health.maxValueCap;
            character.health.value = character.health.maxValue;
            return true;
        }
        // Empties magic and drops health to half a heart. Offline only since it changes world state outside the synced update
        static bool TryWeakenMainCharacter()
        {
            if (Match.current is not OfflineMatch || Match.current.world?.mainCharacter is not Character character) return false;

            character.magic.value = 0;
            character.health.value = Damager.GetDamageFromStr("0.5");
            return true;
        }

        // mle [X]: jumps the current music to X seconds (default 3) before its loop end, to hear the loop seam. Uses the track's end
        // if it has no loop points
        static bool TryJumpMusicNearLoopEnd(string[] parts)
        {
            MusicInstance musicInstance = MusicManager.main.musicInstance;
            if (musicInstance.music == null) return false;

            float secondsBefore = 3;
            if (parts.Length > 1 && !float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out secondsBefore)) return false;

            MusicData musicData = musicInstance.musicData;
            float endPos = musicData.hasLoopPoints ? musicData.loopEndPos : musicInstance.music.Duration.AsSeconds();
            MusicSeeker.SetPlayingOffset(musicInstance.music, Math.Max(0, endPos - secondsBefore));
            return true;
        }

        // Changes a hashed stat outside the synced update, to test online and replay desync detection. Works in any match type,
        // falling back to the first character when there's no main character (i.e. replays)
        static bool TryForceDesync()
        {
            if (Match.current?.world is not World world) return false;
            Character? character = world.mainCharacter ?? (world.characters.Count > 0 ? world.characters[0] : null);
            if (character == null) return false;

            character.rupees.value = character.rupees.value > 0 ? character.rupees.value - 1 : character.rupees.value + 1;
            Console.WriteLine($"Forced desync on {character.playerId} at frame {world.frameNum}");
            return true;
        }

        public static bool PassesSpecFilter(Character character)
        {
            return specFilter switch
            {
                SpecFilter.SmartBots => character.IsBotOrTakeover() && character.bot.isSmart,
                SpecFilter.DumbBots => character.IsBotOrTakeover() && !character.bot.isSmart,
                _ => true,
            };
        }

        // hurt [l|r|u|d] [strength]: knocks the main character back, by default away from where it faces.
        // Strength 1 is a normal hit's knockback (~4 tiles). Offline only since it changes world state outside the synced update.
        static bool TryHurtMainCharacter(string[] parts)
        {
            if (Match.current is not OfflineMatch || Match.current.world?.mainCharacter is not Character character) return false;

            Direction dir = character.dir switch
            {
                Direction.Up => Direction.Down,
                Direction.Down => Direction.Up,
                Direction.Left => Direction.Right,
                _ => Direction.Left,
            };
            if (parts.Length > 1)
            {
                switch (parts[1].ToLowerInvariant())
                {
                    case "l": dir = Direction.Left; break;
                    case "r": dir = Direction.Right; break;
                    case "u": dir = Direction.Up; break;
                    case "d": dir = Direction.Down; break;
                    default: return false;
                }
            }

            int strength = 1;
            if (parts.Length > 2 && (!int.TryParse(parts[2], out strength) || strength < 1)) return false;

            character.ChangeState(new HurtState(character, Helpers.DirToFdVec(dir) * strength));
            return true;
        }

        // Teleports the main character to an "i,j,sectionName" spot in the clipboard. Offline only since it changes world state outside the synced update
        static bool TryTeleportToClipboardSpot()
        {
            if (Match.current is not OfflineMatch || Match.current.world is not World world || world.mainCharacter is not Character character) return false;

            string? text = Debug.GetClipboardText();
            if (text == null) return false;

            string sectionName;
            IntPoint pos;
            try
            {
                Debug.ParseDebugSpot(text.Trim(), out sectionName, out pos);
            }
            catch (ArgumentException)
            {
                return false;
            }

            WorldSection? section = world.sections.FirstOrDefault(s => s.name == sectionName);
            if (section == null) return false;

            if (character.section != section)
            {
                character.charMusic.baseMusicName = section.defaultMusicName;
            }
            character.MoveToSection(section, pos.ToFdPoint());
            return true;
        }

        // burn [seconds]
        static bool TryBurnMainCharacter(string[] parts)
        {
            if (Match.current is not OfflineMatch || Match.current.world?.mainCharacter is not Character character) return false;

            int burnTime = BurnableComponent.DefaultBurnTime;
            if (parts.Length > 1)
            {
                if (!int.TryParse(parts[1], out int seconds) || seconds < 1) return false;
                burnTime = seconds * 60;
            }

            character.burnableComponent.Burn(burnTime, DamagerType.lamp, null);
            return true;
        }
    }

    public enum SpecFilter
    {
        All,
        SmartBots,
        DumbBots
    }
}
