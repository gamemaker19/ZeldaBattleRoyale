using System.Text;

namespace Royale2D
{
    // Text over bots showing their mode, difficulty and behavior. In replays it comes from what the replay recorded, since bots don't run there
    public static class BotDebugTextRenderer
    {
        static readonly StringBuilder textSb = new();

        public static void Render(Drawer drawer, WorldSection section, bool spectatedOnly)
        {
            ReplayDebugReader? replayDebug = (section.world.match as ReplayMatch)?.debugReader;
            for (int i = 0; i < section.world.characters.Count; i++)
            {
                Character character = section.world.characters[i];
                if (!IsShownBot(character, section, replayDebug != null)) continue;

                if (spectatedOnly && character != section.world.specCharacter)
                {
                    continue;
                }

                bool isSmart = character.bot.isSmart;
                bool isSuspended = character.bot.isSuspended;
                bool isSkipped = character.bot.skippedRecently;
                Shared.BotDifficulty difficulty = character.botDifficulty;
                string? behaviorNodeName = character.bot.behaviorNode?.GetType().Name;
                if (replayDebug != null)
                {
                    int frame = section.world.frameNum;
                    isSmart = replayDebug.TryGetValue(character.playerId, ReplayDebugTrackNames.BotSmart, frame, out int smart) && smart != 0;
                    isSuspended = replayDebug.TryGetValue(character.playerId, ReplayDebugTrackNames.BotSuspended, frame, out int suspended) && suspended != 0;
                    isSkipped = GetReplaySkipped(replayDebug, character, frame) != 0;
                    if (replayDebug.TryGetValue(character.playerId, ReplayDebugTrackNames.BotDifficulty, frame, out int recordedDifficulty))
                    {
                        difficulty = (Shared.BotDifficulty)recordedDifficulty;
                    }
                    behaviorNodeName = replayDebug.GetString(character.playerId, ReplayDebugTrackNames.BehaviorNode, frame);
                }

                FdPoint pos = character.GetCenterPos();
                textSb.Clear();
                textSb.Append(character.player.isBot ? "BOT " : "PLAYER ");
                textSb.AppendFormatted(character.playerId);
                textSb.Append(isSmart ? " SMART" : " DUMB");
                textSb.Append(difficulty switch
                {
                    Shared.BotDifficulty.Easy => " EASY",
                    Shared.BotDifficulty.Medium => " MEDIUM",
                    _ => " HARD",
                });
                if (isSuspended) textSb.Append(" SUSPENDED");
                if (isSkipped) textSb.Append(" SKIPPED");
                textSb.Append('\n');
                textSb.Append(behaviorNodeName);

                drawer.DrawText(textSb, pos.x.floatVal, pos.y.floatVal - 14, AlignX.Center, AlignY.Bottom, FontType.Small, ZIndex.UIGlobal);
                if (isSkipped) RenderThrottledIcon(drawer, pos);
            }
        }

        // With Bot Info off, just the throttled icon, and only over bots that stay throttled, so brief skips don't flicker it
        public static void RenderThrottledLongIcons(Drawer drawer, WorldSection section)
        {
            ReplayDebugReader? replayDebug = (section.world.match as ReplayMatch)?.debugReader;
            // Debug's own bot text already draws the icon over these
            BotDebugTextMode debugTextMode = replayDebug == null ? Debug.main?.botDebugTextMode ?? BotDebugTextMode.None : BotDebugTextMode.None;
            for (int i = 0; i < section.world.characters.Count; i++)
            {
                Character character = section.world.characters[i];
                if (!IsShownBot(character, section, replayDebug != null)) continue;
                if (debugTextMode == BotDebugTextMode.All || (debugTextMode == BotDebugTextMode.Spectated && character == section.world.specCharacter)) continue;

                bool throttledLong = replayDebug != null
                    ? GetReplaySkipped(replayDebug, character, section.world.frameNum) == 2
                    : character.bot.throttledLong;
                if (throttledLong) RenderThrottledIcon(drawer, character.GetCenterPos());
            }
        }

        // Live, only bots that run here, since elsewhere their state is never updated
        static bool IsShownBot(Character character, WorldSection section, bool isReplay)
        {
            return character.IsBotOrTakeover() && (isReplay || BotUpdater.RunsBotHere(character)) && character.IsAlive() && character.section == section && !character.isDestroyed && character.charState is not UninitializedState;
        }

        // 0 not skipped, 1 skipped recently, 2 throttled long
        static int GetReplaySkipped(ReplayDebugReader replayDebug, Character character, int frame)
        {
            return replayDebug.TryGetValue(character.playerId, ReplayDebugTrackNames.BotSkipped, frame, out int skipped) ? skipped : 0;
        }

        // Blinks a quarter second on, a quarter second off
        static void RenderThrottledIcon(Drawer drawer, FdPoint pos)
        {
            if ((int)(Game.time * 4) % 2 == 1) return;
            Assets.GetSprite("bot_throttled").Render(drawer, pos.x.floatVal, pos.y.floatVal, 0, ZIndex.UIGlobal);
        }
    }
}
