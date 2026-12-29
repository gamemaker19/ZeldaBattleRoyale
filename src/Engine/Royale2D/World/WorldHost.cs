using Shared;

namespace Royale2D
{
    // The word "Host" not to be confused with concept of match host. Term is used to indicate this is a container/wrapper for World that initializes on match start
    // Ideally, World itself should NOT know anything about netcode, for separate of concerns
    // The reason this middle layer between match and world exists is to bundle together the world and netcode inputs in one object to make nullable reference types work more elegantly
    public abstract class WorldHost
    {
        public Match match;
        public MapWorkspace map;
        public World world;

        public WorldHost(Match match)
        {
            this.match = match;
            map = Assets.maps[match.settings.mapName];
            world = new World(this);
        }

        public void Update()
        {
            world.steppedThisTick = false;

            // Not gated on the world stepping, so chat, the dev console and menus work while debug paused or waiting for players
            world.UpdateNonSyncedInputs();
            // Non-synced inputs can leave the match (i.e. back out on the match over screen), so don't simulate a world that's gone
            if (Match.current != match) return;

            UpdateHost();

            // Hosts don't always step the world (waiting for players, end of replay), but viewer changes from non-synced inputs
            // like switching the spectated character should still show immediately
            if (Match.current == match && !world.steppedThisTick)
            {
                // Paused only moves the camera, so HUD timers like the kill feed stay frozen
                if (IsPaused()) world.UpdateCamera();
                else world.UpdateViewerState();
            }
        }

        protected abstract void UpdateHost();

        protected virtual bool menuPausesWorld => false;
        protected virtual bool isNetworkPaused => false;

        protected static bool IsDebugPaused()
        {
            return Debug.main != null && Debug.main.paused && !Debug.main.frameAdvance;
        }

        // Release only, debug builds keep running with a menu or the full screen map open. A control queued by a menu that stays open (i.e. an inventory
        // swap or drop) steps the world one frame, so it's applied through the synced inputs (and replays) like any other
        bool IsMenuPaused()
        {
            bool menuOpen = Menu.current != null || world.fullscreenMap?.isOpen == true;
            return Debug.main == null && menuPausesWorld && menuOpen && world.mainCharControlToPressNextFrame == null;
        }

        protected virtual bool IsPaused()
        {
            return IsDebugPaused() || IsMenuPaused() || isNetworkPaused;
        }
    }

    public class OfflineWorldHost : WorldHost
    {
        public int frameNum;    // In online matches, frameNum is instead controlled by the InputSyncer
        OfflineMatch offlineMatch;

        public OfflineWorldHost(OfflineMatch match) : base(match)
        {
            offlineMatch = match;
        }

        protected override bool menuPausesWorld => true;

        protected override void UpdateHost()
        {
            if (IsPaused()) return;
            Dictionary<int, SyncedInputReader> playerInputs = world.GetPlayerInputs();
            offlineMatch.RecordReplayInputs(playerInputs);
            world.Update(frameNum, playerInputs);
            frameNum++;
            if (frameNum % NetcodeConfig.DesyncDetectFrameInterval == 0 && !match.settings.isTraining)
            {
                offlineMatch.replayStateHashes.Add(world.GetStateHashDigest());
            }
        }
    }

    public class OnlineWorldHost : WorldHost
    {
        public InputSyncer inputSyncer;
        public OnlineMatch onlineMatch;

        public OnlineWorldHost(OnlineMatch match) : base(match)
        {
            onlineMatch = match;

            SyncedPlayerData? localPlayer = null;
            List<SyncedPlayerData> remotePlayers = new();
            foreach (SyncedPlayerData player in match.players)
            {
                if (player.id == match.mainPlayerId)
                {
                    localPlayer = player;
                }
                else if (!player.isBot)
                {
                    remotePlayers.Add(player);
                }
            }

            if (localPlayer == null)
            {
                throw new Exception("Local player not found.");
            }

            inputSyncer = new InputSyncer(
                localPlayer,
                remotePlayers,
                this,
                match.settings.delayFrames,
                match.settings.maxDelayFrames
            );
        }

        protected override bool isNetworkPaused => onlineMatch.isPaused;

        // Doesn't return early when paused: inputs still have to be sent and acked, and the frames already captured still get simulated
        protected override void UpdateHost()
        {
            AdjustDelayFromPing();
            // Skipped while paused so bots don't think and queued in-game menu actions aren't used up
            Dictionary<int, SyncedInputReader>? playerInputs = onlineMatch.isPaused ? null : world.GetPlayerInputs();
            inputSyncer.Update(playerInputs);

            foreach (Character chr in world.characters)
            {
                // The bot input owner is always waited on, even once dead, since its inputs carry the bots'
                if (!chr.IsMainChar() && chr.NoMoreInputs() && chr.playerId != onlineMatch.botInputOwnerPlayerId)
                {
                    for (int i = 0; i < inputSyncer.remotePlayers.Count; i++)
                    {
                        RemotePlayerSyncedInputs remotePlayer = inputSyncer.remotePlayers[i];
                        if (remotePlayer.id == chr.playerId)
                        {
                            remotePlayer.noMoreInputs = true;
                            break;
                        }
                    }
                }
            }
        }

        const int MinDelayFrames = 3;
        // Lowering the delay takes a frame of slack away from peers, so it only happens once ping has stayed low for a while, one frame at a time
        const int DelayLowerTicks = 120;
        int ticksDelayCouldLower;

        // FYI this assumes that one way time = round trip time / 2, which may not always be the case
        public void AdjustDelayFromPing()
        {
            int highestOneWayMs = 0;
            foreach (RemotePlayerSyncedInputs remotePlayer in inputSyncer.remotePlayers)
            {
                // A disconnected player keeps their last ping
                if (remotePlayer.disconnected) continue;
                // Dead players and spectators aren't waited on, so inputs reaching them late only sets their own view back
                if (remotePlayer.noMoreInputs) continue;
                int? oneWayMs = onlineMatch.GetInputRoundtripMs(remotePlayer.playerData) / 2;
                if (oneWayMs != null && oneWayMs.Value > highestOneWayMs)
                {
                    highestOneWayMs = oneWayMs.Value;
                }
            }

            // Frames to cover the one way trip (rounded up), plus one for waiting on the receiver's next tick and one for jitter
            int targetDelayFrames = (highestOneWayMs * 60 + 999) / 1000 + 2;
            targetDelayFrames = Math.Max(targetDelayFrames, MinDelayFrames) + onlineMatch.extraDelayFrames;
            targetDelayFrames = Math.Min(targetDelayFrames, match.settings.maxDelayFrames);

            if (targetDelayFrames >= inputSyncer.delayFrames)
            {
                ticksDelayCouldLower = 0;
                inputSyncer.delayFrames = targetDelayFrames;
            }
            else if (++ticksDelayCouldLower >= DelayLowerTicks)
            {
                ticksDelayCouldLower = 0;
                inputSyncer.delayFrames--;
            }
        }
    }
}
