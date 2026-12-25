namespace Royale2D
{
    public class RemotePlayerSyncedInputs
    {
        public SyncedPlayerData playerData;

        public Dictionary<int, FrameInput> frameToInputs = new Dictionary<int, FrameInput>();
        public DisconnectData disconnectData = new DisconnectData();
        public int lastFrameOfMineTheyAcked = -1;
        public bool noMoreInputs;

        // Time sync: each side's slack toward the other plus its own delay, so differing delays cancel out and only the frame timing difference remains
        public int mySlack;
        public int theirTimeSyncSlack;
        public bool receivedTimeSyncSlack;
        public readonly RollingAverage myTimeSyncSlackAverage = new RollingAverage(InputSyncer.TimeSyncWindowTicks);
        public readonly RollingAverage theirTimeSyncSlackAverage = new RollingAverage(InputSyncer.TimeSyncWindowTicks);
        public float timeSyncAdvantage => (theirTimeSyncSlackAverage.average - myTimeSyncSlackAverage.average) / 2;

        public byte id => playerData.id;
        public string name => playerData.name;
        public bool disconnected => playerData.disconnected;

        public RemotePlayerSyncedInputs(SyncedPlayerData playerData) : base()
        {
            this.playerData = playerData;
        }

        public FrameInput GetInputsForFrame(int frameNum)
        {
            if (frameToInputs.ContainsKey(frameNum))
            {
                return frameToInputs[frameNum];
            }
            else if (noMoreInputs)
            {
                return new FrameInput(0);
            }
            else if (disconnected)
            {
                if (disconnectData.finalFrameInputsProcessed && disconnectData.finalFrameInputs != null)
                {
                    if (frameNum > disconnectData.GetLastFinalFrame())
                    {
                        return new FrameInput(0);
                    }
                }
            }
            
            throw new Exception("Should not have gotten here.");
        }

        public SyncedInputReader GetInputReader(int frameNum)
        {
            return new SyncedInputReader(GetInputsForFrame(frameNum));
        }

        private int _cachedLastCompleteFrame = -1;  // Purely an optimization to avoid iterating over all frames every time we need to get the last complete frame
        public int GetLastCompleteFrame()
        {
            int i;
            for (i = _cachedLastCompleteFrame + 1; i < frameToInputs.Keys.Count; i++)
            {
                if (!frameToInputs.ContainsKey(i))
                {
                    break;
                }
            }
            int lastCompleteFrame = i - 1;
            _cachedLastCompleteFrame = lastCompleteFrame;
            return lastCompleteFrame;
        }

        public bool IsWaitingForPlayer(int frameNum)
        {
            // Brief time after death or win state (or for specs) a remote char's inputs won't matter, and don't need to wait on them
            if (noMoreInputs) return false;
            if (disconnected && !disconnectData.finalFrameInputsProcessed) return true;
            if (!disconnected && !frameToInputs.ContainsKey(frameNum))
            {
                return true;
            }
            return false;
        }

        public string WaitingForPlayerDebugMessage(int frameNum)
        {
            if (IsWaitingForPlayer(frameNum))
            {
                return playerData.name + ":\nlast complete frame was " + GetLastCompleteFrame();
            }
            return "";
        }
    }
}
