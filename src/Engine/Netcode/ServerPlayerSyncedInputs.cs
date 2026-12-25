namespace Royale2D
{
    public class ServerPlayerSyncedInputs
    {
        public SyncedPlayerData data;
        public Dictionary<ServerPlayerSyncedInputs, Dictionary<int, FrameInput>> playerToFinalFramesTheySaw = new Dictionary<ServerPlayerSyncedInputs, Dictionary<int, FrameInput>>();
        public Dictionary<ServerPlayerSyncedInputs, DcFrameInputAggregate> playerToPartialFinalFramesTheySaw = new Dictionary<ServerPlayerSyncedInputs, DcFrameInputAggregate>();
        public DisconnectData disconnectData = new DisconnectData();

        public bool disconnected => data.disconnected;
        public byte id => data.id;

        public bool lagging; // Only used by sim

        public ServerPlayerSyncedInputs(SyncedPlayerData data)
        {
            this.data = data;
        }

        public Dictionary<int, FrameInput> GetSynthesizedDisconnectFrames()
        {
            var synthesizedFrameToInputs = new Dictionary<int, FrameInput>();
            foreach ((ServerPlayerSyncedInputs serverPlayer, Dictionary<int, FrameInput> frameToInput) in playerToFinalFramesTheySaw)
            {
                // frameToInput can be null (empty, but protobuf serializes empty to null for perf) if the remote player really did report no frames before DC
                if (frameToInput != null)
                {
                    foreach ((int frameNum, FrameInput inputs) in frameToInput)
                    {
                        synthesizedFrameToInputs[frameNum] = inputs;
                    }
                }
            }

            // Players still in the match wait on each other, so their runs overlap. Only a dead player or spectator, who no one waits on, can
            // lag enough to leave a gap after theirs. So the run up to the last frame is kept, since others may have already played it
            if (synthesizedFrameToInputs.Count == 0) return synthesizedFrameToInputs;
            var contiguousFrameToInputs = new Dictionary<int, FrameInput>();
            for (int frameNum = synthesizedFrameToInputs.Keys.Max(); synthesizedFrameToInputs.TryGetValue(frameNum, out FrameInput input); frameNum--)
            {
                contiguousFrameToInputs[frameNum] = input;
            }
            return contiguousFrameToInputs;
        }
    }
}
