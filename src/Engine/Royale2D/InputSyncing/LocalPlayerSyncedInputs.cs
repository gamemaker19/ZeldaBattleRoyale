namespace Royale2D
{
    public class LocalPlayerSyncedInputs
    {
        public SyncedPlayerData playerData;
        public byte id => playerData.id;
        public string name => playerData.name;
        public Dictionary<int, FrameInput> frameToInputs = new Dictionary<int, FrameInput>();
        // Presses made while the frame to capture was already taken (i.e. stalled waiting for players), carried onto the next captured frame
        int pendingPressBits;

        public LocalPlayerSyncedInputs(SyncedPlayerData playerData) : base()
        {
            this.playerData = playerData;
        }

        public SyncedInputReader GetSyncedInputReader(int frameNum)
        {
            return new SyncedInputReader(frameToInputs[frameNum]);
        }

        // The critical function that gets the local player's input IF NOT ALREADY CAPTURED and queues it for transit over the wire
        public void CaptureFrameInputIfNotSet(int frameNum, FrameInput frameInput)
        {
            if (frameToInputs.ContainsKey(frameNum))
            {
                pendingPressBits = SyncedInputReader.AccumulatePresses(pendingPressBits, frameInput.bits);
                return;
            }

            frameInput.bits = SyncedInputReader.ApplyBufferedPresses(frameInput.bits, pendingPressBits);
            pendingPressBits = 0;
            frameToInputs[frameNum] = frameInput;
        }
    }
}
